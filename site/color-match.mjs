import {icon} from './icons.mjs'

export function hasColorMatch(tag) {
  const [major, minor] = tag.slice(1).split('.').map(Number)
  return major > 1 || (major === 1 && minor >= 6)
}

export const colors = {
  en: {
    title:'LumaPair — Monitor brightness and RGB balance for Windows',
    description:'Sync monitor brightness with your laptop keys. Match the tint of two screens with a phone photo or RGB controls. Free for Windows 10 and 11.',
    sub:'Adjust your monitors with the brightness keys on your laptop. Match their colors and turn them off when you close the lid.',
    jump:'Try RGB', automation:'Brightness automation',
    kicker:'New in 1.6 · Color Match', heading:'Does one screen look warmer?',
    intro:'Use your laptop or another screen as a reference. LumaPair can adjust the red, green and blue channels on a compatible external monitor.',
    steps:[
      'On a trusted network, open <strong>Screens → RGB → Compare colors</strong>. Select <strong>Phone camera</strong>, create a QR code and scan it.',
      'Fit both colored frames in one photo. The phone finds the two gray centers automatically. Check the markers and send the readings.',
      'Preview the suggested balance on your PC. Take a second photo within 45 seconds to compare. Keep the change only if the screens look closer.'
    ],
    guide:'How to match two screens', demo:'RGB demo', before:'Before', preview:'Preview',
    labels:['Reference','Adjusted'], channels:['Red','Green','Blue'],
    help:'Move the sliders to change the illustration. Your monitor may use a different RGB scale.',
    modes:[
      ['Manual RGB','Change one channel at a time or try a warmer or cooler preset. Preview the result for 20 seconds.'],
      ['ICC profiles','Compare the white points estimated from compatible Windows profiles. An estimate can give you a starting balance.'],
      ['Eyedropper','Compare RGB and HEX values of two digital pixels. The same numbers can look different on two panels.']
    ],
    requirements:'RGB adjustment also needs a monitor color mode that accepts individual channel changes over DDC/CI.',
    questions:[
      ['Is a phone accurate enough to match colors?', 'A photo can help you spot a tint difference. Exposure, reflections and camera processing affect the estimate. For precise color work, use a colorimeter.'],
      ['What happens if I don’t keep the changes?', 'LumaPair tries to restore the previous RGB values when the preview expires or you choose Revert. Keep the screen connected and awake. If the connection drops, check its color mode and values in the monitor menu before trying again.']
    ],
    privacy:'The optional phone session uses unencrypted local HTTP. Use a trusted network. Photos stay on the phone. After you confirm, its browser sends six RGB values and a session key to your PC.'
  },
  ru: {
    title:'LumaPair — яркость и баланс RGB мониторов в Windows',
    description:'Меняйте яркость мониторов клавишами ноутбука. Подберите оттенок двух экранов по фото с телефона или вручную с помощью RGB. Бесплатно для Windows 10 и 11.',
    sub:'Меняйте яркость мониторов клавишами ноутбука, подбирайте баланс цвета и гасите экраны при закрытии крышки.',
    jump:'Демо RGB', automation:'Автоматизация яркости',
    kicker:'Новое в 1.6 · Color Match', heading:'Один экран желтит?',
    intro:'Возьмите за эталон экран ноутбука или другой монитор. На совместимом внешнем мониторе LumaPair позволяет настроить красный, зелёный и синий каналы.',
    steps:[
      'Подключите оба устройства к одной доверенной сети. Откройте <strong>Экраны → RGB → Сравнить цвета</strong>. В разделе «Камера телефона» создайте QR-код и отсканируйте его.',
      'Снимите обе цветные рамки в одном кадре. Телефон сам найдёт центры серых полей. Проверьте метки и отправьте показания.',
      'На компьютере запустите предпросмотр. За 45 секунд сделайте второй снимок для сравнения. Сохраните результат, если оттенки стали ближе.'
    ],
    guide:'Как настроить цвет', demo:'Демо RGB', before:'До', preview:'Предпросмотр',
    labels:['Эталон','Настраиваемый'], channels:['Красный','Зелёный','Синий'],
    help:'Ползунки меняют цвет на рисунке. На вашем мониторе шкала RGB может отличаться.',
    modes:[
      ['Вручную','Меняйте каналы по одному или попробуйте более тёплый или холодный режим. На предпросмотр есть 20 секунд.'],
      ['Профили ICC','Сравните точки белого по совместимым профилям Windows. Оценку можно взять за основу для настройки RGB.'],
      ['Пипетка','Сравните значения RGB и HEX двух пикселей. При одинаковых числах оттенки на разных экранах могут отличаться.']
    ],
    requirements:'Для регулировки RGB монитор должен поддерживать изменение отдельных каналов по DDC/CI в выбранном цветовом режиме.',
    questions:[
      ['Насколько точна настройка по фото?', 'Снимок помогает заметить разницу в оттенках. На оценку влияют экспозиция, блики и обработка снимка камерой. Для точной работы с цветом нужен колориметр.'],
      ['Что будет, если не сохранить изменения?', 'По окончании предпросмотра или по кнопке отмены LumaPair пытается вернуть прежние значения RGB. Оставьте экран включённым и подключённым. Если связь прервётся, проверьте цветовой режим и значения в меню монитора.']
    ],
    privacy:'Сеанс с телефоном использует локальный HTTP без шифрования. Выберите доверенную сеть. Фото остаётся на телефоне. После подтверждения браузер отправляет на компьютер шесть значений RGB и ключ сеанса.'
  }
}

