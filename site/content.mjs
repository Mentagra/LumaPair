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
    ['What if the monitor wakes up with the lid closed?', 'Some monitors wake from standby while HDMI stays active. In Settings, try Fully power off monitors. This affects every selected monitor. Some models need their physical power button to wake up again.'],
    ['How do I update without losing settings?', 'Quit LumaPair from the tray, then run the new MSI over the current installation. If you use the portable version, replace the EXE in its current folder.'],
    ['Does LumaPair send any data?', 'The app works offline, has no telemetry and needs no account. Preferences stay in your Windows profile. This site remembers your language choice in your browser. Downloads and public reports are hosted by GitHub.']
  ],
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
    ['Монитор сам включается при закрытой крышке. Что делать?', 'При активном HDMI некоторые мониторы выходят из режима ожидания. В разделе «Настройки» попробуйте режим «Полное выключение монитора». Настройка действует на все выбранные мониторы. На некоторых моделях для включения придётся нажать кнопку питания.'],
    ['Как обновиться и сохранить настройки?', 'Выйдите из LumaPair через меню значка в трее и запустите новый MSI поверх установленной версии. Если пользуетесь EXE, замените его в той же папке.'],
    ['Какие данные отправляет LumaPair?', 'Приложение работает без интернета, телеметрии и регистрации. Настройки остаются в профиле Windows. Сайт запоминает выбор языка в браузере. Файлы и публичные отчёты размещены на GitHub.']
  ],
  verify: 'Как проверить скачанные файлы?', verifyText: 'У файлов пока нет цифровой подписи. Перед запуском сравните контрольную сумму SHA-256 скачанного файла со значением для этой версии.',
  hashes: 'Скачать список SHA-256', instructions: 'Инструкция по проверке', issue: 'Сообщить о проблеме', terms: 'Условия использования', top: 'Наверх'
}
