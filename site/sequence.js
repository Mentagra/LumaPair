// Both demonstrations work entirely on the page. No device or network APIs.
{
  const demo = document.querySelector('.curve-example')
  const slider = document.querySelector('#light')
  const laptop = demo.querySelector('[data-input]')
  const monitor = demo.querySelector('[data-output]')
  const curve = [0,20,60,85,100]
  function report() {
    const level = slider.valueAsNumber
    const left = Math.min(3,Math.floor(level / 25))
    const result = Math.round(curve[left] + (curve[left+1] - curve[left]) * (level / 25 - left))
    laptop.textContent = slider.disabled ? '—' : level + '%'
    monitor.textContent = slider.disabled ? '—' : result + '%'
  }
  slider.addEventListener('input', report)
  document.querySelector('#lid').addEventListener('click', report)
  report()
  demo.hidden = false
}

{
  const scene = document.querySelector('.color-demo')
  const mode = scene.querySelector('.demo-mode')
  const walk = scene.querySelector('.walk')
  const rows = [...walk.querySelectorAll('[data-action]')]
  const next = walk.querySelector('[data-next]')
  const back = walk.querySelector('[data-back]')
  const [before, preview] = scene.querySelectorAll('[data-balance]')
  const choose = 7, kept = 8, reverted = 9
  let current = 0

  function show(step) {
    current = step
    const row = rows[step]
    rows.forEach(item => { item.hidden = item !== row })
    scene.dataset.focus = row.dataset.focus
    next.textContent = row.dataset.action
    back.hidden = step !== choose
    // Reuse the swatches and manual sliders. Only the trial changes their values.
    if (step === 4) preview.click()
    if (step === 0 || step === reverted) before.click()
  }

  next.addEventListener('click', () => show(current >= kept ? 0 : current + 1))
  back.addEventListener('click', () => {
    show(reverted)
    next.focus()
  })
  function setMode(manual) {
    walk.hidden = manual
    mode.textContent = manual ? mode.dataset.camera : mode.dataset.manual
    if (manual) delete scene.dataset.focus
    else show(0)
  }
  mode.addEventListener('click', () => setMode(!walk.hidden))
  setMode(false)
  mode.hidden = false
}