// Swatch values are illustrative sRGB colors. Hardware gain scales vary by monitor.
export function colorSection(t) {
  const before = [157,136,105]
  return `<section class="wrap block match" id="color-match" aria-labelledby="match-title">
<div class="match-intro"><div class="kicker">${t.kicker}</div>
<h2 id="match-title">${t.heading}</h2><p>${t.intro}</p></div>
<div class="color-demo" role="group" aria-label="${t.demo}" aria-describedby="rgb-help">
<div class="pair-top"><span>${t.demo}</span>${t.walk?`<button hidden type="button" class="demo-mode" data-manual="${t.manual}" data-camera="${t.camera}"></button>`:''}<div class="pair-switch">
<button type="button" data-balance="${before}" aria-pressed="true">${t.before}</button>
<button type="button" data-balance="130,129,126" aria-pressed="false">${t.preview}</button></div></div>
<div class="pair-screens">${t.labels.map((label,i)=>`<div class="pair-display">
<div class="pair-panel" aria-hidden="true"><i></i></div>
<div class="pair-name"><b>${i+1}</b>${label}</div>
<span class="pair-value">${i?before.join(' · '):'128 · 128 · 128'}</span></div>`).join('')}</div>
${t.walk?`<div class="walk" hidden>
<div role="status" aria-atomic="true">${t.walk.map(([step,details,action,focus])=>`
<div hidden data-action="${action}" data-focus="${focus}"><strong>${step}</strong><p>${details}</p></div>`).join('')}</div>
<div class="walk-actions"><button type="button" data-next></button><button type="button" data-back>${t.revert}</button></div>
</div>`:''}<div class="pair-mix">${t.channels.map((label,i)=>`<label><span aria-hidden="true">${'RGB'[i]}</span>
<input id="rgb-${i}" aria-label="${label}" type="range" min="0" max="255" value="${before[i]}">
<output for="rgb-${i}" aria-live="off">${before[i]}</output></label>`).join('')}</div>
<p id="rgb-help">${t.help}</p></div>
<div class="match-copy"><ol>${t.steps.map(step=>`<li>${step}</li>`).join('\n')}</ol>
<a class="more" href="guides/color-match/">${t.guide}${icon('right')}</a></div>
<div class="match-tools">${t.modes.map(([name,description],i)=>`<div><h3>${icon(['settings','screens','picker'][i])}${name}</h3><p>${description}</p></div>`).join('\n')}</div>
</section>`
}
