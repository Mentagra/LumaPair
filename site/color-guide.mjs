export const colorGuide = {
  slug:'color-match', illustration:'media/color-match.svg',
  en:{
    title:'Match monitor colors with a phone photo or RGB controls',
    short:'Match the tint of two screens',
    description:'If whites look warmer on one screen, choose a reference and compare two gray patches. Color Match helps you estimate a correction for one external monitor.',
    heading:'Take one photo of both screens',
    steps:[
      'In Windows, extend your desktop. Use SDR and turn off Night light. Bring the two screens to a similar brightness. Enable <a href="../ddc-ci/">DDC/CI</a> on the external monitor and note its color mode and RGB values.',
      'Open <strong>Screens → RGB</strong> next to the monitor you want to adjust. Choose the reference screen and enable <strong>Compare colors</strong>. Keep LumaPair visible so both test charts stay on screen.',
      'Use a trusted local network for both devices. Select <strong>Phone camera → Create QR code</strong>. Scan the code with your phone and open the page in a browser. You can leave the QR code out of the photo.',
      'Turn off flash and face both displays. Include the full pink and turquoise frames in one photo. The phone finds both gray centers. Check the markers and tap <strong>Send RGB values to the PC</strong>.',
      'Review the suggestion on the PC. If an adjustment is available, start the <strong>45-second preview</strong>. Once the countdown begins, take another photo from the same position. Check the markers and send the readings again.',
      'A lower score means the camera sees a closer tint match. Check the result by eye. Choose <strong>Keep changes</strong> before the timer expires or <strong>Revert</strong> to undo the preview.'
    ],
    alt:'A phone in landscape orientation frames two displays. Marker 1 is on the pink reference chart and marker 2 is on the turquoise chart.',
    caption:'The pink frame marks the reference. The turquoise frame marks the monitor that receives RGB changes. Their left-to-right order can vary.',
    help:'Getting a reliable comparison',
    tips:[
      ['Who receives the picture?', 'The browser processes the photo on the phone. After confirmation it sends six RGB numbers with a session key to the PC. The camera may keep a copy on your phone. Local HTTP is unencrypted. Keep the QR code private and end the session when finished. It expires after ten minutes.'],
      ['The phone cannot find both markers', 'Read the message above the photo. Keep both charts visible, move closer and leave space around the colored borders. Avoid flash, reflections and deep shadows. If a marker misses its gray patch, take another photo.'],
      ['The monitor ignores RGB changes', 'Some monitors allow brightness changes while locking RGB gains. Check the monitor menu for a custom color mode. After changing modes, refresh the values in LumaPair and note them again.'],
      ['How do I adjust the monitor without a phone?', 'Open <strong>RGB</strong> and adjust one channel at a time. Choose a warmer or cooler preset or move the individual sliders. Manual changes and ICC suggestions have a 20-second preview. <a href="../../#color-match">Try the RGB demo</a> before changing a real display.'],
      ['How do ICC and the eyedropper differ?', 'Compatible ICC profiles can provide an estimated white point for each screen. LumaPair leaves the profiles unchanged. The eyedropper reads a digital pixel after four seconds and displays its RGB and HEX values. Neither method measures emitted light. A phone photo is also an estimate. Use a colorimeter for precise work.'],
      ['What if the preview ends or the cable comes loose?', 'Without confirmation, LumaPair tries to restore the previous values. It also tries to revert if the second photo shows no clear improvement. Keep the monitor awake and connected. If interrupted, restore the connection and color mode, open <strong>RGB → Refresh</strong> and check <strong>Previous RGB</strong> if available. You can restore your recorded values with the monitor buttons.']
    ]
  },
  ru:{
    title:'Как подобрать цвет монитора по фото или вручную',
    short:'Сравнить и настроить цвет двух экранов',
    description:'Если на одном экране белый цвет уходит в желтизну, выберите эталон и сравните два серых поля. Color Match предложит, как изменить баланс RGB внешнего монитора.',
    heading:'Снимите оба экрана в одном кадре',
    steps:[
      'В Windows выберите «Расширить», включите SDR и отключите «Ночной свет». Установите похожую яркость экранов. В меню внешнего монитора включите <a href="../ddc-ci/">DDC/CI</a> и запишите цветовой режим и значения RGB.',
      'Откройте <strong>Экраны → RGB</strong> у монитора, который хотите настроить. Выберите эталонный экран и включите <strong>Сравнить цвета</strong>. Оставьте окно LumaPair открытым, чтобы обе мишени были видны.',
      'Подключите телефон и ПК к одной доверенной локальной сети. Выберите <strong>Камера телефона → Создать QR-код</strong>. Отсканируйте код и откройте страницу в браузере телефона. Сам код в кадр можно не включать.',
      'Отключите вспышку и снимите экраны прямо перед собой. Обе рамки должны целиком попасть на фото. Телефон сам найдёт центры серых полей. Проверьте метки и нажмите <strong>Отправить значения RGB на ПК</strong>.',
      'Посмотрите предложенные значения на компьютере. Если доступна коррекция, запустите <strong>предпросмотр на 45 секунд</strong>. Когда начнётся отсчёт, снимите оба экрана ещё раз с того же места. Проверьте метки и снова отправьте показания.',
      'Чем меньше разница по оценке камеры, тем ближе оттенки. Сравните результат на глаз. До конца отсчёта сохраните изменения или верните прежние настройки.'
    ],
    alt:'Телефон в горизонтальном положении снимает два экрана. Метка 1 находится в центре малиновой рамки, а метка 2 — в центре бирюзовой.',
    caption:'Малиновая рамка обозначает эталон. Настройки RGB меняются на мониторе с бирюзовой рамкой. Экраны могут стоять в любом порядке.',
    help:'Что влияет на результат',
    tips:[
      ['Куда попадает фотография?', 'Браузер обрабатывает снимок на телефоне. После подтверждения он отправляет на ПК шесть чисел RGB и ключ сеанса. Камера может оставить копию в галерее. Локальный HTTP работает без шифрования. Держите QR-код в тайне и завершите сеанс после настройки. Он действует до десяти минут.'],
      ['Телефон не находит обе метки', 'Прочитайте подсказку над фото. Оставьте обе мишени видимыми, подойдите ближе и захватите немного пространства вокруг рамок. Избегайте вспышки, бликов и глубоких теней. Если метка съехала с серого поля, переснимите экраны.'],
      ['Монитор не меняет цвет', 'На некоторых моделях яркость регулируется, а каналы RGB заблокированы. В меню монитора выберите цветовой режим с ручной настройкой. Обновите показания в LumaPair и запишите значения для этого режима.'],
      ['Как обойтись без телефона?', 'Откройте <strong>RGB</strong>. Выберите более тёплый или холодный режим либо двигайте ползунки по одному. На проверку ручных настроек и оценки ICC есть 20 секунд. Попробуйте <a href="../../#color-match">демо RGB</a>, прежде чем менять настройки монитора.'],
      ['Чем отличаются профили ICC и пипетка?', 'По совместимым профилям ICC можно оценить точку белого каждого экрана. LumaPair оставляет профили без изменений. Пипетка через четыре секунды считывает цифровое значение пикселя и показывает RGB и HEX. Свет от экрана эти инструменты не измеряют. Оценка по фото тоже приблизительна. Для точной работы с цветом нужен колориметр.'],
      ['Что будет, если истечёт время или отсоединится кабель?', 'Без подтверждения LumaPair пытается вернуть прежние значения. То же происходит, если второй снимок не показал явного улучшения. Не отключайте монитор до конца проверки. Если связь прервётся, восстановите подключение и прежний цветовой режим. Откройте <strong>RGB → Обновить</strong> и проверьте, доступна ли кнопка <strong>Прежние RGB</strong>. Вернуть записанные значения можно кнопками монитора.']
    ]
  }
}
