import {readFileSync} from 'node:fs'
import {icon} from './icons.mjs'
import {en, ru} from './content.mjs'
import {colorGuide} from './color-guide.mjs'
import {hasColorMatch} from './color-match.mjs'
import {guidesFor2} from './guides-2.mjs'

const base = 'https://mentagra.github.io/LumaPair/'
const repo = 'https://github.com/Mentagra/LumaPair'
const dellMenu = 'https://downloads.dell.com/manuals/all-products/esuprt_electronics_accessories/esuprt_electronics_accessories_monitors/dell-u2422he-monitor_user%27s-guide2_en-us.pdf#page=4'

// "short" is also used for the homepage and navigation between guides.
const coreGuides = [
  {
    slug:'laptop-brightness-keys', image:'screens',
    en:{
      title:'Control an external monitor with your laptop’s brightness keys',
      short:'Use your laptop’s brightness keys',
      description:'When the brightness keys change only the laptop screen, LumaPair can read that level from Windows and send it to a compatible external monitor over DDC/CI.',
      heading:'Make the laptop the source',
      steps:[
        'Keep the lid open. Press a brightness key and check that the built-in display gets brighter or dimmer. The laptop needs to report those changes to Windows.',
        'Connect the external monitor, choose <strong>Extend</strong> in Windows and enable <a href="../ddc-ci/">DDC/CI</a> in the monitor menu if available.',
        'In LumaPair, open <strong>Screens → Brightness source</strong> and select <strong>Built-in laptop display</strong>. Check that the app is active. Enable <strong>Sync</strong> for the external monitor and start with an <strong>Offset</strong> of zero.',
        'Press the laptop keys again. Check both percentages under <strong>Level</strong>. With default calibration and no active limits or automatic rules, both should follow your changes.'
      ],
      alt:'Screens with the built-in display as the source and Studio 27 synced at 64%',
      caption:'The Source badge marks the screen LumaPair reads. The Sync switch marks the monitor it adjusts.',
      help:'When the second screen stops following',
      tips:[
        ['It stopped after I used the slider', 'A slider adjustment switches to manual control. Select <strong>Restore source</strong> in the tray or beside the source list. LumaPair reads the laptop’s current brightness. If the button is missing, press <strong>F5</strong> and select the source again.'],
        ['The laptop is missing from the list', 'Open <strong>Screens → Diagnostics</strong> and check the built-in display. If Windows cannot report its brightness, choose <strong>Manual slider</strong> for the external monitor. You can enable global shortcuts under <strong>Presets</strong>.'],
        ['Both levels move, but the numbers differ', 'Click the external monitor’s percentage to see its target and any limits. For a persistent difference in appearance, try a <a href="../sync-two-monitors/">per-screen offset or calibration</a>.']
      ]
    },
    ru:{
      title:'Как менять яркость внешнего монитора клавишами ноутбука',
      short:'Управление с клавиатуры ноутбука',
      description:'Если клавиши яркости меняют только подсветку ноутбука, LumaPair может считать её уровень через Windows и передать его внешнему монитору с поддержкой DDC/CI.',
      heading:'Выберите ноутбук источником',
      steps:[
        'Оставьте крышку открытой. Нажмите клавишу яркости и убедитесь, что встроенный экран стал светлее или темнее. Для синхронизации Windows должна сообщать об этих изменениях.',
        'Подключите монитор и выберите в Windows режим <strong>Расширить</strong>. В меню самого монитора включите <a href="../ddc-ci/">DDC/CI</a>, если такой пункт есть.',
        'В LumaPair откройте <strong>Экраны → Источник яркости</strong> и выберите <strong>Встроенный экран ноутбука</strong>. Убедитесь, что приложение включено. В строке монитора включите <strong>Синхронизацию</strong> и для начала установите нулевую <strong>Поправку</strong>.',
        'Снова нажмите клавиши яркости. Сравните проценты в столбце <strong>Уровень</strong>. При стандартной калибровке, без ограничений и автоматических правил значения должны меняться вместе.'
      ],
      alt:'На вкладке «Экраны» ноутбук задаёт яркость, а подключённый Studio 27 повторяет его уровень 64 %',
      caption:'Метка «Источник» указывает, откуда LumaPair берёт яркость. Переключатель «Синхронизация» показывает, какому монитору приложение её передаёт.',
      help:'Если второй экран перестал реагировать',
      tips:[
        ['Экран перестал следовать за ноутбуком после настройки ползунком', 'Ползунок включает ручное управление. Нажмите <strong>Вернуть источник</strong> в трее или рядом со списком источников. LumaPair возьмёт текущую яркость ноутбука. Если кнопки нет, нажмите <strong>F5</strong> и выберите источник заново.'],
        ['Встроенного экрана нет в списке', 'Откройте <strong>Экраны → Диагностика</strong> и проверьте встроенный экран. Если Windows не сообщает его яркость, для внешнего монитора выберите <strong>Вручную ползунком</strong>. В разделе <strong>Режимы</strong> можно включить горячие клавиши.'],
        ['Яркость меняется на обоих экранах, но проценты разные', 'Нажмите на процент внешнего монитора, чтобы увидеть расчёт и ограничения. Если один экран постоянно кажется ярче, попробуйте <a href="../sync-two-monitors/">поправку или калибровку</a>.']
      ]
    }
  },
  {
    slug:'sync-two-monitors', image:'calibration',
    en:{
      title:'Sync the brightness of two monitors in Windows',
      short:'Sync and calibrate two monitors',
      description:'Two monitors can look different at the same percentage. Link them to a single control, then adjust the brighter screen so both feel comfortable in daylight and at night.',
      heading:'Start with a single slider',
      steps:[
        'Enable DDC/CI on both external displays. Open <strong>Screens</strong>, choose <strong>Manual slider</strong> as the brightness source and enable <strong>Sync</strong> for both screens. Set both offsets to zero.',
        'Open the same document on both displays. Move the shared slider to 40%. If one screen looks too bright, set its <strong>Offset</strong> to −5. With default calibration and no limits, the targets are now 40% and 35%.',
        'Compare the screens again at a lower and a higher level. If the offset works across the range, keep it. If you need different adjustments, return the offset to zero before calibrating.',
        'Open <strong>Screens → Screen map</strong>, select the monitor and choose <strong>Brightness calibration</strong>. Set its output at 0, 25, 50, 75 and 100%. Keep each value at least as high as the one before it. Use <strong>Preview</strong>, then <strong>Save</strong>.'
      ],
      alt:'Five calibration points with a target of 38% at a source level of 50%',
      caption:'Preview calculates the result without changing the monitor. LumaPair interpolates between points and adds any offset.',
      help:'Check what determines the final level',
      tips:[
        ['An example with a limit', 'If the curve maps 50% to 38% and the offset is +5, the result is 43%. A minimum of 45% raises it to 45%. An active battery limit of 30% still brings it down to 30%.'],
        ['An individual slider gave a different result', 'Individual and group levels skip calibration and offsets. They still respect ranges and limits. Move the shared slider to resume calibrated levels. To undo a curve, select <strong>Reset to defaults → Save</strong>.'],
        ['I prefer the buttons on one monitor', 'Choose that screen under <strong>Brightness source</strong>. Its own level becomes the reference. Only the receiving monitor uses its calibration. Allow a few seconds for LumaPair to detect a change.']
      ]
    },
    ru:{
      title:'Как синхронизировать яркость двух мониторов в Windows',
      short:'Синхронизация и калибровка двух мониторов',
      description:'Даже при одинаковых процентах один экран может казаться светлее. Свяжите мониторы общим ползунком и подберите поправку, с которой удобно работать днём и вечером.',
      heading:'Начните с общего ползунка',
      steps:[
        'Включите DDC/CI на обоих внешних мониторах. В разделе <strong>Экраны</strong> выберите источник <strong>Вручную ползунком</strong> и включите <strong>Синхронизацию</strong> у обоих экранов. Поставьте обе поправки на ноль.',
        'Откройте на обоих экранах один и тот же документ. Общим ползунком задайте 40 %. Если один экран слишком яркий, установите для него <strong>Поправку</strong> −5. При стандартной калибровке и без ограничений получится 40 % и 35 %.',
        'Сравните экраны при более низкой и более высокой яркости. Если поправка подходит во всём диапазоне, оставьте её. Если для разных уровней нужны разные поправки, верните её к нулю перед калибровкой.',
        'Откройте <strong>Экраны → Карта экранов</strong>, выберите монитор и нажмите <strong>Калибровка яркости</strong>. Задайте яркость для уровней 0, 25, 50, 75 и 100 %. Каждое значение должно быть не меньше предыдущего. Проверьте результат в <strong>Предпросмотре</strong> и нажмите <strong>Сохранить</strong>.'
      ],
      alt:'Пять точек калибровки монитора. Для уровня источника 50 % задана яркость 38 %',
      caption:'Предпросмотр показывает расчёт без изменения яркости монитора. Между точками LumaPair вычисляет промежуточные значения и добавляет поправку.',
      help:'От чего зависит итоговая яркость',
      tips:[
        ['Как учитываются ограничения', 'Если по кривой 50 % превращаются в 38 %, то с поправкой +5 получится 43 %. Минимум 45 % поднимет уровень до 45 %. Если при этом действует предел 30 % от батареи, яркость снизится до 30 %.'],
        ['Отдельный ползунок даёт другой результат', 'При управлении отдельным экраном или группой калибровка и поправки пропускаются. Диапазоны и ограничения сохраняются. Вернуться к калибровке можно общим ползунком. Для сброса кривой нажмите <strong>По умолчанию → Сохранить</strong>.'],
        ['Хочу пользоваться кнопками одного монитора', 'Выберите его в списке <strong>Источник яркости</strong>. Он будет задавать уровень, а калибровка сработает на принимающем мониторе. LumaPair может понадобиться несколько секунд, чтобы заметить изменение.']
      ]
    }
  },
  {
    slug:'laptop-lid', image:'power',
    en:{
      title:'Turn off an external monitor when you close the laptop lid',
      short:'Lid control and monitors that wake up again',
      description:'Choose which monitors go dark when the lid closes. If a screen lights up again after a few seconds, try a different power mode for that display alone.',
      heading:'Test standby on one monitor',
      steps:[
        'Plug in the laptop and check what Windows does when you close the lid on AC power. If Windows goes to sleep, it can suspend LumaPair before the monitor receives a command. Battery settings are separate. LumaPair leaves your power plan unchanged.',
        'Keep LumaPair active in the tray. Enable <strong>Events → When the lid closes</strong>. On <strong>Screens</strong>, select one monitor in the <strong>Off</strong> column. Choose a display whose power button you can reach.',
        'Click the gear beside <strong>Off</strong>. Select <strong>When the lid closes</strong> and <strong>Standby</strong>, then save. The global rule and the monitor’s own rule must both be enabled.',
        'Close the lid for at least 15 seconds. Watch whether the screen stays dark. Open the lid, wake Windows if necessary and wait for the picture to return. Check for active lock or idle rules if the display stays off.'
      ],
      alt:'Power-off rules for one display with lid and lock selected and Full power-off enabled',
      caption:'This example shows Full power-off (D6 = 5). Try Standby (D6 = 4) first. Some monitors need their physical power button after full power-off.',
      help:'Choose the behavior you need',
      tips:[
        ['The screen wakes while the lid is closed', 'On our HDMI-connected MS27GQ2K-i1, standby lasted about seven seconds. With the lid open, we selected <strong>Full power-off</strong> for that screen alone. In the next test on AC power, it stayed dark and woke when the lid opened. Results depend on the monitor.'],
        ['The picture did not return', 'Turn the monitor on with its power button, unlock Windows and press <strong>F5</strong> in LumaPair. Switch back to standby. A monitor can support brightness control without accepting power commands.'],
        ['I work with my laptop closed', 'Before closing the lid, clear the lid event in that screen’s settings. To exclude a monitor from every power rule, clear its switch in the <strong>Off</strong> column. Check the Windows lid action too. New external monitors may start with lid control enabled.']
      ]
    },
    ru:{
      title:'Как гасить внешний монитор при закрытии крышки ноутбука',
      short:'Закрытие крышки и повторное включение монитора',
      description:'Выберите, какие мониторы должны гаснуть при закрытии крышки. Если через несколько секунд экран снова загорается, можно изменить режим питания только для него.',
      heading:'Проверьте режим ожидания на одном мониторе',
      steps:[
        'Подключите ноутбук к сети. Проверьте, что Windows делает при закрытии крышки от сети. Если включается сон, система может приостановить LumaPair до отправки команды монитору. Для батареи действует отдельная настройка. LumaPair не меняет план питания.',
        'Оставьте LumaPair включённой в трее. Включите <strong>События → При закрытии крышки</strong>. На вкладке <strong>Экраны</strong> отметьте <strong>Гасить</strong> у одного внешнего монитора. Выберите тот, до чьей кнопки питания легко дотянуться.',
        'Нажмите шестерёнку рядом с <strong>Гасить</strong>. Отметьте <strong>При закрытии крышки</strong>, выберите <strong>Режим ожидания</strong> и сохраните изменения. Правило должно быть включено и в «Событиях», и у самого монитора.',
        'Закройте крышку хотя бы на 15 секунд. Посмотрите, остаётся ли экран тёмным. Откройте крышку, при необходимости выведите Windows из сна и дождитесь изображения. Если экран не включился, проверьте правила блокировки и бездействия.'
      ],
      alt:'Настройки одного монитора. Включено полное выключение при закрытии крышки и блокировке Windows',
      caption:'На снимке выбрано полное выключение (D6 = 5). Сначала попробуйте режим ожидания (D6 = 4). После полного выключения некоторые мониторы приходится включать кнопкой.',
      help:'Как подобрать режим для своего монитора',
      tips:[
        ['Монитор загорается при закрытой крышке', 'Наш MS27GQ2K-i1 по HDMI выходил из режима ожидания примерно через семь секунд. Мы открыли крышку и выбрали <strong>Полное выключение</strong> только для этого экрана. В следующем тесте от сети монитор оставался тёмным и включился сам при открытии крышки. Результат зависит от модели.'],
        ['Изображение не вернулось', 'Включите монитор кнопкой питания, разблокируйте Windows и нажмите <strong>F5</strong> в LumaPair. Верните режим ожидания. Некоторые мониторы позволяют менять яркость, но не принимают команды питания.'],
        ['Я работаю с закрытым ноутбуком', 'Заранее снимите отметку закрытия крышки в настройках этого экрана или отключите <strong>Гасить</strong>, чтобы исключить его из всех правил гашения. Проверьте также действие Windows при закрытии крышки. Для нового монитора гашение может включиться автоматически.']
      ]
    }
  },
  {
    slug:'hdmi-brightness', image:'map',
    en:{
      title:'How to adjust monitor brightness over HDMI',
      short:'Check an HDMI cable, adapter or dock',
      description:'An HDMI connection can carry a picture even if brightness commands never reach the monitor. Compare a direct cable with your usual dock or adapter to find where control stops working.',
      heading:'Compare the same monitor twice',
      steps:[
        'Write down the current brightness from the monitor’s own menu and check that you can adjust it there. Enable <a href="../ddc-ci/">DDC/CI</a> if available. Keep the display awake.',
        'Connect HDMI directly from the computer to the monitor if possible. In LumaPair, press <strong>F5</strong>, then open <strong>Screens → Diagnostics</strong>. Select the monitor and click <strong>Run check</strong>. Note the brightness reading.',
        'Choose <strong>Manual slider</strong> under <strong>Brightness source</strong>. Enable <strong>Sync</strong> for the test monitor. Clear it for any screen you want to leave alone. Move the slider a few points, check the monitor’s own menu and restore the original level.',
        'Reconnect the dock or adapter. Keep the same monitor input and cable where possible. Press <strong>F5</strong>, recheck the selected screen and repeat the reading and adjustment. Restore your preferred source and sync switches afterwards.'
      ],
      alt:'Screen map showing a 30% scheduled limit and a matching target and brightness reading',
      caption:'Click the percentage in the Level column to check the calculation. In this example a schedule caps brightness at 30%, even with a 64% source.',
      help:'What the two tests tell you',
      tips:[
        ['Direct HDMI works, the dock does not', 'The dock, adapter or connection path may block control commands. Bypass one device at a time. If the computer has another output, a direct DisplayPort connection is also worth testing.'],
        ['Both connections show a level, but brightness stays put', 'Check <strong>Why this brightness?</strong> on the screen map. If the target changed, look for picture modes such as HDR or dynamic contrast that might restrict brightness. A successful read alone does not prove the display accepts changes.'],
        ['Neither connection returns a level', 'Check the monitor manual for DDC/CI and try another cable if available. A missing response has several possible causes. In a compatibility report, include the monitor model and which connection you tested. Leave out serial numbers.']
      ]
    },
    ru:{
      title:'Как регулировать яркость монитора по HDMI',
      short:'Проверка HDMI, переходника и док-станции',
      description:'Изображение по HDMI может передаваться, даже если команды яркости до монитора не доходят. Сравните прямое подключение и работу через привычную док-станцию или переходник.',
      heading:'Дважды проверьте один монитор',
      steps:[
        'Откройте меню самого монитора, запомните исходную яркость и убедитесь, что её можно менять кнопками. Включите <a href="../ddc-ci/">DDC/CI</a>, если такой пункт есть. Оставьте монитор включённым.',
        'По возможности соедините компьютер и монитор кабелем HDMI напрямую. В LumaPair нажмите <strong>F5</strong> и откройте <strong>Экраны → Диагностика</strong>. Выберите монитор, нажмите <strong>Проверить</strong> и запишите показание яркости.',
        'В списке <strong>Источник яркости</strong> выберите <strong>Вручную ползунком</strong>. Включите <strong>Синхронизацию</strong> у проверяемого монитора. Для экранов, которые хотите оставить без изменений, отключите её. Сдвиньте ползунок на несколько пунктов, проверьте яркость в меню монитора и верните исходный уровень.',
        'Подключите док-станцию или переходник. По возможности оставьте тот же кабель и вход монитора. Нажмите <strong>F5</strong>, проверьте выбор экрана и повторите оба теста. В конце верните привычный источник и настройки синхронизации.'
      ],
      alt:'Карта экранов показывает действующий предел по расписанию 30 %. Расчётная и фактическая яркость совпадают',
      caption:'Нажмите на процент в столбце «Уровень», чтобы увидеть расчёт. В этом примере яркость источника составляет 64 %, а расписание ограничивает результат до 30 %.',
      help:'Как понять результат',
      tips:[
        ['Напрямую всё работает, а через док-станцию нет', 'Док-станция или переходник могут блокировать команды. Поочерёдно исключите из цепочки промежуточные устройства. При наличии подходящего разъёма попробуйте прямое подключение по DisplayPort.'],
        ['При обоих подключениях уровень виден, но яркость не меняется', 'Откройте <strong>Почему такая яркость?</strong> на карте экранов. Если расчётный уровень изменился, проверьте, не ограничивают ли яркость HDR или динамическая контрастность. Успешное чтение ещё не гарантирует, что монитор примет команду изменения.'],
        ['Оба раза нет показаний яркости', 'Найдите DDC/CI в инструкции монитора. Если есть другой кабель, проверьте с ним. У отсутствия ответа бывают разные причины. В отчёте о совместимости укажите модель и способы подключения. Не указывайте серийный номер.']
      ]
    }
  },
  {
    slug:'ddc-ci', image:'diagnostics',
    en:{
      title:'What is DDC/CI and how do I enable it?',
      short:'Enable DDC/CI on a monitor',
      description:'DDC/CI lets software communicate with an external monitor. LumaPair uses it to read brightness and send adjustments. A monitor may support brightness but ignore volume or power commands.',
      heading:'Find the option on the monitor',
      steps:[
        'Use the physical buttons or joystick on the monitor to open its on-screen menu. Look for <strong>DDC/CI</strong>. The location depends on the model.',
        `For example, the <a href="${dellMenu}">Dell U2422HE guide (PDF, page 4)</a> shows <strong>Others → DDC/CI → On</strong>. On another model, search its own manual for the same term. If you cannot find a switch, try the read test first.`,
        'Close the monitor menu. With the lid open and Windows unlocked, press <strong>F5</strong> in LumaPair. Go to <strong>Screens → Diagnostics</strong>, choose the external monitor and click <strong>Run check</strong>.',
        'Look at the brightness row separately from the others. The check only reads values. To confirm that changes work too, try a small brightness adjustment, verify it in the monitor menu and return to your starting level.'
      ],
      alt:'Diagnostics with a brightness reading of 30%, contrast of 52% and no response for volume',
      caption:'The brightness reading succeeded. “No response” for volume only describes that one command.',
      help:'Read the diagnostic results',
      tips:[
        ['Brightness responds but power does not', 'Power control uses a separate command, D6. You may still use brightness sync. If you need lid control, start with a <a href="../laptop-lid/">standby test</a> while you can reach the power button.'],
        ['Nothing responds', 'Try a direct connection instead of a dock, adapter or KVM switch. Follow the <a href="../hdmi-brightness/">HDMI comparison</a> to check the cable and each device separately.'],
        ['The laptop works but the monitor does not', 'LumaPair reads the built-in panel through Windows. That test checks a different connection. Select the external monitor by name in Diagnostics and repeat the check.']
      ]
    },
    ru:{
      title:'Что такое DDC/CI и как включить его на мониторе',
      short:'Как включить DDC/CI на мониторе',
      description:'DDC/CI позволяет программам обмениваться командами с внешним монитором. Через него LumaPair читает и меняет яркость. Монитор может поддерживать яркость, но не отвечать на команды громкости или питания.',
      heading:'Найдите настройку в меню монитора',
      steps:[
        'Откройте экранное меню кнопками или джойстиком самого монитора. Найдите пункт <strong>DDC/CI</strong>. Его расположение зависит от модели.',
        `Например, в <a href="${dellMenu}">руководстве Dell U2422HE (PDF, стр. 4)</a> показан путь <strong>Others → DDC/CI → On</strong>. Для другой модели поищите DDC/CI в её инструкции. Если переключатель не нашёлся, попробуйте сразу проверить чтение.`,
        'Закройте меню монитора. Откройте крышку ноутбука, разблокируйте Windows и нажмите <strong>F5</strong> в LumaPair. Откройте <strong>Экраны → Диагностика</strong>, выберите внешний монитор и нажмите <strong>Проверить</strong>.',
        'Посмотрите отдельно на строку яркости. Диагностика только читает значения. Для проверки регулировки слегка измените яркость, сверьте результат с меню монитора и верните исходный уровень.'
      ],
      alt:'В диагностике видны яркость 30 % и контрастность 52 %. Для громкости показано «Нет ответа»',
      caption:'Яркость успешно считана. Сообщение «Нет ответа» в строке громкости относится только к этой команде.',
      help:'Что означают результаты диагностики',
      tips:[
        ['Яркость читается, а питание нет', 'За питание отвечает отдельная команда D6. Синхронизацией яркости можно продолжать пользоваться. Для гашения по крышке сначала <a href="../laptop-lid/">проверьте режим ожидания</a>, пока кнопка питания под рукой.'],
        ['Нет ответа ни на одну команду', 'Попробуйте подключиться напрямую, без док-станции, переходника или KVM-переключателя. В <a href="../hdmi-brightness/">инструкции по HDMI</a> показано, как по отдельности проверить кабель и промежуточные устройства.'],
        ['Ноутбук отвечает, а внешний монитор нет', 'Яркость встроенного экрана LumaPair получает через Windows. Эта проверка не затрагивает DDC/CI. В диагностике выберите по имени внешний монитор и повторите проверку.']
      ]
    }
  }
]

