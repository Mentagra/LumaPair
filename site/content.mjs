export const en = {
  title: 'LumaPair — Sync monitor brightness on Windows',
  description: 'Control external monitor brightness with your laptop keys. Sync displays, set offsets and turn off selected monitors when you close the lid. Free for Windows 10 and 11.',
  features: 'How it works', compatibility: 'Compatibility', faq: 'FAQ', skip: 'Skip to content',
  language: 'Переключить на русский', download: 'Download MSI', standalone: 'Portable EXE', platform: 'For Windows 10 & 11',
  headline: 'One keyboard.', accent: 'All your screens.',
  sub: 'Use your laptop’s brightness keys to adjust your external monitors. Close the lid to turn them off.',
  free: 'Free', release: 'Release notes', check: 'Verify files',
  demo: 'Interactive demo', demoHelp: 'Only the illustration changes.',
  light: 'Brightness', close: 'Close lid', open: 'Open lid', dark: 'Displays off', compact: ['Screens','Events','Presets','Settings'],
  benefits: ['Works offline', 'No telemetry', '16 languages', 'Optional Windows service'],
  automation: {
    kicker: 'New in LumaPair 1.5.0', title: 'Brighter mornings, softer evenings.',
    alt: 'Presets → Automation with workspaces, saved groups, a weekly schedule and app profiles',
    examples: [
      ['Set a weekly schedule', 'Open Presets → Automation to dim your screens gradually each evening. Give your editor its own brightness while it’s in focus and use smooth transitions when switching apps.'],
      ['Remember each desk', 'A workspace restores your sync settings when the same displays reconnect. Save your two side monitors as a group to adjust them together.'],
      ['Watch a film or give a talk', 'Presentation and cinema pauses idle dimming and blanking for up to four hours. Lid and lock rules still apply.'],
      ['Fine-tune a monitor', 'Open the screen map to set a brightness range for each display. On supported monitors, adjust contrast and volume or switch between HDMI and DisplayPort inputs.']
    ],
    notes: 'Read the release notes',
    questions: [
      ['Why did my schedule stop working?', 'Moving a slider, applying a preset or group, or changing the brightness source pauses app profiles and the weekly schedule. Right-click the tray icon and select Resume automatic brightness. A profile for the active app takes priority over the schedule.'],
      ['What if a monitor wakes up with the lid closed?', 'Some monitors wake from standby while HDMI is active. On Screens, click the gear beside Off for that monitor, choose Full power-off and save. Some models need their physical power button to wake up again.'],
      ['Can I switch inputs from LumaPair?', 'Open Screens → Screen map, select an external display and choose Monitor controls. Available controls depend on the monitor. Switching inputs can interrupt the picture and the connection to LumaPair. Keep the monitor’s buttons within reach to switch back.']
    ],
    privacy: 'Display control works offline without telemetry or an account. Check for updates contacts GitHub only when you select it. It sends no profile or display data. Exported profiles may contain app names and schedules. Keep them private. This site remembers your language choice in your browser.'
  },
  kicker: 'Inside LumaPair', intro: 'Make each screen feel right.',
  panels: [
    ['screens','Sync your screens','Pick the built-in display as your source. If one monitor looks dimmer, give it a +5 offset. At 40% on the laptop, it will get 45%.','Screens tab with the laptop as the source and an external monitor in sync'],
    ['events','Choose when to go dark','Turn off selected monitors when you close the lid, lock Windows or step away. Leave any screen you still need on.','Events tab with power rules for external displays'],
    ['modes','Switch with a shortcut','Save four brightness presets. Enable global shortcuts to switch with Ctrl + Alt + 1–4 or adjust brightness with Ctrl + Alt + Page Up or Page Down.','Preset levels and optional keyboard shortcuts'],
    ['settings','Keep it in the tray','Set LumaPair to start with Windows. If you installed the optional service, the tray app sends it your settings as you change them.','Settings for startup, interface language and Windows service']
  ],
  guide: 'Read the user guide', compatHeading: 'Will my monitor work?',
  requirements: 'You need Windows 10 or 11 (x64), .NET Framework 4.8 and an external monitor that supports DDC/CI.',
  steps: ['Enable DDC/CI in the monitor’s own menu.','Start with a direct HDMI or DisplayPort cable. Some adapters and docks block commands.','Choose Extend in Windows. Open LumaPair, select a brightness source and turn on Sync for your monitor.'],
  tested: 'Tested hardware', panel: 'Laptop panel', testPanel: 'Brightness read, write and sync source via Windows WMI.',
  testDisplay: 'Brightness sync and offsets over HDMI. With full power-off enabled, the screen stayed dark until the lid opened.',
  feedback: 'Share your monitor results', privacy: 'Reports are public on GitHub. Leave out serial numbers and other personal details.',
  questions: [
    ['Should I choose the installer or the portable version?', 'Choose MSI for a Start menu entry and the option to install a Windows service. It requires administrator approval. To try LumaPair without installing it, run the EXE. Both versions save preferences in your Windows profile. Run one at a time.'],
    ['Why does the screen turn off when I close the lid?', 'New profiles have sync and lid control on by default. Clear Off for any monitor you want to keep on, or disable the lid rule in Events. Windows sleep settings take priority.'],
    ['How do I update without losing settings?', 'Quit LumaPair from the tray, then run the new MSI over the current installation. Choose Yes to keep the Windows service. Open LumaPair from Start after setup. If you use the portable version, replace the EXE in its current folder.']
  ],
  standby: ['What if the monitor wakes up with the lid closed?', 'Some monitors wake from standby while HDMI stays active. In Settings, try Fully power off monitors. Some models need their physical power button to wake up again.'],
  privacyQuestion: 'Does LumaPair send any data?',
  privacyAnswer: 'The app works offline, has no telemetry and needs no account. Preferences stay in your Windows profile. This site remembers your language choice in your browser. Downloads and public reports are hosted by GitHub.',
  verify: 'How can I check the files?', verifyText: 'These builds are unsigned. Before running a download, compare its SHA-256 hash with the value for this release.',
  hashes: 'Download SHA-256 list', instructions: 'Verification instructions', issue: 'Report a problem', terms: 'Terms of use', top: 'Back to top'
}
export const ru = {
  title: 'LumaPair — синхронизация яркости мониторов в Windows',
  description: 'Управляйте яркостью внешних мониторов клавишами ноутбука. Настройте поправки и гасите экраны при закрытии крышки. Бесплатно для Windows 10 и 11.',
  features: 'Как работает', compatibility: 'Совместимость', faq: 'Вопросы', skip: 'К содержанию',
  language: 'Switch to English', download: 'Скачать MSI', standalone: 'EXE без установки', platform: 'Для Windows 10 и 11',
  headline: 'Одна клавиатура.', accent: 'Все экраны.',
  sub: 'Меняйте яркость внешних мониторов клавишами ноутбука. Закройте крышку, чтобы погасить экраны.',
  free: 'Бесплатно', release: 'Что нового', check: 'Проверить файлы',
  demo: 'Интерактивное демо', demoHelp: 'Ползунок меняет яркость только на иллюстрации.',
  light: 'Яркость', close: 'Закрыть крышку', open: 'Открыть крышку', dark: 'Экраны погасли', compact: ['Экраны','События','Режимы','Настройки'],
  benefits: ['Без интернета', 'Без телеметрии', '16 языков', 'Служба Windows по желанию'],
  automation: {
    kicker: 'Новое в LumaPair 1.5.0', title: 'Ярче утром, мягче вечером.',
    alt: 'Режимы → Автоматизация с рабочими местами, группами экранов, расписанием и профилями приложений',
    examples: [
      ['Составьте расписание на неделю', 'В разделе «Режимы → Автоматизация» настройте постепенное снижение яркости по вечерам. Задайте отдельную яркость для окна редактора и включите плавные переходы между приложениями.'],
      ['Сохраните рабочее место', 'При подключении того же набора экранов LumaPair вернёт настройки синхронизации. Объедините два боковых монитора в группу и меняйте их яркость вместе.'],
      ['Смотрите кино или проводите презентацию', 'Режим «Презентация и кино» на срок до четырёх часов отменяет затемнение и гашение при бездействии. Правила крышки и блокировки продолжают действовать.'],
      ['Настройте каждый монитор', 'На карте экранов задайте диапазон яркости для каждого монитора. На совместимых моделях можно менять контрастность, громкость и выбирать вход HDMI или DisplayPort.']
    ],
    notes: 'Все изменения в выпуске',
    questions: [
      ['Почему перестало работать расписание?', 'Если сдвинуть ползунок, выбрать быстрый режим, группу или другой источник яркости, профили приложений и расписание приостановятся. Нажмите правой кнопкой значок в трее и выберите «Вернуть автояркость». Профиль активного приложения имеет приоритет над расписанием.'],
      ['Монитор сам включается при закрытой крышке. Что делать?', 'При активном HDMI некоторые мониторы выходят из режима ожидания. На вкладке «Экраны» нажмите шестерёнку рядом с «Гасить» у нужного монитора, выберите «Полное выключение» и сохраните. Некоторым моделям для включения потребуется кнопка питания.'],
      ['Как переключить видеовход?', 'Откройте «Экраны → Карта экранов», выберите внешний дисплей и нажмите «Управление монитором». Доступные настройки зависят от модели. После смены входа изображение и связь с монитором могут пропасть. Убедитесь, что сможете вернуть прежний вход кнопками монитора.']
    ],
    privacy: 'Управление экранами работает без интернета, телеметрии и регистрации. Только по команде «Проверить обновления» приложение обращается к GitHub. Профиль и данные экранов не передаются. Экспортированный профиль может содержать имена приложений и расписание. Храните его в закрытом месте. Сайт запоминает выбор языка в браузере.'
  },
  kicker: 'Возможности LumaPair', intro: 'Настройте каждый экран.',
  panels: [
    ['screens','Синхронизируйте яркость','Выберите встроенный экран источником. Если монитор кажется тусклее, задайте ему поправку +5. При яркости ноутбука 40% монитор получит 45%.','Вкладка «Экраны» с ноутбуком в роли источника яркости и подключённым монитором'],
    ['events','Выберите, когда гасить мониторы','При закрытии крышки, блокировке Windows или после простоя. Можно оставить включённым любой из экранов.','Вкладка «События» с условиями выключения мониторов'],
    ['modes','Переключайте режимы с клавиатуры','Сохраните четыре уровня яркости. Включите сочетания клавиш и выбирайте режимы через Ctrl + Alt + 1–4. Меняйте яркость через Ctrl + Alt + Page Up или Page Down.','Режимы яркости и сочетания клавиш'],
    ['settings','Оставьте приложение в трее','Включите запуск вместе с Windows. Если вы установили службу, приложение в трее будет передавать ей настройки при каждом изменении.','Настройки запуска, языка и службы Windows']
  ],
  guide: 'Открыть руководство', compatHeading: 'Подойдёт ли мой монитор?',
  requirements: 'Нужны Windows 10 или 11 (x64), .NET Framework 4.8 и внешний монитор с поддержкой DDC/CI.',
  steps: ['Включите DDC/CI в меню самого монитора.','Для первой проверки подключите его напрямую по HDMI или DisplayPort. Некоторые переходники и док-станции блокируют команды.','В Windows выберите «Расширить». В LumaPair укажите источник яркости и включите синхронизацию для монитора.'],
  tested: 'На чём проверили', panel: 'Экран ноутбука', testPanel: 'Чтение и изменение яркости через Windows WMI. Работает как источник.',
  testDisplay: 'Синхронизация и поправки по HDMI. В режиме полного выключения монитор гас при закрытии крышки и сам включался при открытии.',
  feedback: 'Рассказать о своём мониторе', privacy: 'Отчёт будет виден всем на GitHub. Не указывайте серийные номера и личные данные.',
  questions: [
    ['Что выбрать, MSI или EXE?', 'MSI добавляет приложение в меню «Пуск» и позволяет установить службу Windows. Понадобятся права администратора. Чтобы попробовать без установки, запустите EXE. Оба варианта сохраняют настройки в профиле Windows. Запускайте только одну копию.'],
    ['Почему экран гаснет при закрытии крышки?', 'В новом профиле синхронизация и управление по крышке включены. Снимите отметку «Гасить» у нужного экрана или отключите это правило в разделе «События». Параметры сна Windows имеют приоритет.'],
    ['Как обновиться и сохранить настройки?', 'Выйдите из LumaPair через меню значка в трее и запустите новый MSI поверх установленной версии. Чтобы сохранить службу, выберите «Да». После установки откройте приложение из меню «Пуск». Если пользуетесь EXE, замените его в той же папке.']
  ],
  standby: ['Монитор сам включается при закрытой крышке. Что делать?', 'При активном HDMI некоторые мониторы выходят из режима ожидания. В разделе «Настройки» попробуйте режим «Полное выключение монитора». На некоторых моделях для включения придётся нажать кнопку питания.'],
  privacyQuestion: 'Какие данные отправляет LumaPair?',
  privacyAnswer: 'Приложение работает без интернета, телеметрии и регистрации. Настройки остаются в профиле Windows. Сайт запоминает выбор языка в браузере. Файлы и публичные отчёты размещены на GitHub.',
  verify: 'Как проверить скачанные файлы?', verifyText: 'У файлов пока нет цифровой подписи. Перед запуском сравните контрольную сумму SHA-256 скачанного файла со значением для этой версии.',
  hashes: 'Скачать список SHA-256', instructions: 'Инструкция по проверке', issue: 'Сообщить о проблеме', terms: 'Условия использования', top: 'Наверх'
}
