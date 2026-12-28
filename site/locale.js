// Explicit language links work even with blocked storage and outrank auto-detection.
(() => {
  const url = new URL(location.href)
  const requested = url.searchParams.get('lang')
  const current = document.documentElement.lang
  const key = 'lumapair.language'
  let choice
  try {
    choice = localStorage.getItem(key)
    if (requested === current) localStorage.setItem(key, current)
  } catch { /* Private browsing can disable storage. */ }
  if (requested === current) {
    url.searchParams.delete('lang')
    history.replaceState(null, '', url)
  } else if (current === 'en' && (choice === 'ru' || (!choice && /^ru\b/i.test(navigator.language)))) {
    const target = new URL(document.documentElement.dataset?.ru || 'ru/', url)
    target.search = url.search
    target.hash = url.hash
    location.replace(target)
  }
})()
