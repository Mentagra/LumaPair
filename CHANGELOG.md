# LumaPair changelog · История версий

[English](README.md) · [Русский](README.ru.md) · [Releases](https://github.com/Mentagra/LumaPair/releases)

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
