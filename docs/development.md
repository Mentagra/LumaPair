# Build and test · Сборка и тестирование

[English](../README.md) · [Русский](../README.ru.md)

## 2.0.0

The [release notes](release.md) cover upgrading, brightness matching and the phone workflow. The public EXE and MSI are unsigned. Check the [file hashes](../SECURITY.md#checking-downloads) before use.

[Заметки к выпуску](release.md) описывают обновление, подбор яркости и съёмку с телефона. У EXE и MSI нет подписи издателя. Перед запуском [сверьте хеши](../SECURITY.md#проверка-файлов).

| Check / Проверка | Expected / Ожидается |
| --- | --- |
| ProductVersion, MSI and About / Версия продукта, MSI и окно «О программе» | `2.0.0` |
| FileVersion / Версия EXE | `2.0.0.20` |
| AssemblyVersion, app.manifest | `2.0.0.0` |
| ProductCode | `{BBD4BD52-DC97-403D-A2A4-0592433E1058}` |
| UpgradeCode | `{6E7575D9-C20F-4D0A-B6C2-793E102EE1E5}` |
| Installer / Установщик | `LumaPair-2.0.0-x64.msi` |

Windows Installer sees RC6 and 2.0.0 as the same product version. The `LPEQ` condition allows a single known prerelease code from Preview 1 through RC6. The 20 entries use 252 of the 255 available characters. The [installer tests](../tests/InstallerTests.ps1) check the complete condition, reject mixed identities and evaluate 116 plans in English and Russian. These tests do not install the application. Retest the exact distribution files on a disposable VM, including the upgrade from RC6. Record the results of interactive acceptance separately.

Для Windows Installer у RC6 и 2.0.0 одна версия продукта. Условие `LPEQ` допускает один известный код предварительной сборки от Preview 1 до RC6. На 20 кодов уходит 252 символа из 255. [Тесты установщика](../tests/InstallerTests.ps1) проверяют условие целиком, отклоняют сочетания кодов и рассчитывают 116 сценариев для двух языков. Для реальной установки на одноразовой ВМ возьмите именно файлы, подготовленные к распространению. Проверьте в том числе переход с RC6. Запишите результаты интерактивной проверки отдельно.

## Desktop controls · Управление экранами

The tray, shortcuts and theme run in the user session. [TrayPanel.cs](../src/UI/TrayPanel.cs) routes commands through the existing controller. An individual adjustment is temporary. The profile retains the previous source. [WheelInput.cs](../src/UI/WheelInput.cs) checks the current tray icon bounds or an explicit list of eligible desktop displays. Windows desktop names only select the target on the current desktop. The isolated worker still verifies the display ID before any write.

Трей, горячие клавиши и темы работают в сеансе пользователя. [TrayPanel.cs](../src/UI/TrayPanel.cs) передаёт команды общему контроллеру. Отдельные уровни действуют временно, прежний источник сохраняется в профиле. [WheelInput.cs](../src/UI/WheelInput.cs) проверяет границы значка или список доступных экранов. Имена экранов Windows нужны только для выбора на текущем рабочем столе. Перед записью отдельный процесс проверяет идентификатор устройства.

## Display and profile tests · Проверки экранов и профилей

[AdaptiveSync](../src/Automation/AdaptiveSync.cs) tracks linked displays. The controller starts its feedback delay when a write finishes. [Power tests](../tests/PowerTests.cs) exercise all seven event masks with local and service decisions. [Map tests](../tests/MapTests.cs) cover negative coordinates, overlapping displays, interrupted probes and brightness explanations. [Profile tests](../tests/ProfileTests.cs) check the JSON format, service limits, rollback and release URL validation. Automated tests use simulated devices and make no update requests.

[AdaptiveSync](../src/Automation/AdaptiveSync.cs) следит за выбранными экранами. Контроллер отсчитывает задержку для повторных показаний с момента завершения записи. [Проверки питания](../tests/PowerTests.cs) охватывают семь сочетаний событий со службой и без неё. [Тесты карты](../tests/MapTests.cs) проверяют отрицательные координаты, перекрытие экранов, прерывание диагностики и расчёт яркости. [Тесты профилей](../tests/ProfileTests.cs) проверяют формат JSON, ограничения службы, откат и адреса выпусков. Автотесты имитируют устройства и не запрашивают обновления.

## RGB balance · Баланс RGB

[RgbEditor](../src/UI/RgbEditor.cs) displays a local draft and [neutral patches](../src/UI/RgbCharts.cs). [RgbTrial](../src/App/RgbTrial.cs) records recovery data before submitting a preview through the existing monitor worker. [RgbCommands](../src/Hardware/RgbCommands.cs) checks gain support, the reported mode, expected levels and readback. RGB values remain in the user profile under `HKCU\Software\LumaPair\RGB`. They are never applied by the service. See the [RGB test plan](rgb-checklist.md#english).

[Редактор](../src/UI/RgbEditor.cs) показывает выбранные значения и [нейтральные образцы](../src/UI/RgbCharts.cs). [Контроллер предпросмотра](../src/App/RgbTrial.cs) записывает данные для восстановления до отправки команды. [Обработчик RGB](../src/Hardware/RgbCommands.cs) проверяет поддержку каналов, доступные сведения о режиме и показания до и после записи. Значения остаются в разделе `HKCU\Software\LumaPair\RGB` текущего пользователя. Служба их не применяет. См. [план проверки](rgb-checklist.md#русский).

### Color Match

[ColorSources](../src/Hardware/ColorSources.cs) reads the assigned ICC files and samples an explicitly selected desktop pixel. [ColorMatch](../src/App/ColorMatch.cs) linearizes camera RGB approximately as sRGB, subtracts the mean log ratio of the channels and reports 100 times the RMS of the residuals. A score under 1.5 is treated as inconclusive. The suggested step attenuates channels by at most 12% for a photo or 6% for ICC, before rounding. The camera result must improve by at least 0.75 score units and 10% before confirmation. These are provisional heuristics.

[RgbCharts](../src/UI/RgbCharts.cs) draws a square for each phone target. On a 100-unit side, a 12-unit pink (`#FF1060`, reference) or turquoise (`#00F5D0`, adjusted display) frame encloses a 76-unit dark square (`#101010`) and a 60-unit gray center (`#808080`). The [embedded page](../src/UI/PhoneMatch.html) checks the color and dark inner border of each numbered frame. It samples the gray center on the phone, one screen per photo in the order provided by the PC.

The phone looks for colored outlines and independently searches for gray centers separated from the outer band by a dark border. The second detector samples 32 directions to handle perspective, small gaps and frames touching other colored objects. If needed it repeats the search at different exposure thresholds. The median outer sample inside the gray patch provides a check for central reflections. If a shot fails, the phone keeps earlier readings from this round and asks for another picture of that screen.

[PhoneSession](../src/App/PhoneSession.cs) serves the page from one private IPv4 address on demand. Pressing **Compare on PC** posts one RGB triplet per screen in numbered order. During the 90-second preview the user takes two more photos and presses **Check the new colors** to send the reference and current screen readings. Both interfaces use the same outcome from RgbTrial. Saving requires a local confirmation, a fresh monitor reading and a successful profile write. The session token authenticates requests without protecting against a party that can observe or alter LAN traffic. Do not log the URL or headers. The service, updater and brightness engine never start a listener. The required phone page fixtures use only built-in Node modules.

Each preview submission can carry a random 96-bit ID in the optional `X-LumaPair-Attempt` header. The PC returns the accepted ID in `/stage` only when requesting a retake in the next round. If the POST response was lost, the page reuses one reading only when the ID matches. If the ID is missing or belongs to another tab, the page asks for two new photos. Keep these IDs in memory only. They grant no access.

[ColorSources](../src/Hardware/ColorSources.cs) читает назначенные профили ICC и выбранный пользователем пиксель рабочего стола. [ColorMatch](../src/App/ColorMatch.cs) приближённо переводит RGB камеры в линейное пространство sRGB. Из логарифмов отношений каналов вычитается их среднее. Оценка равна среднеквадратичному значению остатков, умноженному на 100. При оценке ниже 1,5 поправка не предлагается. До округления каналы уменьшаются максимум на 12% по фото или на 6% по ICC. Сохранение результата по фото возможно при уменьшении оценки хотя бы на 0,75 единицы и на 10%. Пороги предварительные.

[RgbCharts](../src/UI/RgbCharts.cs) рисует на каждом экране квадратную мишень со стороной 100 условных единиц. Рамка шириной 12 единиц у эталона малиновая (`#FF1060`), у настраиваемого экрана бирюзовая (`#00F5D0`). Внутри расположены тёмный квадрат со стороной 76 (`#101010`) и серый со стороной 60 (`#808080`). [Встроенная страница](../src/UI/PhoneMatch.html) на телефоне проверяет цвет рамки и тёмную полосу внутри неё, затем измеряет серое поле в центре. Пользователь снимает экраны по одному в порядке нумерации.

Телефон ищет цветные контуры и независимо от них проверяет серые поля, окружённые тёмной полосой. Второй алгоритм проверяет 32 направления, чтобы распознать рамки при наклоне камеры, небольших разрывах контура и соседстве с цветными объектами. При необходимости он повторяет поиск с другими порогами освещённости. Сравнение с медианой по периферии серого поля помогает обнаружить блик в центре. При неудаче телефон сохраняет предыдущие замеры этой серии и просит переснять только текущий экран.

[PhoneSession](../src/App/PhoneSession.cs) по команде пользователя открывает страницу на одном частном адресе IPv4. По кнопке **Сравнить на компьютере** браузер отправляет по три значения RGB для каждого экрана по порядку. Во время пробы на 90 секунд нужно заново снять эталон и текущий монитор и нажать **Проверить новые цвета**. Оба интерфейса получают общий результат из RgbTrial. Чтобы сохранить настройки, требуется подтверждение на компьютере, повторное чтение RGB монитора и успешная запись в профиль. Ключ сеанса ограничивает доступ, но не защищает от перехвата или изменения трафика в локальной сети. Не записывайте адрес подключения и заголовки запросов в журналы. Служба, механизм обновлений и управление яркостью не открывают сетевой порт. Обязательные проверки логики мобильной страницы используют встроенные модули Node.js.

При каждой отправке замера во время пробы браузер может добавить случайный 96-битный идентификатор в заголовок `X-LumaPair-Attempt`. ПК возвращает идентификатор принятого замера в `/stage`, только если на следующем шаге просит переснять экран. Если ответ на POST потерялся, страница сохранит один из замеров только при совпадении идентификаторов. Если идентификатор отсутствует или ПК принял замер из другой вкладки, нужно переснять оба экрана. Идентификаторы хранятся только в памяти и не дают доступа к сеансу.

The [runtime loader](../ci/NodeRuntime.ps1) pins Node.js and verifies cached files. Run `.\Build.ps1 -TestPhonePage -UsePinnedNode` for the same required checks. Missing or skipped phone tests fail the job.

[Сценарий загрузки](../ci/NodeRuntime.ps1) проверяет версию Node.js и файлы в кэше. Если тест страницы телефона пропущен, задание завершается ошибкой.

## Local build · Локальная сборка

Run the full build from the project root in 64-bit Windows PowerShell 5.1 on Windows 10/11 with .NET Framework 4.8. The first run downloads the pinned Node.js runtime unless it is already cached. The build verifies its SHA-256 and publisher before use.

Для полной проверки откройте корень проекта в 64-разрядной Windows PowerShell 5.1 на Windows 10/11 с .NET Framework 4.8. Если в кэше нет нужной версии Node.js, сборка скачает её. Перед запуском проверяются SHA-256 и подпись издателя.

~~~powershell
.\Build.ps1 -OutDir .\dist -TestPhonePage -UsePinnedNode
~~~

The build generates icons, compresses XAML, compiles the test harness with warnings treated as errors, and runs tests against simulated displays. The tests do not change physical monitor brightness. Successful builds put the EXE and MSI in `dist`. Use `-NoMsi` to skip packaging. Off-screen screenshots go to `%LOCALAPPDATA%\LumaPair-Build`.

Сборка генерирует значок, сжимает XAML, компилирует тестовый EXE с предупреждениями как ошибками и запускает его. Тесты используют имитации мониторов. Реальные экраны не меняют яркость. После успешной проверки в `dist` появляются EXE и MSI. Ключ `-NoMsi` пропускает упаковку. Тестовые снимки лежат в `%LOCALAPPDATA%\LumaPair-Build`.

CI tests shortcut registration, conflicts, rollback and Windows error 1459 with a simulated keyboard backend. The Windows runner has no interactive desktop. On an interactive Windows desktop, use `-TestNativeKeys` for an extra check that temporarily registers and releases all six shortcuts twice. It sends no keystrokes.

В CI не требуется интерактивный рабочий стол. Тесты имитируют регистрацию сочетаний, конфликты, отмену регистрации и ошибку Windows 1459. В интерактивном сеансе Windows параметр `-TestNativeKeys` дополнительно проверяет регистрацию и освобождение шести сочетаний два раза. Тест не нажимает клавиши.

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
| [ci](../ci) | Packaging and releases | Подготовка архивов и выпуск |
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

[Windows](../.github/workflows/windows.yml) runs the full desktop, camera, site and MSI checks. A second job downloads the four files and validates every entry in the source ZIP against the commit. Neither job publishes a release. The service and installer lab scripts use example identifiers for offline tests. Never run installation experiments on a working PC.

[Pages](../.github/workflows/pages.yml) tests the two supported site versions. Deployment requires a manual run on main with the approved tag, commit and four SHA-256 values. The last job fetches the deployed files and compares their hashes.

[Сборка Windows](../.github/workflows/windows.yml) проверяет приложение, камеру, сайт и MSI. Второе задание скачивает комплект и сверяет исходники в ZIP с коммитом. Выпуск не публикуется автоматически. В тестах стенда используются условные идентификаторы. Проводите установочные испытания только на отдельной одноразовой ВМ.

[Pages](../.github/workflows/pages.yml) проверяет обе версии сайта. Для публикации вручную запустите задание на main с проверенными тегом, коммитом и четырьмя SHA-256. Последний этап скачивает опубликованные файлы и сверяет хеши.

## Hardware check · Проверка на оборудовании

1. Record both levels. With a linear curve and no limits, select **Use calibrated brightness** if offered and check 1:1 sync. Запишите исходные уровни. При линейной калибровке без ограничений выберите **По калибровке**, если пункт доступен, и проверьте синхронизацию 1:1.
2. Choose a target under **Set to**. Verify the saved adjustment follows the source, then check limits, timer cancellation and a temporary individual level. Выберите цель в столбце **Вручную**. Проверьте сохранение поправки при смене яркости источника, ограничения, отмену таймера и временный отдельный уровень.
3. Test blanking on one external monitor with the physical power button within reach. При проверке гашения выберите один внешний экран. Держите кнопку питания под рукой.
4. Restore the initial levels and check that the profile persists after a restart. Верните исходные значения и проверьте сохранение профиля после перезапуска.
