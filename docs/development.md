# Build and test · Сборка и тестирование

[English](../README.md) · [Русский](../README.ru.md)

## Local build · Локальная сборка

Run this command at the project root in 64-bit Windows PowerShell 5.1 on Windows 10/11 with .NET Framework 4.8. No SDK or package restore is required.

Из корня проекта в 64-разрядной Windows PowerShell 5.1 на Windows 10/11 с .NET Framework 4.8 запустите команду ниже. SDK и загрузка пакетов не требуются.

~~~powershell
.\Build.ps1 -OutDir .\dist
~~~

The build generates icons, compresses XAML, compiles the test harness with warnings treated as errors, and runs tests against simulated displays. The tests do not change physical monitor brightness. Successful builds put the EXE and MSI in `dist`. Use `-NoMsi` to skip packaging. Off-screen screenshots go to `%LOCALAPPDATA%\LumaPair-Build`.

Сборка генерирует значок, сжимает XAML, компилирует тестовый EXE с предупреждениями как ошибками и запускает его. Тесты используют имитации мониторов. Реальные экраны не меняют яркость. После успешной проверки в `dist` появляются EXE и MSI. Ключ `-NoMsi` пропускает упаковку. Тестовые снимки лежат в `%LOCALAPPDATA%\LumaPair-Build`.

The default tests simulate shortcut registration, conflicts, rollback and Windows error 1459. They work without an interactive desktop. On an interactive Windows desktop, use `-TestNativeKeys` for an extra check that temporarily registers and releases all six shortcuts twice. It sends no keystrokes.

По умолчанию тесты имитируют регистрацию сочетаний, конфликты, отмену регистрации и ошибку Windows 1459. Для этого не нужен интерактивный рабочий стол. В интерактивном сеансе Windows параметр `-TestNativeKeys` дополнительно проверяет регистрацию и освобождение шести сочетаний два раза. Тест не нажимает клавиши.

## Layout · Структура

| Path | Purpose | Назначение |
| --- | --- | --- |
| [src/App](../src/App) | Startup, tray, settings and rules | Запуск, трей, настройки и правила |
| [src/Service](../src/Service) | Windows service, live policy, local pipe | Служба Windows, правила, локальный канал |
| [src/UI](../src/UI) | WPF window, presets and monitor controls | Окно WPF, режимы, настройки мониторов |
| [src/Automation](../src/Automation) | Windows events, scheduling and power restoration | События Windows, приоритеты, возврат питания |
| [src/Hardware](../src/Hardware) | WMI, DDC/CI and an isolated worker with timeouts | WMI, DDC/CI и процесс с тайм-аутом |
| [assets](../assets) | Icon generator | Генератор значка |
| [tests](../tests) | Rules, controller, device and UI tests | Проверки правил, контроллера, устройств и интерфейса |
| [Installer](../Installer) | Machine-wide MSI, optional service and upgrades | Установка для всех пользователей, выбор службы и обновление |
| [.github/workflows](../.github/workflows) | Windows build, tests and releases | Сборка, тесты и выпуск для Windows |
| [locales](../locales) | Embedded UTF-8 translations | Встроенные переводы в UTF-8 |

## Windows service · Служба Windows

