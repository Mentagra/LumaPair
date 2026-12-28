// Preview colors on this page only. No device, photo or network access.
{
  const scene = document.querySelector('.color-demo')
  const channels = [...scene.querySelectorAll('.pair-mix input')]
  const choices = scene.querySelectorAll('[data-balance]')
  const target = scene.querySelector('.pair-display:last-child .pair-value')

  function paint() {
    const values = channels.map(input => input.valueAsNumber)
    scene.style.setProperty('--sample', 'rgb(' + values.join(',') + ')')
    target.textContent = values.join(' · ')
    channels.forEach(input => {
      input.style.setProperty('--fill', (input.valueAsNumber / 255 * 100) + '%')
      input.nextElementSibling.value = input.value
    })
    for (const button of choices)
      button.setAttribute('aria-pressed', String(button.dataset.balance === values.join(',')))
  }

  for (const input of channels) input.addEventListener('input', paint)
  for (const button of choices) button.addEventListener('click', () => {
    const values = button.dataset.balance.split(',')
    channels.forEach((input,i) => { input.value = values[i] })
    paint()
  })
  paint()
  scene.classList.add('interactive')
}
