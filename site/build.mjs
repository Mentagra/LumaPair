import {readFileSync, writeFileSync, copyFileSync, mkdirSync} from 'node:fs'
import {resolve, dirname, join} from 'node:path'
import {fileURLToPath} from 'node:url'
import {en,ru} from './content.mjs'
import {icon} from './icons.mjs'
import {guidesFor, buildGuides} from './guides.mjs'
import {colors, colorSection, hasColorMatch} from './color-match.mjs'
import {release2} from './release-2.mjs'

const root = dirname(fileURLToPath(import.meta.url))
const repo = 'https://github.com/Mentagra/LumaPair'
const base = 'https://mentagra.github.io/LumaPair/'
const [input, output] = process.argv.slice(2)
if (!input || !output) throw Error('Usage: node site/build.mjs RELEASE.json OUTPUT')
const data = JSON.parse(readFileSync(input, 'utf8'))
const tag = data.tag_name
if (typeof tag !== 'string' || !/^v(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*)$/.test(tag) ||
    !tag.slice(1).split('.').every(n=>Number.isSafeInteger(Number(n))) ||
    data.draft !== false || data.prerelease !== false || !Array.isArray(data.assets))
  throw Error('Expected a stable GitHub release')
// Validation on main can still resolve the previous release before promotion.
const [major, minor] = tag.slice(1).split('.').map(Number)
const modern = major >= 2
if (modern && (data.html_url !== `${repo}/releases/tag/${tag}` ||
    typeof data.published_at !== 'string' || !(Date.parse(data.published_at) <= Date.now())))
  throw Error('Expected a stable published GitHub release from Mentagra/LumaPair')
const hasAutomation = major > 1 || (major === 1 && minor >= 5)
const guides = guidesFor(tag)
const showColor = hasColorMatch(tag)
function file(name) {
  const url = `${repo}/releases/download/${tag}/${name}`
  const assets = data.assets.filter(a => a?.name === name)
  const item = assets[0]
  if (assets.length !== 1 || item.browser_download_url !== url || item.state !== 'uploaded' ||
      !Number.isSafeInteger(item.size) || item.size <= 0 || typeof item.digest !== 'string' ||
      !/^sha256:[a-f0-9]{64}$/.test(item.digest) || /^sha256:([a-f0-9])\1{63}$/.test(item.digest))
    throw Error(`Invalid release asset: ${name}`)
  return {url, name, size: Math.ceil(item.size/1024), sha:item.digest.slice(7)}
}
const msi = file(`LumaPair-${tag.slice(1)}-x64.msi`)
const exe = file('LumaPair.exe')
const sums = file('SHA256SUMS.txt')
// The public source archive is a separately uploaded, checked file. GitHub's
// automatically generated archives are not part of the release asset list.
const source = modern ? file(`LumaPair-${tag.slice(1)}-source.zip`) : null
const bundle = source ? [msi,exe,sums,source] : [msi,exe,sums]
if ((modern && data.assets.length !== bundle.length) ||
    new Set(bundle.map(a=>a.sha)).size !== bundle.length) throw Error('Invalid release asset set or digests')
const out = resolve(output)
function save(path, content) {
  const dest = join(out, path)
  mkdirSync(dirname(dest), {recursive:true})
  writeFileSync(dest, content)
}
function copy(from, to=from) {
  const dest = join(out,to)
  mkdirSync(dirname(dest), {recursive:true})
  copyFileSync(join(root,from),dest)
}
for (const name of ['style.css','app.js','locale.js','font/onest.woff2','font/OFL.txt','media/dusk.webp'])
  copy(name)
copy('../docs/images/icon.png','media/icon.png')
if (showColor) {
  copy('color-match.css')
  copy('color-match.js')
  if (modern) {
    copy('sequence.js')
    copy('sequence.css')
    copy('media/color-steps.svg')
  } else copy('media/color-match.svg')
}

