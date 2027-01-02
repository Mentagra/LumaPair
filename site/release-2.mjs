import {en,ru} from './content.mjs'
import {colors} from './color-match.mjs'

// Only the stable-release builder selects these strings. Keep the 1.x copy
// intact when a Pages deployment precedes the Windows release.
export const release2 = {
  en: {
    ...en,
    title:'LumaPair — Match monitor brightness and RGB in Windows',
    description:'Use laptop keys to sync monitor brightness. Match light gray bars at different levels and compare RGB with separate phone photos. Free for Windows 10 and 11.',
    sub:'Use your laptop keys to adjust every monitor. Match brightness at different levels and compare colors with one photo per screen.',
    unsigned:'The EXE and MSI are unsigned.',check:'Check SHA-256',
    demo:'Example curve',demoHelp:'This slider moves the illustration only. Different panels can need different percentages.',
    source:'Laptop',receiver:'Monitor',match:'Match brightness',
    panels:[
      ['screens','Match brightness','Choose the source display, turn on Sync and select Match brightness. Save points at low, medium and high brightness. LumaPair calculates the levels in between. The example image shows an earlier layout.',en.panels[0][3]],
      ...en.panels.slice(1)
    ],
    tested:'Connection examples',
    testPanel:'Windows must report changes to the built-in panel through WMI. Verify the Level reading after a key press.',
    testDisplay:'Check DDC/CI with a direct cable. Support for brightness, power and RGB commands can differ even on the same display.',
    verifyText:'The EXE and MSI are unsigned. Windows may show “Unknown publisher”. Before opening a file, compare its SHA-256 hash with the value below. If the values differ, do not run it. A match checks the file against the release but cannot verify the publisher.',
    automation:{...en.automation,privacy:'Screen control works offline without an account or telemetry. Check for updates contacts GitHub. An exported profile can contain app names and schedules. Keep it private. This website stores your language choice in the browser.'},
    questions:[...en.questions.slice(0,2),
      ['How do I keep my profile when updating?', 'Finish any trials. If you export a profile, record RGB values separately. The JSON file omits them. Quit LumaPair from the tray in each Windows session. Run the new MSI over the old version. Choose Yes to keep an existing service. For a portable copy, replace the EXE in the same folder. Reopen LumaPair and check your profile.'],
      ['Why are synced percentages different?', 'Level shows what each screen reports. Set to shows the target after calibration, adjustments and limits. A laptop at 50% might look as bright as a monitor at 60%. Use Match brightness to record that pair.']
    ],
    color:{
      ...colors.en,
      jump:'Try Color Match',kicker:'Color Match · Phone camera',heading:'One photo per screen',
      intro:'Choose Extend in Windows and connect the phone and PC to the same trusted network. Use the laptop or another display as your reference. Photos stay on your phone.',
      steps:[
        'Select <strong>Screens → RGB</strong>. When the screens are ready, scan the QR code. Photograph the pink frame first, then each turquoise frame separately.',
        'Tap <strong>Compare on PC</strong>. Review the suggestion on your computer. Choose <strong>Try for 90 seconds</strong> to change one display temporarily.',
        'Take two new photos, first the reference and then the screen shown. Tap <strong>Check the new colors</strong>. If the match improves, decide on the PC before time runs out.'
      ],
      demo:'RGB demo',manual:'Try sliders',camera:'Photo steps',revert:'Revert',
      help:'Illustration only. The demo has no timer and cannot access your camera or displays.',
      walk:[
        ['1 / 4 · Phone','Start with the pink reference. Include all four edges and the gray center.','Photograph screen №1',1],
        ['1 / 4 · Phone','Now frame the turquoise monitor on its own. Leave the lighting unchanged.','Photograph screen №2',2],
        ['1 / 4 · Phone','Both readings are ready. The real app sends RGB readings to the PC.','Compare on PC',0],
        ['2 / 4 · PC','Screen №2 looks warmer. In the app, the trial covers both new photos and your decision.','Try for 90 seconds',2],
        ['3 / 4 · Phone','The trial is running. Take a fresh photo of the reference.','Photograph screen №1',1],
        ['3 / 4 · Phone','Take another close-up of the adjusted monitor.','Photograph screen №2',2],
        ['3 / 4 · Phone','Compare this new pair with the original readings.','Check the new colors',0],
        ['4 / 4 · PC','The sample colors are closer. Compare them by eye before deciding.','Keep changes',0],
        ['Result · Kept','The example keeps the new tint. Check brightness again after adjusting RGB.','Start again',0],
        ['Result · Reverted','The original tint is back. Try another comparison or use the sliders.','Start again',0]
      ],
      requirements:'RGB control depends on the monitor’s color mode. The PC uses unencrypted local HTTP for the optional phone session.',
      questions:[...colors.en.questions,
        ['How many photos do I need?', 'Start with one per numbered screen. With three displays, photograph 1, 2 and 3. To verify a trial on screen 3, photograph only 1 and 3 again.']
      ],
      privacy:'Opening RGB can start a local HTTP session for up to ten minutes. Use a trusted network, keep the QR code private and end the session when done. HTTP is unencrypted. Photos stay on the phone. The browser uses a session key to check progress. On confirmation it sends three RGB values per screen and a measurement number. A preview check can include a temporary attempt ID.'
    }
  },
  ru: {
    ...ru,
    title:'LumaPair — синхронизация яркости и подбор RGB в Windows',
    description:'Меняйте яркость мониторов клавишами ноутбука. Подберите яркость по серым полосам, а баланс RGB — по отдельным снимкам экранов. Для Windows 10 и 11.',
    sub:'Меняйте яркость мониторов клавишами ноутбука. Подберите уровни для дня и вечера и сравните оттенки по отдельным снимкам экранов.',
    unsigned:'EXE и MSI без цифровой подписи.',check:'Сверить SHA-256',
    demo:'Пример калибровки',demoHelp:'Ползунок меняет только иллюстрацию. Для одинаковой яркости экранам могут понадобиться разные проценты.',
    source:'Ноутбук',receiver:'Монитор',match:'Подобрать яркость',
    panels:[
      ['screens','Выровняйте яркость','Выберите источник, включите синхронизацию и нажмите «Подобрать яркость». Сохраните точки для низкой, средней и высокой яркости. Промежуточные значения LumaPair рассчитает сама. На снимке показан прежний интерфейс.',ru.panels[0][3]],
      ...ru.panels.slice(1)
    ],
    tested:'Примеры подключения',
    testPanel:'Windows должна сообщать об изменениях яркости через WMI. После нажатия клавиши проверьте показание в столбце «Уровень».',
    testDisplay:'Проверьте DDC/CI при прямом подключении. Один и тот же монитор может принимать команды яркости и блокировать управление питанием или RGB.',
    verifyText:'EXE и MSI без цифровой подписи. Windows может показать «Неизвестный издатель». Перед запуском сравните SHA-256 файла со значением ниже. При расхождении не запускайте файл. Совпадение подтверждает целостность файла относительно этого выпуска. Личность издателя так проверить нельзя.',
    automation:{...ru.automation,privacy:'Управление экранами работает без интернета, телеметрии и регистрации. При проверке обновлений LumaPair обращается к GitHub. Экспортированный профиль может содержать имена приложений и расписание. Храните его в закрытом месте. Сайт запоминает выбор языка в браузере.'},
    questions:[...ru.questions.slice(0,2),
      ['Как сохранить профиль при обновлении?', 'Завершите пробы. Если экспортируете профиль, запишите значения RGB отдельно. В файле JSON их нет. Выйдите из LumaPair через трей во всех сеансах Windows. Запустите новый MSI поверх установленной версии. Чтобы сохранить службу, выберите «Да». Если пользуетесь EXE, замените его в той же папке. После запуска проверьте профиль.'],
      ['Почему при синхронизации разные проценты?', 'В столбце «Уровень» видно показание экрана, а в столбце «Вручную» — цель с учётом калибровки, поправки и ограничений. Например, ноутбук на 50 % может выглядеть таким же ярким, как монитор на 60 %. Нажмите «Подобрать яркость», чтобы сохранить эту пару.']
    ],
    color:{
      ...colors.ru,
      jump:'Демо Color Match',kicker:'Color Match · Камера телефона',heading:'Каждый экран отдельно',
      intro:'В Windows выберите «Расширить». Подключите телефон и ПК к одной доверенной сети. Возьмите за эталон ноутбук или другой экран. Фото остаются на телефоне.',
      steps:[
        'Откройте <strong>Экраны → RGB</strong>. Когда экраны будут готовы, отсканируйте QR-код. Снимите малиновую рамку, затем отдельно каждую бирюзовую.',
        'Нажмите <strong>Сравнить на компьютере</strong>. Проверьте предложение на ПК. Кнопка <strong>Попробовать на 90 секунд</strong> временно изменит цвет одного монитора.',
        'Снова снимите эталон, затем нужный монитор. Нажмите <strong>Проверить новые цвета</strong>. Если оттенки стали ближе, примите решение на ПК до конца отсчёта.'
      ],
      demo:'Демо RGB',manual:'Ползунки',camera:'Съёмка',revert:'Вернуть',
      help:'Это иллюстрация без таймера. Демо не обращается к камере и не меняет настройки экранов.',
      walk:[
        ['1 / 4 · Телефон','Начните с малинового эталона. В кадре должны быть все четыре стороны рамки и серый центр.','Снять экран №1',1],
        ['1 / 4 · Телефон','Снимите только бирюзовую рамку монитора. Оставьте прежнее освещение.','Снять экран №2',2],
        ['1 / 4 · Телефон','Оба замера готовы. В приложении эта кнопка отправит значения RGB на компьютер.','Сравнить на компьютере',0],
        ['2 / 4 · Компьютер','Экран №2 теплее. В приложении за время пробы нужно успеть сделать ещё два снимка и принять решение.','Попробовать на 90 секунд',2],
        ['3 / 4 · Телефон','Проба началась. Сделайте новый снимок эталона.','Снять экран №1',1],
        ['3 / 4 · Телефон','Снова снимите настраиваемый монитор крупным планом.','Снять экран №2',2],
        ['3 / 4 · Телефон','Сравните новую пару с исходными замерами.','Проверить новые цвета',0],
        ['4 / 4 · Компьютер','На иллюстрации оттенки стали ближе. Перед сохранением сравните их на глаз.','Сохранить изменения',0],
        ['Результат · Сохранено','В демо остался новый оттенок. После изменения RGB снова проверьте яркость.','Начать заново',0],
        ['Результат · Возвращено','Вернулся прежний оттенок. Можно повторить сравнение или попробовать ползунки.','Начать заново',0]
      ],
      requirements:'Возможность менять RGB зависит от режима монитора. Для сеанса с телефоном нужен локальный HTTP без шифрования.',
      questions:[...colors.ru.questions,
        ['Сколько нужно снимков?', 'Сначала по одному на каждый пронумерованный экран. Если их три, снимите №1, №2 и №3. Чтобы проверить пробу на №3, повторно снимите только №1 и №3.']
      ],
      privacy:'При открытии RGB может начаться сеанс по локальному HTTP на срок до десяти минут. HTTP не зашифрован. Используйте доверенную сеть, не пересылайте QR-код и завершите сеанс после настройки. Фото остаются на телефоне. Браузер сверяет этап по ключу сеанса. После подтверждения он отправляет три значения RGB для каждого экрана и номер замера. При проверке пробы может передаваться временный идентификатор попытки.'
    }
  }
}
