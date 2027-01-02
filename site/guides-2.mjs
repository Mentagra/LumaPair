// Preserve the old routes and the 1.x instructions. One object per guide
// also keeps related-article links from pointing back to the current page.
export function guidesFor2(core) {
  return [phone, ...core.map(guide=>{
    if (guide.slug==='laptop-brightness-keys') return laptopKeys(guide)
    if (guide.slug==='laptop-lid') return {
      ...guide,
      en:{...guide.en,tips:[
        [guide.en.tips[0][0], 'Open the lid and try <strong>Full power-off</strong> on this monitor alone. Check whether it stays off and wakes when you reopen the lid. Keep its power button within reach.'],
        ...guide.en.tips.slice(1)
      ]},
      ru:{...guide.ru,tips:[
        [guide.ru.tips[0][0], 'Откройте крышку и выберите <strong>Полное выключение</strong> только для этого монитора. Проверьте, остаётся ли он выключенным и возвращается ли изображение при открытии крышки. Держите кнопку питания под рукой.'],
        ...guide.ru.tips.slice(1)
      ]}
    }
    if (guide.slug==='sync-two-monitors') return {
      ...guide,en:{...guide.en,...brightness.en},ru:{...guide.ru,...brightness.ru}
    }
    return guide
  })]
}

function laptopKeys(guide) {
  const {en,ru} = guide
  return {...guide,
    en:{...en,
      steps:[...en.steps.slice(0,2),
        'Open <strong>Screens → Brightness source</strong>. Select <strong>Built-in laptop display</strong> and check <strong>Sync</strong> on the receiving monitor. Leave sync enabled on the laptop too when using the shared slider.',
        'Press a laptop brightness key. Wait a few seconds and check <strong>Level</strong> for both displays. Compare their readings with the calculated targets. Each screen keeps its own curve, adjustment and limits.'
      ],
      caption:'The example shows the earlier layout. The Source badge identifies the screen that sets the level. In version 2, Set to shows the target percentage on a synced display.',
      tips:[
        ['I moved the shared slider', 'When the laptop was the previous source and both screens are linked, a real change to laptop brightness can put it back in control. Individual levels, active app or schedule rules and workspaces can block the switch. Check the source or choose <strong>Restore source</strong>.'],
        en.tips[1],
        ['I reconnected my monitor', 'With the laptop as the source, new compatible monitors can join sync automatically. A returning monitor keeps its own calibration and any explicit opt-out. Reconnection does not override a pause or a workspace. Press <strong>F5</strong> to refresh.'],
        ['The numbers differ', 'Click the percentage to see how the target is calculated. To clear a saved adjustment, choose <strong>Use calibrated brightness</strong> under <strong>Set to</strong>. You can also <a href="../sync-two-monitors/">match actual brightness by eye</a>.']
      ]
    },
    ru:{...ru,
      steps:[...ru.steps.slice(0,2),
        'Откройте <strong>Экраны → Источник яркости</strong>. Выберите <strong>Встроенный экран ноутбука</strong> и включите <strong>Синхронизацию</strong> у монитора. При управлении общим ползунком оставьте синхронизацию включённой и у ноутбука.',
        'Нажмите клавишу яркости ноутбука. Подождите несколько секунд и сравните показания в столбце <strong>Уровень</strong> с расчётом. На каждом экране действуют свои кривая, поправка и ограничения.'
      ],
      caption:'На снимке показан прежний интерфейс. Метка «Источник» указывает, какой экран задаёт яркость. В версии 2 целевой процент синхронизируемого монитора виден в столбце «Вручную».',
      tips:[
        ['Я сдвинул общий ползунок', 'Если до этого источником был ноутбук и синхронизация включена у обоих экранов, изменение яркости ноутбука клавишами может вернуть ему управление. Этому мешают отдельный уровень, активное правило программы, расписание или рабочее место. Проверьте источник или нажмите <strong>Вернуть источник</strong>.'],
        ru.tips[1],
        ['Я подключил монитор повторно', 'Когда источником служит ноутбук, новый совместимый монитор может подключиться к синхронизации автоматически. При повторном подключении сохраняются калибровка и ваш выбор, в том числе отключённая синхронизация. Пауза и рабочее место сохраняются. Для обновления нажмите <strong>F5</strong>.'],
        ['Проценты не совпадают', 'Нажмите на процент, чтобы увидеть расчёт. Для сброса ручной поправки выберите <strong>По калибровке</strong> в столбце <strong>Вручную</strong>. При необходимости <a href="../sync-two-monitors/">подберите одинаковую яркость на глаз</a>.']
      ]
    }
  }
}