The [MSI](../Installer/Build-Msi.ps1) installs one executable in Program Files. In unattended mode use `INSTALLSERVICE=1` to opt in or `INSTALLSERVICE=0` to opt out. Omitting the property keeps the previous machine setting on upgrade. Fresh installs default to the app alone. Windows Installer handles service start, stop, rollback and deletion. [Per-user installations require a separate migration](https://learn.microsoft.com/en-us/windows/win32/msi/major-upgrades). The MSI runs `--migrate` in the signed-in account after the machine transaction. The app retries this step when launched, including after a quiet install.

The service runs as LocalService. It evaluates the lid, sleep prevention, lock, idle and brightness rules. The session agent sends an updated profile over a local named pipe and stays the only process controlling the displays. The service checks the active console session. The agent checks the server process ID against the Service Control Manager. A lost connection switches the agent to the same local rules until it can send a fresh snapshot.

[Установщик](../Installer/Build-Msi.ps1) помещает один EXE в Program Files. Для тихой установки со службой задайте `INSTALLSERVICE=1`, без неё — `INSTALLSERVICE=0`. Без параметра обновление сохраняет предыдущий выбор, а первая установка проходит без службы. Windows Installer управляет запуском, остановкой, откатом и удалением службы. Для [перехода с установки в профиль](https://learn.microsoft.com/en-us/windows/win32/msi/major-upgrades) MSI запускает `--migrate` с правами пользователя после успешной установки. Приложение повторяет проверку при первом запуске, в том числе после тихого обновления.

Служба работает от LocalService и рассчитывает правила гашения, предотвращения сна и ограничения яркости. Агент в сеансе Windows передаёт обновления через локальный именованный канал. Только он отправляет команды экранам. Служба проверяет номер активного сеанса, а агент сверяет процесс службы с диспетчером служб Windows. При разрыве связи агент применяет те же правила локально и повторяет передачу после подключения.

## Localization · Локализация

Keep the same numbered lines in every catalog. Use a tab between the ID and translation. The build validates keys, XAML labels and source strings, then compresses the catalogs into the EXE. The UI tests exercise all four tabs at two widths for each language. Keep S043–S086 compatible with the display worker.

Сохраняйте одинаковые номера строк во всех переводах. Отделяйте код от текста табуляцией. Сборка проверяет ключи, разметку и строки интерфейса и встраивает сжатые переводы в EXE. Тесты проверяют четыре вкладки при двух размерах окна на каждом языке. Строки S043–S086 используются для сообщений драйвера.

## GitHub Actions

The [Windows workflow](../.github/workflows/windows.yml) runs [Build.ps1](../Build.ps1) in Windows PowerShell 5.1. The [installer tests](../tests/InstallerTests.ps1) inspect the MSI in read-only mode. Running the local build leaves installed apps and services unchanged. A maintainer starts the release manually from GitHub Actions.

[Сценарий для Windows](../.github/workflows/windows.yml) запускает [Build.ps1](../Build.ps1) в Windows PowerShell 5.1. [Тесты установщика](../tests/InstallerTests.ps1) открывают MSI только для чтения. Локальная сборка не меняет установленные программы и службы. Ответственный за выпуск запускает публикацию вручную из GitHub Actions.

For a new version, update `Program.cs`, `app.manifest`, `Build.ps1` and `Build-Msi.ps1`. Generate a new ProductCode in the MSI and `LegacyUpgrade.Current`, retain UpgradeCode and ComponentCode, and update the changelog. Package identifiers and timestamps vary, so verify checksums against the same build.

Update [release notes](release.md) and the versioned links in both READMEs and guides. In **Actions → Windows → Run workflow**, select `main`. An empty `release_tag` builds and tests only. To publish, enter the exact version with a leading `v`. Publication checks the tag, current branch tip and hashes, then uploads the MSI, EXE and checksums from that run.

Для новой версии синхронизируйте номера в `Program.cs`, `app.manifest`, `Build.ps1` и `Build-Msi.ps1`. Смените ProductCode в MSI и `LegacyUpgrade.Current`. Сохраните UpgradeCode и ComponentCode. Обновите историю версий. Контрольные суммы относятся к конкретной сборке, поскольку идентификатор пакета и время сборки меняются.

Обновите [описание выпуска](release.md) и ссылки с номером версии в обоих README и руководствах. В **Actions → Windows → Run workflow** выберите `main`. Пустое поле `release_tag` запускает только сборку и тесты. Для выпуска укажите точную версию с буквой `v` в начале. После проверки тега, текущего коммита и контрольных сумм GitHub опубликует MSI, EXE и список сумм из этой сборки.

## Download counts · Статистика загрузок

The [GitHub release API](https://api.github.com/repos/Mentagra/LumaPair/releases/latest) reports a separate count for each file. Repeat downloads count too. The figures do not measure unique installations.

[API выпусков GitHub](https://api.github.com/repos/Mentagra/LumaPair/releases/latest) показывает число загрузок каждого файла. В эту статистику входят повторные скачивания. По ней нельзя определить количество установок.

~~~powershell
(Invoke-RestMethod https://api.github.com/repos/Mentagra/LumaPair/releases/latest).assets |
    Select-Object name, size, download_count
~~~

## Hardware check · Проверка на оборудовании

1. Record both levels and check 1:1 synchronization with zero offset. Запишите исходные уровни и проверьте синхронизацию 1:1 при нулевой поправке.
2. Check a per-screen offset, a cap and timer cancellation. Проверьте поправку, лимит и отмену таймера.
3. Test blanking on one external monitor with the physical power button within reach. При проверке гашения выберите один внешний экран. Держите кнопку питания под рукой.
4. Restore the initial levels and check that the profile persists after a restart. Верните исходные значения и проверьте сохранение профиля после перезапуска.
