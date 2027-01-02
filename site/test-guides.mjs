import {strict as assert} from 'node:assert'
import {readFileSync, statSync} from 'node:fs'
import {join} from 'node:path'
import {guidesFor} from './guides.mjs'

const out = process.argv[2]
if (!out) throw Error('Usage: node site/test-guides.mjs OUTPUT')
const root = 'https://mentagra.github.io/LumaPair/'
const titles = new Set()
const descriptions = new Set()
const tag = process.argv[3] || readFileSync(join(out,'index.html'),'utf8').match(/releases\/tag\/(v\d+\.\d+\.\d+)/)[1]
const guides = guidesFor(tag)
assert.equal(guidesFor('v1.5.0').length,5)
assert.equal(guidesFor('v1.6.0').length,6)
assert.equal(new Set(guides.map(g=>g.slug)).size, guides.length)

for (const lang of ['en','ru']) {
  const prefix = lang === 'ru' ? 'ru/' : ''
  for (const guide of guides) {
    const path = `guides/${guide.slug}/`
    const page = readFileSync(join(out,prefix,path,'index.html'),'utf8')
    const url = root + prefix + path
    assert.equal(page.match(/<h1>.*?<\/h1>/g)?.length, 1, url)
    assert(page.includes(`<html lang="${lang}"`))
    assert(page.includes(`href="https://github.com/Mentagra/LumaPair/releases/tag/${tag}"><b>${tag}</b>`))
    assert(page.includes(`href="https://github.com/Mentagra/LumaPair/blob/${tag}/docs/guide.${lang}.md"`))
    assert(!page.includes(`href="../${guide.slug}/"`),'A guide links to itself in related guides')
    if (tag==='v2.0.0') assert.doesNotMatch(page,/seven seconds|семь секунд|v1\.6\.0|45 (?:seconds|секунд)|gitlab\.|-rc\./i)
    assert(page.includes(`rel="canonical" href="${url}"`))
    assert(page.includes(`hreflang="x-default" href="${root + path}"`))
    assert(!page.includes('undefined') && !page.includes('[object Object]'))
    const json = JSON.parse(page.match(/<script type="application\/ld\+json">(.+?)<\/script>/)[1])
    assert.equal(json['@type'], 'TechArticle')
    assert.equal(json.inLanguage, lang)
    assert.equal(json.url, url)
    assert.equal(json.image, root + (guide.illustration ? 'media/cover-'+lang+'.png' : prefix+'images/'+guide.image+'.png'))
    assert(page.includes(`<h1>${json.headline}</h1>`))
    titles.add(json.headline)
    descriptions.add(json.description)

    if(guide.illustration) {
      const svg = readFileSync(join(out,guide.illustration),'utf8')
      assert.equal(svg,readFileSync(new URL(guide.illustration,import.meta.url),'utf8'))
      assert(svg.includes('#ff1060') && svg.includes('#00f5d0') && svg.includes('#808080'))
      assert(page.includes(svg.match(/width="\d+" height="\d+"/)[0]))
      assert(page.includes('href="../../#color-match"'))
      const modern = Number(tag.slice(1).split('.')[0]) >= 2
      assert.equal(guide.illustration,modern?'media/color-steps.svg':'media/color-match.svg')
      for (const term of ['ICC','HTTP','RGB','HEX','QR',modern?'90':'45','20']) assert(page.includes(term),term)
      if (modern) {
        assert.doesNotMatch(page,/45 (?:seconds|секунд)|gitlab\.|-rc\./i)
        assert(page.includes(prefix?'Одна рамка на каждый снимок':'Take one photo per numbered frame'))
      }
    } else {
      const png = readFileSync(join(out,prefix,'images',guide.image+'.png'))
      assert.deepEqual(png,readFileSync(new URL(`../docs/images/${prefix?'':'en/'}${guide.image}.png`,import.meta.url)))
      assert(page.includes(`width="${png.readUInt32BE(16)}" height="${png.readUInt32BE(20)}"`))
    }
    for (const [language,route] of [['en',root + path], ['ru',root + 'ru/' + path]]) {
      assert(page.includes(`hreflang="${language}" href="${route}"`))
      const value = page.match(new RegExp(`data-${language}="([^"]+)"`))[1]
      assert.equal(new URL(value,url).href, route)
      if (lang !== language) assert(page.includes(`href="${value}?lang=${language}"`))
    }
    for (const other of guides.filter(other=>other!==guide))
      assert(page.includes(`href="../${other.slug}/"`))
    for (const [,link] of page.matchAll(/(?:href|src)="([^"]+)"/g)) {
      const dest = new URL(link,url)
      if (dest.origin==='https://github.com' && /^\/Mentagra\/LumaPair(?:\/|$)/.test(dest.pathname)) continue
      if (guide.slug==='ddc-ci' && dest.origin==='https://downloads.dell.com' && dest.pathname.endsWith('.pdf')) continue
      assert(dest.href.startsWith(root),link)
      const target = join(out,dest.pathname.slice('/LumaPair/'.length),dest.pathname.endsWith('/')?'index.html':'')
      assert(statSync(target).isFile(),target)
      if (dest.hash) assert(readFileSync(target,'utf8').includes(`id="${dest.hash.slice(1)}"`))
    }
  }
}
assert.equal(titles.size, guides.length*2)
assert.equal(descriptions.size, guides.length*2)
console.log(`Passed ${guides.length*2} bilingual guide pages, metadata, alternate language routes, links and images.`)
