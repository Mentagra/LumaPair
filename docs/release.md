## LumaPair 1.5.0 · Brightness automation

[Windows installer · 276 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair-1.5.0-x64.msi) · [Portable EXE · 398 KiB](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/SHA256SUMS.txt) · [User guide](https://github.com/Mentagra/LumaPair/blob/v1.5.0/docs/guide.en.md)

Use **Presets → Automation** to set up a desk, schedule or app profile. For example, keep the laptop as the source during the day, lower the brightness of the linked displays at a scheduled time in the evening, and give your photo editor its own level.

### Eight new controls

1. **Workspaces** recall the source and linked screens when the same set of displays reconnects. Disconnecting the setup restores your previous settings.
2. **App profiles** adjust linked displays while a chosen app is in the foreground. The app takes priority over the schedule. Moving the slider turns automatic brightness off until you resume it from the tray or Automation.
3. **Smooth transitions** spread changes over 0.5–10 seconds. Limits still take effect immediately.
4. **Weekly schedules** support multiple intervals per day, overnight periods and gradual changes between two levels.
5. **Saved groups** apply a brightness level to a named set of screens in one step.
6. **Presentation and cinema** suspends idle dimming and blanking for 15–240 minutes. Lid, lock and Windows sleep rules stay active.
7. **Brightness ranges** set a minimum and maximum for each linked screen. A stricter active limit can override the minimum.
8. **Monitor controls** on the screen map adjust contrast, volume and HDMI or DisplayPort inputs on supported displays. Switching inputs requires confirmation. You may need the monitor buttons to switch back.

### Coming from 1.2.2?

This update also adds a compact tray panel, mouse wheel controls, editable shortcuts, light and dark themes, a screen map, five-point calibration and per-screen power rules. You can follow the last screen adjusted, inspect the current brightness, run diagnostics, export or import a profile, and check for updates on demand.

A slow display now has its own timeout. Closing the lid can interrupt a pending read. Background polling slows down on battery after 30 seconds of stable operation.

**Upgrade** — Quit LumaPair from the tray, run the MSI over the existing installation and open LumaPair from Start. Your settings carry over. Keep the service selected if you use it. New schedules and app profiles start empty. Smooth transitions are off by default.

Windows 10/11 x64 with .NET Framework 4.8. The downloads are unsigned. [Verify the files](https://github.com/Mentagra/LumaPair/blob/v1.5.0/SECURITY.md#checking-downloads). Exported profiles may contain app names and schedules. Keep them private.

---

## LumaPair 1.5.0 · Автоматизация яркости

[Установщик Windows · 276 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair-1.5.0-x64.msi) · [EXE без установки · 398 КиБ](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/LumaPair.exe) · [SHA-256](https://github.com/Mentagra/LumaPair/releases/download/v1.5.0/SHA256SUMS.txt) · [Руководство](https://github.com/Mentagra/LumaPair/blob/v1.5.0/docs/guide.ru.md)

Откройте **Режимы → Автоматизация**. Например, днём можно синхронизировать экраны с ноутбуком, вечером снижать яркость по расписанию, а для работы в фоторедакторе задать отдельный уровень.

### Восемь новых возможностей

1. **Рабочие места** запоминают источник яркости и связанные экраны. При подключении того же набора мониторов LumaPair узнает рабочее место, а при отключении вернёт прежние настройки.
2. **Профили приложений** меняют яркость связанных экранов, пока активно окно выбранной программы. Профиль важнее расписания. Ручное движение ползунка отключает автояркость. Включить её снова можно из трея или в разделе «Автоматизация».
3. **Плавные переходы** меняют яркость за 0,5–10 секунд. Ограничения действуют сразу.
4. **Расписание на неделю** поддерживает несколько интервалов в день, переход через полночь и постепенное изменение яркости между двумя уровнями.
5. **Сохранённые группы** позволяют одним действием применить выбранную яркость к нескольким экранам.
6. **Презентация и кино** на 15–240 минут отключает затемнение и гашение при бездействии. Правила крышки, блокировки и сна Windows остаются в силе.
7. **Диапазон яркости** задаёт минимум и максимум для каждого связанного экрана. Более строгое ограничение может снизить яркость ниже минимума.
8. **Управление монитором** на карте экранов позволяет менять контрастность, громкость и вход HDMI или DisplayPort, если монитор поддерживает эти команды. Переключение входа нужно подтвердить. Для возврата могут понадобиться кнопки монитора.

### Обновляетесь с 1.2.2?

В эту версию также вошли мини-панель в трее, управление колесом мыши, настройка горячих клавиш, светлая и тёмная темы, карта экранов, калибровка по пяти точкам и отдельные правила гашения для каждого монитора. Можно синхронизировать яркость по последнему изменённому экрану, посмотреть причины текущего уровня, запустить диагностику, перенести профиль и проверить обновления по запросу.

У каждого монитора теперь своё время ожидания ответа. Закрытие крышки может прервать опрос. При работе от батареи через 30 секунд стабильной работы фоновые проверки идут вдвое реже.

**Как обновиться** — выйдите из LumaPair через трей, запустите MSI поверх установленной версии и откройте приложение из меню «Пуск». Настройки сохранятся. Если используете службу, оставьте её включённой в мастере. Новые расписания и профили приложений изначально пустые, плавные переходы выключены.

Для Windows 10/11 x64 с .NET Framework 4.8. У файлов нет цифровой подписи издателя. [Как проверить файлы](https://github.com/Mentagra/LumaPair/blob/v1.5.0/SECURITY.md#проверка-файлов). Экспортированный профиль может содержать названия программ и расписания. Не публикуйте его.
