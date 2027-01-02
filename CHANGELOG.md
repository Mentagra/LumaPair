# LumaPair changelog · История версий

[English](README.md) · [Русский](README.ru.md) · [Releases](https://github.com/Mentagra/LumaPair/releases)

## [2.0.0](https://github.com/Mentagra/LumaPair/releases/tag/v2.0.0) · 2027-01-02

### English · Match brightness across the range

[Windows installer · 412 KiB](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair-2.0.0-x64.msi) · [Portable EXE · 703.5 KiB](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/SHA256SUMS.txt) · [User guide](https://github.com/Mentagra/LumaPair/blob/v2.0.0/docs/guide.en.md)

- Match a monitor to your laptop at several brightness levels. Compare the light gray bars, save a point, then repeat at a different level. LumaPair calculates the levels in between.
- Choose a target percentage under **Set to** while keeping sync on. When the laptop was the source, its brightness keys can take control again after you use the shared slider.
- Open **RGB** on a trusted network. With two ready displays in Extend mode, the QR code appears automatically. Photograph each numbered frame separately. During the 90-second trial, photograph the reference and the adjusted monitor again before saving on the PC.
- Photos stay on the phone. The local page sends RGB readings and session data over unencrypted HTTP. Keep the QR code private.
- Before updating, finish any trials and quit LumaPair from the tray in each Windows session. Leave the old version installed. The x64 MSI offers a choice of whether to use the Windows service.

The EXE and MSI are unsigned. Compare each download with the checksums above. In **Settings → About**, look for **2.0.0**. The EXE file version is `2.0.0.20`.

### Русский · Подбор яркости на нескольких уровнях

[Установщик Windows · 412 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair-2.0.0-x64.msi) · [Переносной EXE · 703,5 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v2.0.0/SHA256SUMS.txt) · [Руководство](https://github.com/Mentagra/LumaPair/blob/v2.0.0/docs/guide.ru.md)

- Подберите яркость монитора для нескольких уровней яркости ноутбука. Сравните светло-серые полосы, сохраните точку и повторите при другой яркости. Промежуточные значения LumaPair рассчитает сама.
- В столбце **Вручную** выберите нужный процент, сохранив синхронизацию. Если источником был ноутбук, после общего ползунка можно вернуться к управлению клавишами яркости.
- В доверенной сети нажмите **RGB**. Когда на расширенном рабочем столе готовы два экрана, QR-код появится автоматически. Снимите каждую рамку отдельно по порядку. За 90 секунд пробы снова снимите эталон и настраиваемый монитор. Подтвердите результат на компьютере.
- Фото остаются на телефоне. Страница передаёт значения RGB и данные сеанса по локальному HTTP без шифрования. Никому не показывайте QR-код.
- Перед обновлением завершите пробы и выберите **Выйти** в меню значка LumaPair у часов во всех сеансах Windows. Оставьте прежнюю версию установленной. Установщик MSI x64 предложит выбрать, нужна ли служба Windows.

У EXE и MSI нет цифровой подписи издателя. Сверьте каждый файл с контрольными суммами выше. В разделе **Настройки → О программе** указано **2.0.0**, версия файла EXE — `2.0.0.20`.

## [1.6.0](https://github.com/Mentagra/LumaPair/releases/tag/v1.6.0)

### English · RGB balance and Color Match

[Windows installer · 332 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair-1.6.0-x64.msi) · [Portable EXE · 512.5 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/SHA256SUMS.txt) · [User guide](https://github.com/Mentagra/LumaPair/blob/v1.6.0/docs/guide.en.md)

If white looks warmer on one monitor, open **Screens → RGB** beside the external display. Choose a reference screen and compare the same white and gray patches side by side. Only the selected external monitor receives RGB adjustments.

#### Match colors by eye

- Choose **Neutral**, **Warm**, **Cool** or **Reading**. Fine-tune each channel with sliders or adjust the tint in small steps.
- Select **Preview for 20 seconds** to try the draft on the monitor. Select **Keep changes** to confirm. **Revert**, closing the editor or letting the timer expire asks LumaPair to restore the previous values.
- The original and saved balances stay on this PC, separate from brightness profiles. If a preview is interrupted, reconnect the display in the same color mode, select **Refresh** and check **Previous RGB**. LumaPair never applies RGB automatically at startup or reconnection.

#### Color Match

- **Phone camera (experimental).** Scan the QR code and fit both colored frames fully in one photo. The phone identifies the pink reference frame and turquoise target frame, then samples their gray centers. If detection fails, it retries and shows guidance. Click either chart on the PC to return to the controls.
- **Before and after.** Check the markers and tap **Send RGB values to the PC**. Review the suggested correction on the PC, start a **45-second preview**, then take a fresh photo from the same position and send the new readings. A clear improvement unlocks **Keep changes**. Otherwise LumaPair tries to restore the previous gains.
- **Eyedropper.** Compare the RGB and HEX values of two digital pixels. Identical pixel values can look different on different panels.
- **ICC profiles.** Compare the white points of the Windows display profiles. When both provide sufficient data, try a small correction with the standard preview. The profiles stay unchanged.

**Privacy.** The browser processes photos on your phone and sends six numbers with a session key when you confirm. The local HTTP connection is unencrypted. Use a trusted private network and keep the QR code private. Sessions expire after ten minutes. The phone page supports English and Russian.

**Compatibility.** The monitor must expose all three RGB gains over DDC/CI. Some monitors require a custom color mode. Phone processing, lighting and reflections can affect the estimate. For accurate measurements, use a colorimeter.

**Upgrade.** Quit LumaPair from the tray, run the MSI over your current installation and reopen LumaPair from Start. Your settings carry over. Keep the service selected if you use it.

Windows 10/11 x64 with .NET Framework 4.8. The downloads are unsigned. [Verify the files](https://github.com/Mentagra/LumaPair/blob/v1.6.0/SECURITY.md#checking-downloads).

---

### Русский · Баланс RGB и Color Match

[Установщик Windows · 332 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair-1.6.0-x64.msi) · [EXE без установки · 512,5 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.6.0/SHA256SUMS.txt) · [Руководство](https://github.com/Mentagra/LumaPair/blob/v1.6.0/docs/guide.ru.md)

Если белый цвет на одном экране кажется теплее, откройте **Экраны → RGB** у внешнего монитора. Выберите эталонный экран и сравните одинаковые белые и серые поля. Настройки RGB изменятся только на выбранном внешнем мониторе.

#### Подбор на глаз

- Выберите режим **Нейтральный**, **Тёплый**, **Холодный** или **Чтение**. Настройте каналы ползунками или меняйте оттенок небольшими шагами.
- Нажмите **Предпросмотр на 20 с**, чтобы попробовать новые значения на мониторе. Для подтверждения нажмите **Сохранить изменения**. При нажатии **Вернуть**, закрытии редактора или по истечении времени LumaPair попытается восстановить прежние значения.
- Исходный и сохранённый баланс остаются на этом компьютере отдельно от профилей яркости. Если предпросмотр прервался, подключите монитор в прежнем цветовом режиме, нажмите **Обновить** и проверьте **Прежние RGB**. При запуске и переподключении LumaPair не меняет RGB автоматически.

#### Color Match

- **Камера телефона (экспериментально).** Отсканируйте QR-код и снимите обе цветные рамки целиком в одном кадре. Телефон найдёт малиновую рамку эталона и бирюзовую рамку настраиваемого экрана, затем измерит серые поля в центре. При сбое он повторит поиск и покажет подсказку. Чтобы вернуться к настройкам, нажмите на любую рамку на ПК.
- **Сравнение до и после.** Проверьте метки и нажмите **Отправить значения RGB на ПК**. На компьютере оцените поправку и запустите **Предпросмотр на 45 секунд**. С того же места сделайте новый снимок и отправьте повторный замер. При заметном улучшении станет доступна кнопка **Сохранить изменения**. Иначе LumaPair попытается вернуть прежние значения.
- **Пипетка.** Сравните значения RGB и HEX двух цифровых пикселей. Даже при одинаковых числах цвет может выглядеть по-разному.
- **Профили ICC.** Сравните точки белого в профилях экранов Windows. Если в обоих профилях хватает данных, можно попробовать небольшую поправку в обычном предпросмотре. Профили останутся без изменений.

**Конфиденциальность.** Браузер обрабатывает снимки на телефоне и по вашей команде отправляет на компьютер шесть чисел с ключом сеанса. Локальное соединение HTTP работает без шифрования. Используйте доверенную частную сеть и никому не передавайте QR-код. Сеанс завершается через десять минут. Страница на телефоне доступна на русском и английском языках.

**Совместимость.** Монитор должен поддерживать управление всеми тремя каналами RGB через DDC/CI. На некоторых моделях нужно включить пользовательский режим цвета. На оценку влияют освещение, блики и обработка снимка телефоном. Для точных измерений понадобится колориметр.

**Как обновиться.** Выйдите из LumaPair через трей, запустите MSI поверх текущей версии и откройте приложение из меню «Пуск». Настройки сохранятся. Если используете службу, оставьте её включённой в мастере.

Для Windows 10/11 x64 с .NET Framework 4.8. У файлов нет цифровой подписи издателя. [Как проверить файлы](https://github.com/Mentagra/LumaPair/blob/v1.6.0/SECURITY.md#проверка-файлов).

## [1.5.0](https://github.com/Mentagra/LumaPair/releases/tag/v1.5.0)

### English · Brightness automation

[Windows installer · 276 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair-1.5.0-x64.msi) · [Portable EXE · 398 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/SHA256SUMS.txt) · [User guide](https://github.com/Mentagra/LumaPair/blob/v1.5.0/docs/guide.en.md)

Use **Presets → Automation** to set up a desk, schedule or app profile. For example, keep the laptop as the source during the day, lower the brightness of the linked displays at a scheduled time in the evening, and give your photo editor its own level.

#### Eight new controls

1. **Workspaces** recall the source and linked screens when the same set of displays reconnects. Disconnecting the setup restores your previous settings.
2. **App profiles** adjust linked displays while a chosen app is in the foreground. The app takes priority over the schedule. Moving the slider turns automatic brightness off until you resume it from the tray or Automation.
3. **Smooth transitions** spread changes over 0.5–10 seconds. Limits still take effect immediately.
4. **Weekly schedules** support multiple intervals per day, overnight periods and gradual changes between two levels.
5. **Saved groups** apply a brightness level to a named set of screens in one step.
6. **Presentation and cinema** suspends idle dimming and blanking for 15–240 minutes. Lid, lock and Windows sleep rules stay active.
7. **Brightness ranges** set a minimum and maximum for each linked screen. A stricter active limit can override the minimum.
8. **Monitor controls** on the screen map adjust contrast, volume and HDMI or DisplayPort inputs on supported displays. Switching inputs requires confirmation. You may need the monitor buttons to switch back.

#### Coming from 1.2.2?

This update also adds a compact tray panel, mouse wheel controls, editable shortcuts, light and dark themes, a screen map, five-point calibration and per-screen power rules. You can follow the last screen adjusted, inspect the current brightness, run diagnostics, export or import a profile, and check for updates on demand.

A slow display now has its own timeout. Closing the lid can interrupt a pending read. Background polling slows down on battery after 30 seconds of stable operation.

**Upgrade** — Quit LumaPair from the tray, run the MSI over the existing installation and open LumaPair from Start. Your settings carry over. Keep the service selected if you use it. New schedules and app profiles start empty. Smooth transitions are off by default.

Windows 10/11 x64 with .NET Framework 4.8. The downloads are unsigned. [Verify the files](https://github.com/Mentagra/LumaPair/blob/v1.5.0/SECURITY.md#checking-downloads). Exported profiles may contain app names and schedules. Keep them private.

---

### Русский · Автоматизация яркости

[Установщик Windows · 276 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair-1.5.0-x64.msi) · [EXE без установки · 398 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/SHA256SUMS.txt) · [Руководство](https://github.com/Mentagra/LumaPair/blob/v1.5.0/docs/guide.ru.md)

Откройте **Режимы → Автоматизация**. Например, днём можно синхронизировать экраны с ноутбуком, вечером снижать яркость по расписанию, а для работы в фоторедакторе задать отдельный уровень.

#### Восемь новых возможностей

1. **Рабочие места** запоминают источник яркости и связанные экраны. При подключении того же набора мониторов LumaPair узнает рабочее место, а при отключении вернёт прежние настройки.
2. **Профили приложений** меняют яркость связанных экранов, пока активно окно выбранной программы. Профиль важнее расписания. Ручное движение ползунка отключает автояркость. Включить её снова можно из трея или в разделе «Автоматизация».
3. **Плавные переходы** меняют яркость за 0,5–10 секунд. Ограничения действуют сразу.
4. **Расписание на неделю** поддерживает несколько интервалов в день, переход через полночь и постепенное изменение яркости между двумя уровнями.
5. **Сохранённые группы** позволяют одним действием применить выбранную яркость к нескольким экранам.
6. **Презентация и кино** на 15–240 минут отключает затемнение и гашение при бездействии. Правила крышки, блокировки и сна Windows остаются в силе.
7. **Диапазон яркости** задаёт минимум и максимум для каждого связанного экрана. Более строгое ограничение может снизить яркость ниже минимума.
8. **Управление монитором** на карте экранов позволяет менять контрастность, громкость и вход HDMI или DisplayPort, если монитор поддерживает эти команды. Переключение входа нужно подтвердить. Для возврата могут понадобиться кнопки монитора.

#### Обновляетесь с 1.2.2?

В эту версию также вошли мини-панель в трее, управление колесом мыши, настройка горячих клавиш, светлая и тёмная темы, карта экранов, калибровка по пяти точкам и отдельные правила гашения для каждого монитора. Можно синхронизировать яркость по последнему изменённому экрану, посмотреть причины текущего уровня, запустить диагностику, перенести профиль и проверить обновления по запросу.

У каждого монитора теперь своё время ожидания ответа. Закрытие крышки может прервать опрос. При работе от батареи через 30 секунд стабильной работы фоновые проверки идут вдвое реже.

**Как обновиться** — выйдите из LumaPair через трей, запустите MSI поверх установленной версии и откройте приложение из меню «Пуск». Настройки сохранятся. Если используете службу, оставьте её включённой в мастере. Новые расписания и профили приложений изначально пустые, плавные переходы выключены.

Для Windows 10/11 x64 с .NET Framework 4.8. У файлов нет цифровой подписи издателя. [Как проверить файлы](https://github.com/Mentagra/LumaPair/blob/v1.5.0/SECURITY.md#проверка-файлов). Экспортированный профиль может содержать названия программ и расписания. Не публикуйте его.

## [1.2.2](https://github.com/Mentagra/LumaPair/releases/tag/v1.2.2) · Timed pause · Пауза на время

- Choose **Set pause duration** in the main window or tray menu. Help uses the same wording. The labels match across all 16 interface languages.
- Buttons at the bottom of the window now fit their labels. Long status messages wrap onto another line.
- Pause durations, timer behavior and display settings stay the same.

- Команда **Пауза на время** в окне, меню трея и справке теперь называется одинаково на каждом из 16 языков интерфейса.
- Ширина кнопок внизу окна подстраивается под надписи. Длинные сообщения о состоянии переносятся на следующую строку.
- Длительность паузы, работа таймера и настройки экранов не изменились.

## [1.2.1](https://github.com/Mentagra/LumaPair/releases/tag/v1.2.1) · First public release · Первый публичный выпуск

The public Git history starts with 1.2.1. The notes below also cover earlier development versions. This release includes the changes from the 1.2.0 test build and a fix for displays that wake repeatedly while the lid is closed.

- LumaPair retries standby at most once after a monitor reports an unexpected wake. A status link opens **Settings → Fully power off monitors**. Enabling this option affects every display selected for power control. Some displays need their physical button to wake.
- After a display confirms full power-off, LumaPair leaves it alone until a wake request.

Публичная история Git начинается с 1.2.1. Ниже также описаны ранние этапы разработки. В выпуск вошли изменения тестовой версии 1.2.0 и исправление для мониторов, которые сами включаются при закрытой крышке.

- Если монитор сообщает о самопробуждении, LumaPair повторяет команду ожидания не более одного раза. Ссылка в строке состояния открывает **Настройки → Полное выключение монитора**. Этот режим действует на все отмеченные для гашения экраны. Некоторые модели придётся включать кнопкой.
- После подтверждения полного выключения LumaPair прекращает опрос монитора до команды пробуждения.

### Changes from the 1.2.0 test build · Изменения тестовой версии 1.2.0

- Run the MSI over 1.1.0 after quitting the tray app. The installer now needs administrator approval for a machine-wide install. Each Windows account keeps its own profile.
- Choose **Yes** for the optional Windows service. The agent at sign-in shares changes with the service as you edit your settings. **No** keeps the app in standalone mode. The portable EXE still works without installation.
- LumaPair rechecks standby after HDMI reconnects, retries missed power readings and refreshes the lid state after resume.
- Find **Anton Tsukanov (Mentagra)** and his contact details in Help and About.

- Чтобы обновить 1.1.0, выйдите из LumaPair через трей и запустите новый MSI. Для установки на весь компьютер нужно подтверждение администратора. Личные настройки сохранятся.
- При выборе **Да** устанавливается служба Windows. Приложение в трее передаёт ей изменения настроек во время работы. При выборе **Нет** правила выполняет само приложение. Отдельный EXE по-прежнему работает без установки.
- После закрытия крышки LumaPair повторно проверяет состояние HDMI-монитора, если связь на мгновение пропала. После выхода из сна программа заново получает состояние крышки.
- В «Справке» и «О программе» указаны автор **Антон Цуканов (Mentagra)** и его почта.

## 1.1.0

- Adjust brightness with the − and + buttons or choose one of four presets below the slider. Click a settings row to toggle it. The Events tab always links back to screen selection.
- LumaPair follows your Windows display language. Choose from 16 interface options in Settings. The installer has English and Russian dialogs.
- Lid control now defaults to standby on AC and battery power. New external displays are selected automatically while the lid rule is enabled. Upgrades apply this change once to previously unconfigured power controls.
- Name individual displays, restore the previous source in one click and pause for 5–120 minutes across restarts.
- Enable global shortcuts for brightness and presets. They are released while paused or locked.
- Reconnected displays use fresh readings. Standby recovery handles delayed replies and brief HDMI interruptions.

- Рядом с ползунком появились кнопки − и +, под ним — четыре быстрых режима. Настройки переключаются нажатием на название. Кнопка выбора экранов всегда доступна на вкладке «События».
- LumaPair выбирает язык Windows. В настройках доступны 16 вариантов интерфейса. Установщик поддерживает русский и английский.
- По умолчанию внешние мониторы при закрытии крышки переходят в ожидание от сети и батареи. Пока правило включено, новые мониторы добавляются автоматически. При обновлении новые значения применяются один раз, если все правила гашения были выключены и ни один монитор не был выбран.
- Задайте свои имена экранам, чтобы различать одинаковые модели. Вернитесь к прежнему источнику одной кнопкой после ручной регулировки.
- Поставьте управление на паузу на 5, 15, 30, 60 или 120 минут. Срок паузы сохраняется после перезапуска.
- Включите системные сочетания Ctrl+Alt+PgUp/PgDn и Ctrl+Alt+1–4 во вкладке «Режимы». На паузе и при блокировке они освобождаются.
- Исправлены повторное подключение и смена источника во время чтения яркости. При неоднозначном ответе на команду гашения приложение сохраняет экран в списке пробуждения.

## 1.0.2

Four editable presets are available in the app and tray. The app window supports Alt+1–4, plus/minus and scrolling over the slider. Each display can have an offset of up to 50 percentage points in either direction. Temporary and idle caps apply after the offset. About shows the author, email and version.

- Четыре настраиваемых режима доступны из окна и трея. В окне работают Alt+1–4, клавиши +/− и колесо над ползунком.
- Поправка от −50 до +50 процентных пунктов для каждого экрана. Временное ограничение по таймеру и снижение яркости при простое. После поправки действует самый низкий предел.
- Кнопка «О программе» внизу настроек показывает автора, почту и текущую версию.

## 1.0.1

Brightness readback prevents false WMI failures. Sync starts enabled for new profiles. Pausing disables the slider. In-place MSI upgrades preserve settings.

- Пустой ответ WMI больше не вызывает ложную ошибку при успешной смене яркости. Приложение проверяет результат чтением.
- Синхронизация включена в новом профиле. На паузе ползунок заблокирован. MSI умеет обновлять установленную версию с сохранением профиля.

## 1.0.0

The original MonitorOff feature mirrored laptop brightness. The standalone app added selectable sources and displays, manual control, lid, lock and idle rules, scheduled and battery limits, a tray menu and an MSI.

Изначально MonitorOff синхронизировал монитор с ноутбуком. В самостоятельной LumaPair появились выбор источника и экранов, ручной ползунок, правила крышки, блокировки и простоя, расписание, режим батареи, трей и MSI.