const brightness = {
  en:{
    description:'A brightness percentage is a control setting. Two screens at 50% can emit different amounts of light. Match them by eye at the levels you actually use.',
    heading:'Save a curve for your pair of screens',
    steps:[
      'Finish adjusting RGB first. Extend the desktop, choose a display under <strong>Screens → Brightness source</strong> and turn on <strong>Sync</strong> for the other monitor.',
      'Set a comfortable brightness on the source. Below the other monitor’s name, click <strong>Match brightness</strong>. Check the two display names. An estimate is a starting point. LumaPair does not measure nits.',
      'Choose <strong>Test for 90 seconds</strong>. Keep the source unchanged. Move the receiver slider until the centers of the light gray bars look equally bright from your usual seat. When the monitor confirms its level, click <strong>Save this point</strong> before the trial ends.',
      'Change brightness on the source and repeat at low, medium and high levels. Check <strong>Confirmed levels</strong>. The app interpolates between the pairs. A higher source level needs an equal or higher monitor level.'
    ],
    caption:'The separate five-point editor sets values at 0, 25, 50, 75 and 100%. Saving edits here replaces points saved in Match brightness.',
    tips:[
      ['What does Set to do?', 'Choose an actual target under <strong>Set to</strong>. If calibration gives 19% and you choose 23%, the app remembers a four-point adjustment. When the curve gives 25%, the new target is 29% unless limited. Choose <strong>Use calibrated brightness</strong> to clear it. A temporary individual level changes only for the current session.'],
      ['Will I lose my existing points?', 'Saving a point clears the manual adjustment. Saving at the same source level replaces that point. Selecting <strong>Start over</strong> or changing the reference starts a fresh curve on save. Canceling a trial leaves the previous curve in place.'],
      ['I cannot save a point', 'Check the source, connection and active limits. Keep both screens awake. After a disconnect, reconnect the original pair and wait for recovery before trying again.'],
      ['I changed RGB', 'Color correction can change how bright white looks. Close the RGB editor, then compare the bars again. <a href="../color-match/">Color Match</a> and brightness curves are saved separately.']
    ]
  },
  ru:{
    description:'Процент яркости показывает положение регулятора. При 50 % на обоих экранах один может казаться светлее. Сравните их на привычных уровнях яркости и сохраните подходящие пары.',
    heading:'Сохраните кривую для двух экранов',
    steps:[
      'Сначала закончите настройку RGB. В Windows выберите «Расширить». В разделе <strong>Экраны → Источник яркости</strong> укажите экран, по которому будете сравнивать. Включите <strong>Синхронизацию</strong> у второго монитора.',
      'Выберите удобную яркость источника. Под названием второго монитора нажмите <strong>Подобрать яркость</strong>. Проверьте названия экранов. Начальная оценка помогает выбрать уровень. LumaPair не измеряет яркость в нитах.',
      'Нажмите <strong>Проба на 90 секунд</strong>. Не меняйте яркость источника. С обычного места сравните центры светло-серых полос и выровняйте их яркость ползунком монитора. Дождитесь подтверждения уровня и до конца отсчёта нажмите <strong>Сохранить точку</strong>.',
      'Измените яркость источника. Повторите подбор на низком, среднем и высоком уровнях. Проверьте список сохранённых точек. Промежуточные значения программа рассчитает сама. С ростом яркости источника уровень монитора должен расти или оставаться прежним.'
    ],
    caption:'В отдельном редакторе можно задать значения для 0, 25, 50, 75 и 100 %. Сохранение изменений в этом окне заменит точки, полученные через «Подобрать яркость».',
    tips:[
      ['Что показывает столбец «Вручную»?', 'Выберите целевой процент. Если калибровка дала 19 %, а вы выбрали 23 %, программа запомнит разницу в четыре пункта. При расчётных 25 % целью станет 29 %, если нет ограничений. Для сброса выберите <strong>По калибровке</strong>. Если действует временный отдельный уровень, изменится только он до конца сеанса.'],
      ['Что будет с прежней калибровкой?', 'Сохранение точки сбрасывает ручную поправку. Повторный подбор на той же яркости источника заменяет эту точку. После выбора <strong>Начать заново</strong> или смены эталона сохранение начнёт новую кривую. При отмене пробы останется прежняя.'],
      ['Не удаётся сохранить точку', 'Проверьте источник, подключение и активные ограничения. Оба экрана должны оставаться включёнными. Если связь пропала, подключите исходную пару и дождитесь восстановления перед новой пробой.'],
      ['После RGB изменилась яркость', 'Цветовая коррекция может сделать белый темнее. Закройте окно RGB и сравните полосы ещё раз. Настройки <a href="../color-match/">Color Match</a> и кривые яркости сохраняются отдельно.']
    ]
  }
}

