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

## Desktop controls · Управление экранами

The tray, shortcuts and theme run in the user session. [TrayPanel.cs](../src/UI/TrayPanel.cs) routes commands through the existing controller. An individual adjustment is temporary. The profile retains the previous source. [WheelInput.cs](../src/UI/WheelInput.cs) checks the current tray icon bounds or an explicit list of eligible desktop displays. Windows desktop names only select the target on the current desktop. The isolated worker still verifies the display ID before any write.

Трей, горячие клавиши и темы работают в сеансе пользователя. [TrayPanel.cs](../src/UI/TrayPanel.cs) передаёт команды общему контроллеру. Отдельные уровни действуют временно, прежний источник сохраняется в профиле. [WheelInput.cs](../src/UI/WheelInput.cs) проверяет границы значка или список доступных экранов. Имена экранов Windows нужны только для выбора на текущем рабочем столе. Перед записью отдельный процесс проверяет идентификатор устройства.

## Display and profile tests · Проверки экранов и профилей

[AdaptiveSync](../src/Automation/AdaptiveSync.cs) tracks linked displays. The controller starts its feedback delay when a write finishes. [Power tests](../tests/PowerTests.cs) exercise all seven event masks with local and service decisions. [Map tests](../tests/MapTests.cs) cover negative coordinates, overlapping displays, interrupted probes and brightness explanations. [Profile tests](../tests/ProfileTests.cs) check the JSON format, service limits, rollback and release URL validation. Automated tests use simulated devices and make no update requests.

[AdaptiveSync](../src/Automation/AdaptiveSync.cs) следит за выбранными экранами. Контроллер отсчитывает задержку для повторных показаний с момента завершения записи. [Проверки питания](../tests/PowerTests.cs) охватывают семь сочетаний событий со службой и без неё. [Тесты карты](../tests/MapTests.cs) проверяют отрицательные координаты, перекрытие экранов, прерывание диагностики и расчёт яркости. [Тесты профилей](../tests/ProfileTests.cs) проверяют формат JSON, ограничения службы, откат и адреса выпусков. Автотесты имитируют устройства и не запрашивают обновления.

[Workspace tests](../tests/WorkspaceTests.cs) check display matching and group membership. [Schedule tests](../tests/ScheduleTests.cs) cover overnight intervals. [Scene tests](../tests/SceneTests.cs) check brightness priorities and transitions. [Monitor control tests](../tests/MonitorControlTests.cs) simulate capability reports and command replies.

[Тесты рабочих мест](../tests/WorkspaceTests.cs) проверяют распознавание экранов и состав групп. [Тесты расписания](../tests/ScheduleTests.cs) охватывают переход через полночь. [Тесты автоматизации](../tests/SceneTests.cs) проверяют приоритеты правил яркости и плавные переходы. [Тесты управления монитором](../tests/MonitorControlTests.cs) имитируют список доступных функций и ответы на команды.

## RGB balance and Color Match · Баланс RGB и Color Match

[RgbEditor](../src/UI/RgbEditor.cs) keeps edits local until the user starts a preview. [RgbTrial](../src/App/RgbTrial.cs) journals the previous gains before sending a command to the isolated monitor worker. [RgbCommands](../src/Hardware/RgbCommands.cs) verifies support, mode, ranges and current values before a change and reads all three gains after each write. Automatic rollback uses a separate restore command. RGB history stays under `HKCU\Software\LumaPair\RGB`, outside the portable brightness profile.

[ColorSources](../src/Hardware/ColorSources.cs) reads the assigned ICC profile or a single requested desktop pixel. [RgbCharts](../src/UI/RgbCharts.cs) draws pink and turquoise frames for [the mobile page](../src/UI/PhoneMatch.html), which identifies the reference and target by color and samples their gray centers locally. [ColorMatch](../src/App/ColorMatch.cs) compares the relative channel ratios in approximate linear sRGB. The camera score measures tint differences. It must fall by at least 10% and 0.75 units to enable confirmation on the PC.

