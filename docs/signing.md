# Подпись LumaPair для Windows x64

**Инструкция для будущего подписанного выпуска.** Файлы версии 2.0.0 распространяются без подписи издателя. [Проверка загрузок](../SECURITY.md#проверка-файлов).

В примере для GitLab используются условные идентификаторы. Перед отправкой пакета по тегу `ci/Publish.ps1` вызывает `ci/VerifySignature.ps1` для EXE и MSI. При отсутствии утверждённых параметров или при ошибке публикация останавливается. Для независимой сверки нужны SHA-256 DER сертификата в `LUMAPAIR_SIGNER_DER_SHA256`, точное имя субъекта в `LUMAPAIR_SIGNER_SUBJECT` и версия SDK в `LUMAPAIR_VERIFY_SDK`. Утверждайте эти открытые значения отдельно от сборки. Не передавайте ключ или пароль в CI.

Эта проверка не подписывает сборку. До выпуска проверьте, что процесс публикации получает ранее подписанный и проверенный комплект. Заново собранные файлы потребуют повторной приёмки. Независимую проверку нужно выполнить и для GitHub перед переводом черновика в опубликованный релиз.

Подпишите переносимый EXE, проверьте его и упакуйте эти же байты в MSI. Затем подпишите MSI и пересчитайте SHA-256 итогового комплекта. Установщик LumaPair использует встроенный кабинет `#app.cab`, что соответствует [рекомендациям Windows Installer](https://learn.microsoft.com/en-us/windows/win32/msi/authoring-a-fully-verified-signed-installation). Любое изменение готового пакета требует новой проверки и подписи.

Процедура рассчитана на 64-разрядный Windows PowerShell 5.1 и уже доступный сертификат подписи кода с защищённым ключом. Если сертификата нет, оставьте сборку неподписанной для внутренних испытаний. Покупка, выпуск сертификата и изменение доверенных корней в эту процедуру не входят. Подготовка подписи не разрешает публикацию RC.

## 1. Соберите EXE на изолированном сборщике

Используйте чистую копию утверждённого коммита без ключей и прав публикации. Для сравнения двух независимых **неподписанных** сборок сначала выполните обычную проверку CI. [CheckDownload.ps1](../ci/CheckDownload.ps1) ожидает `dist` и совпадение `CI_COMMIT_SHA` с HEAD. Он обнуляет в памяти время COFF и две записи идентификатора модуля. Подпись, контрольная сумма PE и отметка времени остаются в образе. После подписи сравнивайте полные хеши с сохранёнными хешами подписанного выпуска.

В новом процессе из корня проекта выполните следующий блок. Сохраните этот сеанс для шагов 3 и 4. Берите версию и полный идентификатор коммита из утверждённого задания на сборку. Версия в имени MSI должна совпадать с каналом выпуска. Для финального выпуска укажите три компонента версии.

```powershell
$ErrorActionPreference = 'Stop'
$commit = Read-Host 'Approved commit (40 lowercase hex digits)'
$version = Read-Host 'Approved version'
$head = git rev-parse --verify HEAD
if ($LASTEXITCODE -or $commit -cnotmatch '\A[0-9a-f]{40}\z' -or $head -cne $commit) { throw 'Checkout mismatch' }
$changes = git status --porcelain
if ($LASTEXITCODE -or $changes) { throw 'Expected a clean checkout' }
if ($version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-(?:preview|rc)\.[1-9][0-9]*)?\z') { throw 'Invalid version' }
$stage = (New-Item -ItemType Directory -Path (Join-Path $env:TEMP ('lp-' + [guid]::NewGuid().ToString('N')))).FullName
$unsigned = Join-Path $stage 'unsigned'
$dist = (New-Item -ItemType Directory -Path (Join-Path $stage 'final')).FullName
$env:LOCALAPPDATA = $stage
$work = Join-Path $stage 'LumaPair-Build'
& .\Build.ps1 -TestPhonePage -UsePinnedNode -NoMsi -OutDir $unsigned
& .\tests\ServiceGuardTests.ps1
$inputExe = Join-Path $unsigned 'LumaPair.exe'
$info = (Get-Item -LiteralPath $inputExe).VersionInfo
$base = '{0}.{1}.{2}' -f $info.FileMajorPart,$info.FileMinorPart,$info.FileBuildPart
if ($info.ProductName -cne 'LumaPair' -or $version.Split('-')[0] -cne $base -or
    ($info.ProductVersion -cne $version -and ($version -cne $base -or $info.ProductVersion -cne $info.FileVersion))) {
    throw 'Review the product version before signing'
}
$exe = Join-Path $dist 'LumaPair.exe'
$msi = Join-Path $dist "LumaPair-$version-x64.msi"
Get-FileHash -LiteralPath $inputExe -Algorithm SHA256
```

Передайте копию `$inputExe` на выделенное рабочее место подписи. Сверьте SHA-256 по независимому доверенному каналу. Не запускайте там сборку, тесты и произвольные скрипты из веток. Для проверки используйте заранее проверенную копию [VerifySignature.ps1](../ci/VerifySignature.ps1).

## 2. Подпишите один файл на рабочем месте подписи

Заранее проверьте и перенесите вместе с VerifySignature.ps1 файл [Publisher.ps1](../ci/Publisher.ps1). До обращения к ключу сравните сертификат с утверждённой карточкой. Убедитесь, что никто другой не может изменять рабочий каталог, его родительские каталоги и выбранный сертификат во время подписи.

Выполните этот шаг дважды. Сначала используйте `LumaPair.exe`. Вернитесь сюда с готовым MSI после шага 3. Сохраняйте исходное имя файла и работайте только с копией в отдельном каталоге. Закрытый ключ остаётся у провайдера подписи. Ни PFX, ни PIN, ни пароли не передавайте в командную строку, Git, архивы или журналы.

Используйте утверждённую версию Windows SDK и проверенный x64 SignTool в штатном каталоге. Параметры издателя получите из независимой карточки выпуска. Нужны полная строка `Subject` в формате Windows, SHA-256 байтов DER конечного сертификата и его обычный 40-значный отпечаток для выбора сертификата в `CurrentUser\My`. Параметр `/sha1` выбирает сертификат. Параметры `/fd SHA256` и `/tr … /td SHA256` задают дайджест файла и запрос отметки RFC 3161. Используйте точный адрес одобренной службы отметок времени. [Справочник SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) описывает эти параметры и коды выхода.

```powershell
$ErrorActionPreference = 'Stop'
$policy = @{
    SdkVersion = Read-Host 'Approved SDK version (10.0.build.revision)'
    ExpectedSubject = Read-Host 'Approved full certificate Subject'
    CertificateSha256 = Read-Host 'Approved certificate SHA-256 (64 hex digits)'
}
$thumbprint = Read-Host 'Approved certificate selector (40 hex digits)'
$tsa = [uri](Read-Host 'Approved RFC 3161 endpoint')
$file = Get-Item -LiteralPath (Read-Host 'Staged file path')
if ($file -isnot [IO.FileInfo] -or $file.FullName -notmatch '^[A-Za-z]:\\' -or
    $file.Name -cnotmatch '\ALumaPair(?:\.exe|-[0-9]+\.[0-9]+\.[0-9]+(?:-(?:preview|rc)\.[1-9][0-9]*)?-x64\.msi)\z' -or
    ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected signing target' }
$path = $file.FullName
for ($dir=$file.Directory; $null -ne $dir; $dir=$dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked artifact directory.' }
}
$approved = Read-Host 'Approved unsigned file SHA-256'
if ($policy.SdkVersion -notmatch '\A10\.0\.[0-9]+\.[0-9]+\z' -or
    [string]::IsNullOrWhiteSpace($policy.ExpectedSubject) -or
    $policy.CertificateSha256 -notmatch '\A[0-9a-f]{64}\z' -or $thumbprint -notmatch '\A[0-9a-f]{40}\z' -or
    !$tsa.IsAbsoluteUri -or $tsa.Scheme -notin 'https','http' -or $tsa.UserInfo -or
    $approved -notmatch '\A[0-9a-f]{64}\z' -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $approved -or
    (Get-AuthenticodeSignature -LiteralPath $path).Status -ne 'NotSigned') { throw 'Review signing inputs' }
. .\ci\Publisher.ps1
$selected = Get-Item -LiteralPath "Cert:\CurrentUser\My\$thumbprint"
if ($selected.Thumbprint -ine $thumbprint) { throw 'Unexpected certificate selector' }
Assert-LumaPublisher $selected.RawData $selected.Subject $policy.CertificateSha256 $policy.ExpectedSubject
if (!$selected.HasPrivateKey) { throw 'The approved signing key is not available' }
$tool = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) "Windows Kits\10\bin\$($policy.SdkVersion)\x64\signtool.exe"
& $tool sign /s My /sha1 $thumbprint /fd SHA256 /tr $tsa.AbsoluteUri /td SHA256 /d LumaPair $path
if ($LASTEXITCODE -ne 0) { throw "Signing failed or warned ($LASTEXITCODE)" }
& .\ci\VerifySignature.ps1 -Path $path @policy
```

Сохраните проверенные параметры подписи, результат проверки и полный SHA-256 файла вне каталога публикации. Любое предупреждение SignTool, в том числе код выхода 2, останавливает процедуру. Если отметка не получена, повторите с чистой копией после устранения сбоя. Верните проверенный файл и отдельно передайте его SHA-256 сборщику.

## 3. Упакуйте подписанный EXE

На сборщике установите значения `$policy` из шага 2 по той же утверждённой карточке. Достаточно Microsoft Windows SDK и открытых данных издателя. Поместите возвращённый EXE в `$exe`. [Build.ps1](../Build.ps1) с `-NoMsi` оставляет оба значка, но пропускает проверку условий запуска теста службы, упаковку и тесты MSI. Условия уже проверены на шаге 1. Для упаковки вызовите [Build-Msi.ps1](../Installer/Build-Msi.ps1) напрямую. Повторный запуск полной сборки скомпилирует EXE заново.

```powershell
$policy = @{
    SdkVersion = Read-Host 'Approved SDK version on this machine'
    ExpectedSubject = Read-Host 'Approved full certificate Subject'
    CertificateSha256 = Read-Host 'Approved certificate SHA-256'
}
$signedExeHash = Read-Host 'Verified signed EXE SHA-256'
if ((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ine $signedExeHash) { throw 'EXE transfer mismatch' }
& .\ci\VerifySignature.ps1 -Path $exe @policy
& .\Installer\Build-Msi.ps1 -Exe $exe -Icon (Join-Path $work 'LumaPair.ico') -DialogIcon (Join-Path $work 'Setup.ico') -Output $msi
& .\tests\InstallerTests.ps1 -Msi $msi
& .\tests\LabTests.ps1 -Msi $msi
& .\tests\LabInputTests.ps1 -Msi $msi -Exe $exe
Get-FileHash -LiteralPath $msi -Algorithm SHA256
```

Упаковщик проверяет версию, записывает размер подписанного EXE и сравнивает извлечённый из кабинета файл с переданным оригиналом. При несовпадении версии остановитесь и проверьте согласованность исходников и установщика. Сохраните копию неподписанного MSI вне `$dist`. Повторите шаг 2 для MSI с тем же издателем. Верните подписанный пакет в `$msi`.

## 4. Проверьте готовый комплект

```powershell
$signedMsiHash = Read-Host 'Verified signed MSI SHA-256'
if ((Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash -ine $signedMsiHash -or
    (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -ine $signedExeHash) { throw 'Transfer mismatch' }
& .\ci\VerifySignature.ps1 -Path $exe @policy
& .\ci\VerifySignature.ps1 -Path $msi @policy
& .\tests\InstallerTests.ps1 -Msi $msi
$zip = Join-Path $dist "LumaPair-$version-source.zip"
git archive --format=zip --prefix=LumaPair/ "--output=$zip" $commit -- .
if ($LASTEXITCODE) { throw 'Source archive failed' }
$lines = foreach ($path in $msi,$exe,$zip) {
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    '{0}  {1}' -f $hash,[IO.Path]::GetFileName($path)
}
[IO.File]::WriteAllLines((Join-Path $dist 'SHA256SUMS.txt'),[string[]]$lines,[Text.Encoding]::ASCII)
& .\ci\VerifyArtifacts.ps1 -Dist $dist -Version $version -Commit $commit
Get-FileHash -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Algorithm SHA256
```

[VerifyArtifacts.ps1](../ci/VerifyArtifacts.ps1) требует ровно четыре файла, проверяет манифест, содержимое ZIP по Git, версии, ProductCode и равенство EXE внутри MSI переносимому EXE. Сохраните хеш манифеста отдельно в доверенной записи выпуска. На втором чистом компьютере с тем же коммитом повторите проверку обеих подписей и комплекта после передачи. Выдавайте только проверенные байты. Обычный конвейер собирает файлы заново и не применяет эту процедуру автоматически.

## 5. Повторите приёмку после скачивания

На независимом Windows-компьютере с утверждённым SDK используйте чистый проверенный клон и отдельную папку с четырьмя скачанными файлами. Получите SHA-256 манифеста, полное имя и SHA-256 сертификата издателя, версию SDK, номер версии и SHA коммита по независимому каналу. Скачанный архив не может сам подтвердить эти данные. Не запускайте из него скрипты.

```powershell
$ErrorActionPreference = 'Stop'
$dist = (Get-Item -LiteralPath (Read-Host 'Directory containing exactly four downloaded files')).FullName
$commit = Read-Host 'Approved full commit'
$version = Read-Host 'Approved version'
$pin = Read-Host 'Approved signed bundle manifest SHA-256'
$policy = @{
    SdkVersion = Read-Host 'Approved SDK version on this machine'
    ExpectedSubject = Read-Host 'Approved full certificate Subject'
    CertificateSha256 = Read-Host 'Approved certificate SHA-256'
}
$head = git rev-parse --verify HEAD
if ($LASTEXITCODE -or $head -cne $commit -or $commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Checkout mismatch' }
$changes = git status --porcelain
if ($LASTEXITCODE -or $changes) { throw 'Expected a clean checkout' }
if ($pin -notmatch '\A[0-9a-f]{64}\z' -or
    (Get-FileHash -LiteralPath (Join-Path $dist 'SHA256SUMS.txt') -Algorithm SHA256).Hash -ine $pin) {
    throw 'Signed manifest transfer mismatch'
}
& .\ci\VerifyArtifacts.ps1 -Dist $dist -Version $version -Commit $commit
& .\ci\VerifySignature.ps1 -Path (Join-Path $dist 'LumaPair.exe') @policy
& .\ci\VerifySignature.ps1 -Path (Join-Path $dist "LumaPair-$version-x64.msi") @policy
```

Сохраните результаты обеих проверок, время UTC и независимые хеши. Предупреждение SignTool, неизвестный издатель, отсутствие отметки времени, недоступная проверка отзыва или расхождение любого хеша блокируют выпуск. Проверьте ровно эти байты на отдельной чистой VM без внедрения ошибки в подписанный MSI. Повторная сборка или переподписание аннулирует предыдущую приёмку. Описание параметров [SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool) приведено в документации Microsoft.

### Границы проверки

[Get-AuthenticodeSignature](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.security/get-authenticodesignature?view=powershell-5.1) может выбрать подпись каталога. Скрипт допускает только встроенную Authenticode, проверяет точный Subject и SHA-256 сертификата основного издателя, наличие отметки времени и обе цепочки с проверкой назначения и [отзыва](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy.revocationmode?view=netframework-4.8.1). Затем SignTool выполняет `verify /pa /all /tw /v`. Используйте один сертификат без добавления вторичных подписей. Тип отметки RFC 3161 и алгоритмы фиксируются командой подписи. Скрипт не разбирает токен отметки и не устанавливает её протокол по тексту вывода.

Это контроль перед выпуском на текущую дату. Для него нужны актуальные доверенные корни, доступные промежуточные сертификаты и сведения об отзыве. При недоступности проверки остановите выпуск. Проверка старого файла после истечения сертификата требует отдельной оценки отметки времени.