for (const [lang,defaults] of Object.entries({en,ru})) {
  const color = modern ? release2[lang].color : showColor ? colors[lang] : null
  const t = modern ? release2[lang] : color ? {...defaults, title:color.title, description:color.description, sub:color.sub} : defaults
  const russian = lang === 'ru'
  const path = russian ? 'ru/' : ''
  const p = russian ? '../' : './'
  const page = base + path
  const other = russian ? '../' : './ru/'
  const unit = russian ? 'КиБ' : 'KiB'
  const guide = `${repo}/blob/${tag}/docs/guide.${lang}.md`
  const cover = `media/cover-${lang}.png`
  const application = {
    '@context': 'https://schema.org',
    '@type': 'SoftwareApplication',
    '@id': base + '#software',
    name: 'LumaPair',
    inLanguage: lang,
    ...(color && {featureList:[t.panels[0][1],t.panels[1][1],'Color Match',...color.modes.map(([name])=>name)]}),
    description: t.description,
    url: page,
    mainEntityOfPage: page,
    operatingSystem: ['Windows 10 x64', 'Windows 11 x64'],
    applicationCategory: 'UtilitiesApplication',
    softwareVersion: tag.slice(1),
    softwareRequirements: '.NET Framework 4.8',
    author: { '@type': 'Person', name: 'Anton Tsukanov', alternateName: 'Mentagra' },
    image: base + cover,
    screenshot: page + 'images/screens.png',
    downloadUrl: [msi.url, exe.url],
    releaseNotes: repo + '/releases/tag/' + tag,
    isAccessibleForFree: true,
    offers: { '@type': 'Offer', price: '0', priceCurrency: 'USD', url: page }
  }
  copy(cover)
  for (const [key] of t.panels)
    copy(`../docs/images/${russian?'':'en/'}${key}.png`, `${path}images/${key}.png`)
  const privacy = hasAutomation ? t.automation.privacy : t.privacyAnswer
  const questions = [...t.questions, ...(color?.questions || []), ...(hasAutomation ? t.automation.questions : [t.standby]),
    [t.privacyQuestion, color ? privacy + ' ' + color.privacy : privacy]]
  let automation = ''
  if (hasAutomation) {
    const a = t.automation
    copy(`../docs/images/${russian?'':'en/'}automation.png`, `${path}images/automation.png`)
    automation = `<section class="wrap block automation" id="automation" aria-labelledby="automation-title">
<div><div class="kicker">${color?.automation || a.kicker}</div><h2 id="automation-title">${a.title}</h2>
<dl>${a.examples.map(([title,detail])=>`<dt>${title}</dt><dd>${detail}</dd>`).join('\n')}</dl>
<a class="more" href="${application.releaseNotes}">${a.notes} · ${tag}${icon('right')}</a></div>
<div class="preview"><a href="images/automation.png"><img src="images/automation.png" width="802" height="697" loading="lazy" alt="${a.alt}"></a></div>
</section>`
  }
  const brand = `<a class="brand" href="#top" aria-label="LumaPair"><img src="${p}media/icon.png" alt="" width="38" height="38">Luma<span>Pair</span></a>`
  const howTo = russian ? 'Инструкции' : 'Guides'
  const nav = `<a href="${color?'#color-match':hasAutomation?'#automation':'#features'}">${t.features}</a><a href="#guides">${howTo}</a><a href="#compatibility">${t.compatibility}</a><a href="#faq">${t.faq}</a>`
  const meta = s=>s.replaceAll('&','&amp;').replaceAll('"','&quot;')
  save(path+'index.html',`<!doctype html>
<html lang="${lang}" id="top">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>${t.title}</title>
<meta name="description" content="${meta(t.description)}">
<meta name="theme-color" content="#fffcf7">
<link rel="canonical" href="${page}">
<link rel="alternate" hreflang="en" href="${base}">
<link rel="alternate" hreflang="ru" href="${base}ru/">
<link rel="alternate" hreflang="x-default" href="${base}">
<meta property="og:type" content="website">
<meta property="og:site_name" content="LumaPair">
<meta property="og:locale" content="${russian?'ru_RU':'en_US'}">
<meta property="og:title" content="${t.title}">
<meta property="og:description" content="${meta(t.description)}">
<meta property="og:url" content="${page}">
<meta property="og:image" content="${base}${cover}">
<meta property="og:image:width" content="1280">
<meta property="og:image:height" content="640">
<meta property="og:image:alt" content="LumaPair · ${t.headline} ${t.accent}">
<meta name="twitter:card" content="summary_large_image">
<script type="application/ld+json">${JSON.stringify(application).replaceAll('<','\\u003c')}</script>
<link rel="icon" href="${p}media/icon.png">
<script src="${p}locale.js"></script>
<link rel="preload" href="${p}font/onest.woff2" as="font" type="font/woff2" crossorigin>
<link rel="stylesheet" href="${p}style.css">
<script defer src="${p}app.js"></script>
${color?`<link rel="stylesheet" href="${p}color-match.css">
<script defer src="${p}color-match.js"></script>`:''}${modern?`
<link rel="stylesheet" href="${p}sequence.css">
<script defer src="${p}sequence.js"></script>`:''}
</head>
<body>
<a class="skip" href="#main">${t.skip}</a>
<header class="wrap">${brand}<nav>${nav}</nav>
<div class="links"><a href="${repo}" aria-label="GitHub">${icon('github')}<span>GitHub</span></a>
<a class="lang" href="${other}?lang=${russian?'en':'ru'}" lang="${russian?'en':'ru'}" hreflang="${russian?'en':'ru'}" aria-label="${t.language}" title="${t.language}">${icon('lang')}${russian?'EN':'RU'}</a></div>
</header>
<main id="main">
<section class="hero wrap">
<div class="pitch">
<a class="version" href="${repo}/releases/tag/${tag}"><b>${tag}</b>${t.platform} · x64</a>
<h1>${t.headline}<br><em>${t.accent}</em></h1>
<p>${t.sub}</p>
<div class="actions">
<a class="button primary" href="${msi.url}">${icon('windows')}<span>${t.download}<small>${msi.size} ${unit} · ${t.free}</small></span></a>
<a class="button" href="${exe.url}">${icon('download')}<span>${t.standalone}<small>${exe.size} ${unit} · x64</small></span></a>
</div>
${modern?`<div class="download-check">${t.unsigned} <a href="#verify">${t.check}</a></div>`:''}
<div class="meta">${color?`<a href="#color-match">${color.jump}</a><span>·</span>`:''}<a href="${repo}/releases/tag/${tag}">${t.release}</a><span>·</span>${modern?'':`<a href="#verify">${t.check}</a><span>·</span>`}<a href="#guides">${howTo}</a></div>
</div>
<div class="demo" role="group" aria-label="${t.demo}">
<div class="desk" aria-hidden="true">
<div class="monitor"><i></i></div><div class="stand"></div>
<div class="notebook"><div class="lid"><i></i></div><div class="base"></div></div>
</div>
<div class="remote">
<div class="volume">${icon('sun')}<input id="light" type="range" min="0" max="100" value="80" aria-label="${t.light}" aria-describedby="help">
<output for="light" aria-live="off">80%</output></div>
<button id="lid" aria-expanded="true" aria-label="${t.close}" data-open="${t.open}" data-close="${t.close}" aria-controls="light">${icon('hinge')}<span>${t.close}</span></button>
</div>
<div class="hint" id="help"><span>${t.demo}</span> <span>${t.demoHelp}</span></div>${modern?`
<div class="curve-example" hidden><span>${t.source} <b data-input></b></span><span aria-hidden="true">→</span><span>${t.receiver} <b data-output></b></span><a href="guides/sync-two-monitors/">${t.match}</a></div>`:''}
</div>
</section>
<ul class="benefits wrap">${t.benefits.map((s,i)=>`<li>${icon(['offline','privacy','lang','service'][i])}${s}</li>`).join('')}</ul>
${color?colorSection(color):''}
${automation}
<section id="features" class="wrap block">
<div class="kicker">${t.kicker}</div><h2>${t.intro}</h2>
<div class="explore">
<div class="choices">
${t.panels.map(([key,name,detail],idx)=>`<button type="button" data-view="${key}" aria-pressed="${idx===0}" aria-controls="view-${key}">${icon(key)}<span class="full"><strong>${name}</strong>${detail}</span><span class="compact">${t.compact[idx]}</span></button>`).join('\n')}
<p class="caption" aria-live="polite">${t.panels[0][2]}</p>
<a class="more" href="${guide}">${t.guide}${icon('right')}</a>
</div>
<div class="preview">
${t.panels.map(([key,,,alt],idx)=>`<a href="images/${key}.png" id="view-${key}" ${idx?'hidden':''}><img src="images/${key}.png" width="802" height="697" alt="${alt}" loading="lazy"></a>`).join('\n')}
</div>
</div>
</section>
<section id="compatibility"><div class="wrap block columns">
<div><h2>${t.compatHeading}</h2><p>${t.requirements}${color?' '+color.requirements:''}</p>
<ol>${t.steps.map(s=>`<li>${s}</li>`).join('')}</ol></div>
<div class="report"><h3>${t.tested}</h3>
<strong>CSW168F · ${t.panel}</strong><p>${t.testPanel}</p>
<strong>MS27GQ2K-i1 · HDMI</strong><p>${t.testDisplay}</p>
<a class="more" href="${repo}/issues/new?template=compatibility.yml">${t.feedback}${icon('right')}</a>
<small>${t.privacy}</small></div>
</div></section>
<section class="wrap block" id="guides" aria-labelledby="guide-list-title">
<div><div class="kicker">${howTo}</div>
<h2 id="guide-list-title">${russian?'Настройте свои экраны':'Set up your displays'}</h2>
<p>${russian?'Выберите задачу. В каждой инструкции есть пошаговая настройка и способы решить частые проблемы.':'Choose a task for step-by-step instructions and fixes for common issues.'}</p></div>
<ul>${guides.map(({slug, [lang]:entry})=>`<li><a href="guides/${slug}/">${icon('right')}<span>${meta(entry.short)}</span></a></li>`).join('\n')}</ul>
</section>
<section class="wrap block columns" id="faq">
<div><h2>${t.faq}</h2><a class="more" href="${repo}/issues/new/choose">${t.issue}${icon('right')}</a></div>
<div class="questions">
${questions.map(([q,a])=>`<details><summary>${q}</summary><p>${a}</p></details>`).join('\n')}
<details id="verify"><summary>${t.verify}</summary><p>${t.verifyText}</p>
${[msi,exe].map(a=>`<b>${a.name}</b><code>${a.sha}</code>`).join('')}
${source?`<b><a href="${source.url}">${source.name}</a></b><code>${source.sha}</code>`:''}<p><a href="${sums.url}">${t.hashes}</a> · <a href="${repo}/blob/${tag}/SECURITY.md#${russian?'проверка-файлов':'checking-downloads'}">${t.instructions}</a></p></details>
</div>
</section>
</main>
<footer class="wrap">${brand}<span>© 2026 ${russian?'Антон Цуканов':'Anton Tsukanov'} (Mentagra)</span>
<a href="${repo}/blob/${tag}/${russian?'README.ru.md#о-проекте':'README.md#project'}">${t.terms}</a>
<a href="${repo}">GitHub</a><a href="#top" aria-label="${t.top}">${icon('up')}</a></footer>
</body></html>`)
}
buildGuides({save,copy,tag})
const routes = ['', ...guides.map(g=>`guides/${g.slug}/`)]
save('sitemap.xml', `<?xml version="1.0" encoding="UTF-8"?>
<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">
${routes.flatMap(path=>['','ru/'].map(prefix=>`  <url>
    <loc>${base}${prefix}${path}</loc>
    <xhtml:link rel="alternate" hreflang="en" href="${base}${path}" />
    <xhtml:link rel="alternate" hreflang="ru" href="${base}ru/${path}" />
    <xhtml:link rel="alternate" hreflang="x-default" href="${base}${path}" />
  </url>`)).join('\n')}
</urlset>
`)
