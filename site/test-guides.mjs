import {strict as assert} from 'node:assert'
import {readFileSync, statSync} from 'node:fs'
import {join} from 'node:path'
import {guides} from './guides.mjs'

const out = process.argv[2]
if (!out) throw Error('Usage: node site/test-guides.mjs OUTPUT')
const root = 'https://mentagra.github.io/LumaPair/'
const titles = new Set()
const descriptions = new Set()
assert.equal(guides.length, 5)
assert.equal(new Set(guides.map(g=>g.slug)).size, guides.length)

for (const lang of ['en','ru']) {
  const prefix = lang === 'ru' ? 'ru/' : ''
  for (const guide of guides) {
    const path = `guides/${guide.slug}/`
    const page = readFileSync(join(out,prefix,path,'index.html'),'utf8')
    const url = root + prefix + path
    assert.equal(page.match(/<h1>.*?<\/h1>/g)?.length, 1, url)
    assert(page.includes(`<html lang="${lang}"`))
    assert(page.includes(`rel="canonical" href="${url}"`))
    assert(page.includes(`hreflang="x-default" href="${root + path}"`))
    assert(!page.includes('undefined') && !page.includes('[object Object]'))
    const json = JSON.parse(page.match(/<script type="application\/ld\+json">(.+?)<\/script>/)[1])
    assert.equal(json['@type'], 'TechArticle')
    assert.equal(json.inLanguage, lang)
    assert.equal(json.url, url)
    assert.equal(json.image, root + prefix + 'images/' + guide.image + '.png')
    assert(page.includes(`<h1>${json.headline}</h1>`))
    titles.add(json.headline)
    descriptions.add(json.description)

    const png = readFileSync(join(out,prefix,'images',guide.image+'.png'))
    assert.deepEqual(png,readFileSync(new URL(`../docs/images/${prefix?'':'en/'}${guide.image}.png`,import.meta.url)))
    assert(page.includes(`width="${png.readUInt32BE(16)}" height="${png.readUInt32BE(20)}"`))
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
assert.equal(titles.size, 10)
assert.equal(descriptions.size, 10)
console.log('Passed 10 bilingual guide pages, metadata, alternate language routes, links and localized screenshots.')
