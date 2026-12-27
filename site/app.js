const demo = document.querySelector('.demo')
const slider = document.querySelector('#light')
const output = document.querySelector('output')
const button = document.querySelector('#lid')
function renderBrightness() {
  const level = slider.valueAsNumber
  demo.style.setProperty('--light', 0.16 + level / 100)
  slider.style.setProperty('--fill', level + '%')
  slider.setAttribute('aria-valuetext', level + '%')
  output.value = slider.disabled ? '—' : level + '%'
}
slider.addEventListener('input', renderBrightness)
button.addEventListener('click', () => {
  const closed = demo.classList.toggle('closed')
  slider.disabled = closed
  const label = closed ? button.dataset.open : button.dataset.close
  button.querySelector('span').textContent = label
  button.setAttribute('aria-label', label)
  button.setAttribute('aria-expanded', String(!closed))
  renderBrightness()
})
renderBrightness()

const choices = document.querySelectorAll('[data-view]')
for (const option of choices) {
  option.addEventListener('click', () => {
    document.querySelector('.caption').textContent = option.querySelector('.full').lastChild.textContent
    for (const el of choices) {
      el.setAttribute('aria-pressed', String(el === option))
      document.getElementById(el.getAttribute('aria-controls')).hidden = el !== option
    }
  })
}
function showHashes() {
  if (location.hash === '#verify') document.querySelector('#verify').open = true
}
showHashes()
document.querySelector('a[href="#verify"]').addEventListener('click', () => {
  document.querySelector('#verify').open = true
})
window.addEventListener('hashchange', showHashes)
document.querySelector('.lang').addEventListener('click', event => {
  const link = event.currentTarget
  const url = new URL(link.href)
  url.hash = location.hash
  link.href = url.href
})