const modernGuides=guidesFor2(coreGuides)
export function guidesFor(tag) {
  if (Number(tag.slice(1).split('.')[0]) >= 2) return modernGuides
  return hasColorMatch(tag) ? [colorGuide,...coreGuides] : coreGuides
}

const labels = {
  en: {
    ...en, steps:'Steps', related:'More guides', help:'Troubleshooting',
    downloads:'Get LumaPair for Windows', enlarge:'Open full-size screenshot',
    author:'Anton Tsukanov', support:'Share a monitor test', guide:'Full user guide'
  },
  ru: {
    ...ru, steps:'Порядок действий', related:'Другие инструкции', help:'Если что-то не работает',
    downloads:'Скачать LumaPair для Windows', enlarge:'Открыть снимок в полном размере',
    author:'Антон Цуканов', support:'Рассказать о своём мониторе', guide:'Полное руководство'
  }
}

function page(guide, lang, tag, size) {
  const ru = lang === 'ru'
  const t = labels[lang]
  const g = guide[lang]
  const path = `guides/${guide.slug}/`
  const root = ru ? '../../../' : '../../'
  const home = '../../'
  const enPath = ru ? root + path : './'
  const ruPath = ru ? './' : root + 'ru/' + path
  const other = ru ? 'en' : 'ru'
  const canonical = base + (ru ? 'ru/' : '') + path
  const image = guide.illustration ? root + guide.illustration : home + `images/${guide.image}.png`
  // Link previews use a full-size PNG even for the vector diagram.
  const social = guide.illustration ? {src:root+`media/cover-${lang}.png`, width:1280, height:640, alt:t.headline+' '+t.accent}
                                    : {src:image,...size,alt:g.alt}
  const escape = value => value.replaceAll('&','&amp;').replaceAll('"','&quot;').replaceAll('<','&lt;')
  const title = escape(g.title) + ' · LumaPair'
  const meta = {
    '@context':'https://schema.org', '@type':'TechArticle', headline:g.title,
    description:g.description, inLanguage:lang, url:canonical, mainEntityOfPage:canonical,
    image:new URL(social.src, canonical).href,
    author:{'@type':'Person', name:t.author, alternateName:'Mentagra'}
  }
  const brand = `<a class="brand" href="${home}" aria-label="LumaPair"><img src="${root}media/icon.png" alt="" width="38" height="38">Luma<span>Pair</span></a>`
  return `<!doctype html>
<html lang="${lang}" id="top" data-en="${enPath}" data-ru="${ruPath}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>${title}</title>
<meta name="description" content="${escape(g.description)}">
<meta name="theme-color" content="#fffcf7">
<link rel="canonical" href="${canonical}">
<link rel="alternate" hreflang="en" href="${base}${path}">
<link rel="alternate" hreflang="ru" href="${base}ru/${path}">
<link rel="alternate" hreflang="x-default" href="${base}${path}">
<meta property="og:type" content="article">
<meta property="og:site_name" content="LumaPair">
<meta property="og:locale" content="${ru?'ru_RU':'en_US'}">
<meta property="og:title" content="${title}">
<meta property="og:description" content="${escape(g.description)}">
<meta property="og:url" content="${canonical}">
<meta property="og:image" content="${meta.image}">
<meta property="og:image:width" content="${social.width}">
<meta property="og:image:height" content="${social.height}">
<meta property="og:image:alt" content="${escape(social.alt)}">
<meta name="twitter:card" content="summary">
<script type="application/ld+json">${JSON.stringify(meta).replaceAll('<','\\u003c')}</script>
<link rel="icon" href="${root}media/icon.png">
<script src="${root}locale.js"></script>
<link rel="preload" href="${root}font/onest.woff2" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="${root}style.css">
<link rel="stylesheet" href="${root}guides.css">
</head>
<body>
<a class="skip" href="#main">${t.skip}</a>
<header class="wrap">${brand}
<nav><a href="#steps">${t.steps}</a><a href="#help">${t.help}</a><a href="#related">${t.related}</a></nav>
<div class="links"><a href="${repo}" aria-label="GitHub">${icon('github')}<span>GitHub</span></a>
<a class="lang" href="${ru?enPath:ruPath}?lang=${other}" lang="${other}" hreflang="${other}" aria-label="${t.language}" title="${t.language}">${icon('lang')}${other.toUpperCase()}</a></div>
</header>
<main id="main">
<article class="wrap">
<div class="guide-intro">
<div class="version"><a href="${repo}/releases/tag/${tag}"><b>${tag}</b></a>Windows 10 / 11 · x64</div>
<h1>${g.title}</h1>
<p>${g.description}</p>
<a class="more" href="${home}">${t.downloads}${icon('right')}</a>
</div>
<section class="guide-steps" id="steps">
<div><h2>${g.heading}</h2>
<ol>${g.steps.map(text=>`<li>${text}</li>`).join('\n')}</ol></div>
<figure>
<div class="preview"><a href="${image}"${guide.illustration?'':` title="${t.enlarge}"`}><img src="${image}" alt="${escape(g.alt)}" width="${size.width}" height="${size.height}"></a></div>
<figcaption>${g.caption}</figcaption>
</figure>
</section>
<section class="guide-help" id="help">
<h2>${g.help}</h2>
<dl>${g.tips.map(([label,text])=>`<dt>${label}</dt><dd>${text}</dd>`).join('\n')}</dl>
</section>
</article>
<section class="guide-links" id="related"><div class="wrap">
<h2>${t.related}</h2>
<ul>${guidesFor(tag).filter(item=>item!==guide).map(item=>`<li><a href="../${item.slug}/">${item[lang].short}${icon('right')}</a></li>`).join('\n')}</ul>
<div class="guide-resources">
<a class="more" href="${repo}/blob/${tag}/docs/guide.${lang}.md">${t.guide}${icon('right')}</a>
<a class="more" href="${repo}/issues/new?template=compatibility.yml">${t.support}${icon('right')}</a>
</div>
</div></section>
</main>
<footer class="wrap">${brand}<span>© 2026 ${t.author} (Mentagra)</span>
<a href="${repo}/blob/${tag}/${ru?'README.ru.md#о-проекте':'README.md#project'}">${t.terms}</a>
<a href="${repo}">GitHub</a><a href="#top" aria-label="${t.top}">${icon('up')}</a></footer>
</body></html>`
}

export function buildGuides({save, copy, tag}) {
  copy('guides.css')
  for (const lang of ['en','ru']) {
    const ru = lang === 'ru'
    const prefix = ru ? 'ru/' : ''
    const available = new Set(labels[lang].panels.map(([image])=>image))
    for (const guide of guidesFor(tag)) {
      if (guide.illustration) {
        save(`${prefix}guides/${guide.slug}/index.html`, page(guide, lang, tag, {width:720, height:500}))
        continue
      }
      const source = `../docs/images/${ru?'':'en/'}${guide.image}.png`
      if (!available.has(guide.image)) {
        copy(source, `${prefix}images/${guide.image}.png`)
        available.add(guide.image)
      }
      const png = readFileSync(new URL(source, import.meta.url))
      const size = {width:png.readUInt32BE(16), height:png.readUInt32BE(20)}
      save(`${prefix}guides/${guide.slug}/index.html`, page(guide, lang, tag, size))
    }
  }
}