const phone = {
  slug:'color-match', illustration:'media/color-steps.svg',
  en:{
    title:'Match screen colors with separate phone photos',
    short:'Match colors one screen at a time',
    description:'Choose a reference and compare each monitor to it. Your phone estimates the tint from gray patches. For precise color work, use a colorimeter.',
    heading:'Take one photo per numbered frame',
    steps:[
      'Extend your desktop in Windows. Use SDR and turn off Night light. Start at similar brightness. Note your monitor’s color mode and RGB settings. Use a trusted local network for both devices.',
      'Click <strong>Screens → RGB</strong> beside the external monitor. When both screens are ready, scan the QR code. To change the reference, use <strong>Fine tune RGB</strong>, check <strong>Compare colors</strong> and <strong>Reference screen</strong>, then select <strong>Phone camera · QR</strong>.',
      'On your phone, photograph the pink reference №1. Then take each turquoise frame separately in order. Include all four edges and the gray center. Keep lighting steady, disable flash and lock exposure and white balance if possible. Tap <strong>Compare on PC</strong>.',
      'On the PC, check the screen number and <strong>Color difference · RGB</strong>. If a new QR code is requested, scan it to keep your readings. When an adjustment is available, choose <strong>Try for 90 seconds</strong>.',
      'Wait for the countdown. Take two fresh photos from the original positions, first №1, then the monitor shown on the phone. Tap <strong>Check the new colors</strong>. The timer includes both these photos and your decision.',
      'If the score improves, check the match by eye. Click <strong>Keep changes</strong> or <strong>Revert</strong> on the PC before time runs out. Wait for the result. Choose <strong>Next screen</strong> to continue or <strong>End session</strong> to close the phone page on the PC.'
    ],
    alt:'Two separate close-ups with the pink reference in photo 1 and the turquoise monitor in photo 2.',
    caption:'For three screens take 1, 2 and 3 individually. To check a change on screen 3, take just 1 and 3 again.',
    help:'Troubleshooting and privacy',
    tips:[
      ['What leaves my phone?', 'The browser uses a session key to check progress. After confirmation it sends three RGB values per screen and a measurement number. A check can also include a temporary attempt ID. Photos stay on the phone and may remain in the gallery. Local HTTP is unencrypted. Keep the QR code private, avoid public Wi-Fi and end the session when done. It lasts up to ten minutes.'],
      ['One photo failed or Wi-Fi changed', 'Retake the requested frame only. If the PC cannot confirm delivery, follow the prompt to retake both photos. Use <strong>Session options</strong> to choose the PC address on your phone’s network, then <strong>New QR code</strong>.'],
      ['Colors reverted or the cable came loose', 'Without a confirmed improvement and your approval, LumaPair tries to restore the previous values. Reconnect the monitor, restore its original color mode and click <strong>Refresh</strong>. Check <strong>Previous RGB</strong> if available. Verify the values before another trial. Use <strong>New comparison</strong> to start over.'],
      ['The monitor ignores RGB', 'Brightness support does not guarantee RGB control. Check <a href="../ddc-ci/">DDC/CI</a> and the color mode. On MS27GQ2K-i1 over HDMI in modes 05 and 0B, LumaPair uses a compatible Windows gamma table instead. The monitor menu values stay unchanged.'],
      ['Can I skip the phone?', 'Choose <strong>Fine tune RGB</strong>. Manual changes and compatible ICC estimates offer a 20-second preview. The eyedropper compares digital RGB and HEX values. It cannot measure emitted light. <a href="../../#color-match">Try the demo</a> or <a href="../sync-two-monitors/">match brightness</a> after adjusting color.']
    ]
  },
  ru:{
    title:'Как подобрать оттенок экранов по отдельным снимкам',
    short:'Сравнить цвет экранов по очереди',
    description:'Выберите эталон и сравните с ним каждый монитор. Камера оценивает разницу оттенков по серым полям. Для точной работы с цветом нужен колориметр.',
    heading:'Одна рамка на каждый снимок',
    steps:[
      'В Windows выберите «Расширить», включите SDR и отключите «Ночной свет». Начните с похожей яркости. Запишите режим и значения RGB в меню монитора. Подключите телефон и компьютер к одной доверенной сети.',
      'Рядом с монитором нажмите <strong>Экраны → RGB</strong>. Когда экраны будут готовы, отсканируйте QR-код. Для смены эталона нажмите <strong>Точная настройка RGB</strong>, проверьте <strong>Сравнить цвета</strong> и <strong>Эталонный экран</strong>, затем выберите <strong>Камера телефона · QR</strong>.',
      'Снимите на телефон малиновую рамку эталона №1. Затем по порядку снимите каждую бирюзовую рамку отдельно. Оставьте в кадре четыре стороны и серый центр. Не меняйте освещение, отключите вспышку. По возможности зафиксируйте экспозицию и баланс белого. Нажмите <strong>Сравнить на компьютере</strong>.',
      'На ПК проверьте номер экрана и <strong>Разницу в цвете · RGB</strong>. Если программа просит новый QR-код, отсканируйте его, чтобы сохранить замеры. Когда доступна коррекция, нажмите <strong>Попробовать на 90 секунд</strong>.',
      'Дождитесь отсчёта. Сделайте два новых снимка с прежних мест. Сначала снимите №1, затем монитор, номер которого указан на телефоне. Нажмите <strong>Проверить новые цвета</strong>. Время пробы включает съёмку и принятие решения.',
      'Если разница уменьшилась, сравните экраны глазами. До конца отсчёта нажмите на ПК <strong>Сохранить изменения</strong> или <strong>Вернуть</strong>. Дождитесь результата. Нажмите <strong>Следующий экран</strong> или <strong>Завершить сеанс</strong>.'
    ],
    alt:'Два отдельных снимка. На первом малиновая рамка эталона, на втором бирюзовая рамка монитора.',
    caption:'Если экранов три, сначала снимите по очереди №1, №2 и №3. Для проверки изменений на №3 переснимите только №1 и №3.',
    help:'Если что-то не получается',
    tips:[
      ['Что уходит с телефона?', 'Браузер сверяет этап по ключу сеанса. После подтверждения он отправляет три значения RGB для каждого экрана и номер замера. При проверке может добавляться временный идентификатор попытки. Фото остаются на телефоне и могут сохраниться в галерее. Локальный HTTP не зашифрован. Не пересылайте QR-код, избегайте публичного Wi-Fi и завершите сеанс после настройки. Он действует до десяти минут.'],
      ['Кадр не принят или изменилась сеть', 'Переснимите только указанный экран. Если ПК не смог подтвердить доставку, по подсказке переснимите оба. При смене сети откройте <strong>Параметры сеанса</strong>, выберите адрес ПК в сети телефона и нажмите <strong>Новый QR-код</strong>.'],
      ['Цвета вернулись или отсоединился кабель', 'Без подтверждённого улучшения и вашего согласия программа пытается вернуть прежние значения. Подключите монитор, верните исходный цветовой режим и нажмите <strong>Обновить</strong>. Проверьте <strong>Прежние RGB</strong>, если они доступны. Сверьте результат до новой пробы. Для повтора нажмите <strong>Новое сравнение</strong>.'],
      ['Монитор игнорирует RGB', 'Поддержка яркости не гарантирует управление цветом. Проверьте <a href="../ddc-ci/">DDC/CI</a> и режим изображения. На MS27GQ2K-i1 по HDMI в режимах 05 и 0B применяется совместимая таблица гаммы Windows. Значения в меню монитора не меняются.'],
      ['Можно без телефона?', 'Нажмите <strong>Точная настройка RGB</strong>. Для ручных настроек и оценок ICC есть проба на 20 секунд. Пипетка сравнивает цифровые значения RGB и HEX, свет она не измеряет. <a href="../../#color-match">Попробуйте демо</a>, а после изменения цвета <a href="../sync-two-monitors/">выровняйте яркость</a>.']
    ]
  }
}