[PhoneSession](../src/App/PhoneSession.cs) starts a temporary HTTP listener on one private IPv4 address when the user requests a QR code. The browser sends six comma-separated RGB values, reference first. Keep URLs, QR codes and request headers out of logs. See [phone pairing and privacy](guide.en.md#color-match).

[Редактор](../src/UI/RgbEditor.cs) меняет настройки монитора только после запуска предпросмотра. [RgbTrial](../src/App/RgbTrial.cs) сохраняет прежние значения перед отправкой команды отдельному процессу. [RgbCommands](../src/Hardware/RgbCommands.cs) проверяет поддержку каналов, режим, диапазоны и текущие значения. После каждой записи процесс считывает все три канала. Для возврата предусмотрена отдельная команда. История RGB хранится в `HKCU\Software\LumaPair\RGB` отдельно от переносимого профиля яркости.

[ColorSources](../src/Hardware/ColorSources.cs) читает назначенный профиль ICC или выбранный пиксель рабочего стола. [RgbCharts](../src/UI/RgbCharts.cs) рисует малиновую и бирюзовую рамки. [Мобильная страница](../src/UI/PhoneMatch.html) определяет экраны по цвету рамок и измеряет серые поля в центре на самом телефоне. [ColorMatch](../src/App/ColorMatch.cs) сравнивает отношения каналов в приближённом линейном пространстве sRGB. Сохранение на компьютере становится доступным, когда оценка разницы оттенков снизилась хотя бы на 10% и на 0,75 единицы.

[PhoneSession](../src/App/PhoneSession.cs) по запросу QR-кода запускает временный HTTP-сервер на одном частном адресе IPv4. Браузер отправляет шесть чисел через запятую, начиная с RGB эталона. Не записывайте в журналы адреса сеансов, QR-коды и заголовки запросов. Подробнее о [подключении телефона и конфиденциальности](guide.ru.md#color-match).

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
| [site](../site/README.md) | Bilingual website and Pages checks | Двуязычный сайт и проверки Pages |
| [locales](../locales) | Embedded UTF-8 translations | Встроенные переводы в UTF-8 |

## Windows service · Служба Windows

The [MSI](../Installer/Build-Msi.ps1) installs one executable in Program Files. In unattended mode use `INSTALLSERVICE=1` to opt in or `INSTALLSERVICE=0` to opt out. Omitting the property keeps the previous machine setting on upgrade. Fresh installs default to the app alone. Windows Installer handles service start, stop, rollback and deletion. [Per-user installations require a separate migration](https://learn.microsoft.com/en-us/windows/win32/msi/major-upgrades). The MSI runs `--migrate` in the signed-in account after the machine transaction. The app retries this step when launched, including after a quiet install.

The service runs as LocalService. It evaluates the lid, sleep prevention, lock, idle and brightness rules. The session agent sends rule updates over a local named pipe and controls the displays. It handles app profiles, workspaces and weekly schedules locally. The service checks the active console session. The agent checks the server process ID against the Service Control Manager. A lost connection switches the agent to the same local rules until it can send a fresh snapshot.

[Установщик](../Installer/Build-Msi.ps1) помещает один EXE в Program Files. Для тихой установки со службой задайте `INSTALLSERVICE=1`, без неё — `INSTALLSERVICE=0`. Без параметра обновление сохраняет предыдущий выбор, а первая установка проходит без службы. Windows Installer управляет запуском, остановкой, откатом и удалением службы. Для [перехода с установки в профиль](https://learn.microsoft.com/en-us/windows/win32/msi/major-upgrades) MSI запускает `--migrate` с правами пользователя после успешной установки. Приложение повторяет проверку при первом запуске, в том числе после тихого обновления.

Служба работает от LocalService и рассчитывает правила гашения, предотвращения сна и ограничения яркости. Агент в сеансе Windows передаёт обновления через локальный именованный канал. Агент управляет экранами и сам обрабатывает профили приложений, рабочие места и недельное расписание. Служба проверяет номер активного сеанса, а агент сверяет процесс службы с диспетчером служб Windows. При разрыве связи агент применяет те же правила локально и повторяет передачу после подключения.

## Localization · Локализация

Keep the same numbered lines in every catalog. Use a tab between the ID and translation. The build validates keys, XAML labels and source strings, then compresses the catalogs into the EXE. The UI tests exercise all four tabs at two widths for each language. Keep S043–S086 compatible with the display worker.

Сохраняйте одинаковые номера строк во всех переводах. Отделяйте код от текста табуляцией. Сборка проверяет ключи, разметку и строки интерфейса и встраивает сжатые переводы в EXE. Тесты проверяют четыре вкладки при двух размерах окна на каждом языке. Строки S043–S086 используются для сообщений драйвера.

## GitHub Actions

The [Windows workflow](../.github/workflows/windows.yml) runs [Build.ps1](../Build.ps1) in Windows PowerShell 5.1. The [installer tests](../tests/InstallerTests.ps1) inspect the MSI in read-only mode. Running the local build leaves installed apps and services unchanged. A maintainer starts the release manually from GitHub Actions.

[Сценарий для Windows](../.github/workflows/windows.yml) запускает [Build.ps1](../Build.ps1) в Windows PowerShell 5.1. [Тесты установщика](../tests/InstallerTests.ps1) открывают MSI только для чтения. Локальная сборка не меняет установленные программы и службы. Ответственный за выпуск запускает публикацию вручную из GitHub Actions.

For a new version, update `Program.cs`, `app.manifest`, `Build.ps1` and `Build-Msi.ps1`. Generate a new ProductCode in the MSI and `LegacyUpgrade.Current`, retain UpgradeCode and ComponentCode, and update the changelog. Package identifiers and timestamps vary, so verify checksums against the same build.

Update [release notes](release.md), the [version badge](images/version.svg) and the versioned links in both READMEs, guides and [security instructions](../SECURITY.md). In **Actions → Windows → Run workflow**, select `main`. An empty `release_tag` builds and tests only. To publish, enter the exact version with a leading `v`. Publication checks the tag, current branch tip and hashes, then uploads the MSI, EXE and checksums from that run.

Для новой версии синхронизируйте номера в `Program.cs`, `app.manifest`, `Build.ps1` и `Build-Msi.ps1`. Смените ProductCode в MSI и `LegacyUpgrade.Current`. Сохраните UpgradeCode и ComponentCode. Обновите историю версий. Контрольные суммы относятся к конкретной сборке, поскольку идентификатор пакета и время сборки меняются.

Обновите [описание выпуска](release.md), [значок версии](images/version.svg) и ссылки на выпуск в обоих README, руководствах и [инструкциях по проверке файлов](../SECURITY.md). В **Actions → Windows → Run workflow** выберите `main`. Пустое поле `release_tag` запускает только сборку и тесты. Для выпуска укажите точную версию с буквой `v` в начале. После проверки тега, текущего коммита и контрольных сумм GitHub опубликует MSI, EXE и список сумм из этой сборки.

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
