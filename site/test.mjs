import {strict as assert} from 'node:assert'
import {readFileSync, statSync, mkdtempSync, writeFileSync, rmSync} from 'node:fs'
import {join} from 'node:path'
import {tmpdir} from 'node:os'
import {spawnSync} from 'node:child_process'
import {fileURLToPath} from 'node:url'
import {runInNewContext} from 'node:vm'
import {guidesFor} from './guides.mjs'
const [input, output] = process.argv.slice(2)
const release = JSON.parse(readFileSync(input,'utf8'))
const guides = guidesFor(release.tag_name)
const origin = 'https://mentagra.github.io/LumaPair/'
const sitemap = readFileSync(join(output,'sitemap.xml'),'utf8')
const routes = ['',...guides.map(g=>`guides/${g.slug}/`)]
const mapped = Array.from(sitemap.matchAll(/<loc>([^<]+)<\/loc>/g), m=>m[1])
const urls = routes.flatMap(route=>[origin+route,origin+'ru/'+route])
assert.deepEqual(mapped.toSorted(),urls.toSorted())
assert.equal(sitemap.match(/<xhtml:link /g).length,urls.length*3)
for (const path of ['', 'ru/']) {
  const page = readFileSync(join(output,path,'index.html'),'utf8')
  const lang = path ? 'ru' : 'en'
  for (const {slug} of guides) assert(page.includes(`href="guides/${slug}/"`))
  assert(page.includes(`<html lang="${lang}"`))
  assert(page.includes(`rel="canonical" href="${origin+path}"`))
  assert(page.includes(`content="${origin}media/cover-${lang}.png"`))
  const json = page.match(/<script type="application\/ld\+json">(.+?)<\/script>/)
  assert(json, 'Missing application metadata')
  const app = JSON.parse(json[1])
  assert.equal(app['@type'], 'SoftwareApplication')
  assert.equal(app.name, 'LumaPair')
  assert.equal(app.inLanguage, lang)
  assert.equal(app.url, origin + path)
  assert.equal(app.softwareVersion, release.tag_name.slice(1))
  const notes = `https://github.com/Mentagra/LumaPair/releases/tag/${release.tag_name}`
  assert.equal(app.releaseNotes, notes)
  assert(page.includes(`<a class="version" href="${notes}"><b>${release.tag_name}</b>`))
  const tree = `https://github.com/Mentagra/LumaPair/blob/${release.tag_name}/`
  assert(page.includes(`href="${tree}docs/guide.${lang}.md"`))
  assert(page.includes(`href="${tree}SECURITY.md#${path?'проверка-файлов':'checking-downloads'}"`))
  assert(page.includes(`href="${tree}${path?'README.ru.md#о-проекте':'README.md#project'}"`))
  assert.equal(page.match(/href="#verify"/g)?.length,1)
  if (release.tag_name==='v2.0.0') {
    const notice=path?'EXE и MSI без цифровой подписи.':'The EXE and MSI are unsigned.'
    const pitch=page.match(/<div class="pitch">([\s\S]*?)<div class="demo"/)?.[1]
    assert(pitch?.includes(`class="download-check">${notice} <a href="#verify">`))
    const verification=page.match(/<details id="verify">([\s\S]*?)<\/details>/)?.[1]
    assert(verification?.includes(notice))
    assert(verification.includes(path?'Неизвестный издатель':'Unknown publisher'))
    assert(page.includes(path?'запишите значения RGB отдельно':'record RGB values separately'))
    assert.doesNotMatch(page,/\b(?:digitally signed|are signed|signed by|verify the digital signature|if the signature is missing)\b|(?:если подпись отсутствует|проверьте цифровую подпись|файлы подписаны|подписаны издателем)/i)
    assert.doesNotMatch(page,/v1\.6\.0|LumaPair-1\.6\.0/)
  }
  assert(page.includes(`<a href="${notes}">${path ? 'Что нового' : 'Release notes'}</a>`))
  const [major,minor] = app.softwareVersion.split('.').map(Number)
  const hasAutomation = major > 1 || (major === 1 && minor >= 5)
  const hasColors = major > 1 || (major === 1 && minor >= 6)
  assert.equal(page.includes('id="color-match"'),hasColors)
  assert.equal(page.includes('color-match.js'),hasColors)
  assert.equal(page.includes('href="guides/color-match/"'),hasColors)
  assert.equal(page.includes('1.5.0</div>'),hasAutomation && !hasColors)
  if(hasColors) {
    assert(app.featureList.includes('Color Match'))
    assert.match(app.description,/RGB/)
    assert.equal((page.match(/id="rgb-\d"/g)||[]).length,3)
    assert.equal((page.match(/data-balance="/g)||[]).length,2)
    for(const phrase of ['ICC','HTTP','DDC/CI',major>=2?'90':'45','20',path?'Пипетка':'Eyedropper'])
      assert(page.includes(phrase),phrase)
    for(const element of ['sequence.js','sequence.css','class="curve-example"','data-next','data-back'])
      assert.equal(page.includes(element),major>=2,element)
    if (major>=2) {
      assert.doesNotMatch(page,/45 (?:seconds|секунд)|gitlab\.|-rc\./i)
      for (const phrase of path
        ? ['Сравнить на компьютере','Попробовать на 90 секунд','Проверить новые цвета','Сохранить изменения','Подобрать яркость','HTTP не зашифрован','Фото остаются на телефоне']
        : ['Compare on PC','Try for 90 seconds','Check the new colors','Keep changes','Match brightness','HTTP is unencrypted','Photos stay on the phone'])
        assert(page.includes(phrase),phrase)
    }
  }
  assert.equal(page.includes('id="automation"'), hasAutomation)
  assert.equal(page.includes('src="images/automation.png"'), hasAutomation)
  assert.equal(page.includes(path ? 'Вернуть автояркость' : 'Resume automatic brightness'), hasAutomation)
  if (hasAutomation) {
    const panel = page.match(/<section [^>]*id="automation"[^>]*>([\s\S]*?)<\/section>/)[1]
    assert(panel.includes(path ? 'Режимы → Автоматизация' : 'Presets → Automation'))
    assert(panel.includes(`href="${notes}"`))
    const image = readFileSync(join(output,path,'images/automation.png'))
    assert.deepEqual(image,readFileSync(new URL(`../docs/images/${path?'':'en/'}automation.png`,import.meta.url)))
    assert.equal(image.readUInt32BE(16),802)
    assert.equal(image.readUInt32BE(20),697)
  }
  assert.equal(app.screenshot, origin + path + 'images/screens.png')
  assert.equal(app.image, origin + 'media/cover-' + lang + '.png')
  assert.equal(app.isAccessibleForFree, true)
  assert.equal(app.offers.price, '0')
  assert.deepEqual(app.downloadUrl.toSorted(), release.assets
    .filter(a => /\.(msi|exe)$/i.test(a.name)).map(a => a.browser_download_url).toSorted())
  assert(!page.includes('undefined'))
  for (const [,target] of page.matchAll(/(?:href|src)="([^"]+)"/g)) {
    const url = new URL(target,origin+path)
    if (url.hostname === 'github.com') {
      assert(url.href.startsWith('https://github.com/Mentagra/LumaPair'))
      continue
    }
    assert(url.href.startsWith(origin))
    const filename = url.pathname.slice('/LumaPair/'.length) + (url.pathname.endsWith('/')?'index.html':'')
    const file = join(output,filename)
    assert(statSync(file).isFile(),file)
    if (url.hash) assert(readFileSync(file,'utf8').includes(`id="${url.hash.slice(1)}"`))
  }
  for (const asset of release.assets.filter(a=>/\.(msi|exe|txt|zip)$/i.test(a.name))) {
    assert(page.includes(asset.browser_download_url))
    if (!asset.name.endsWith('.txt')) assert(page.includes(asset.digest.slice(7)))
  }
  const cover = readFileSync(join(output,`media/cover-${lang}.png`))
  assert.equal(cover.readUInt32BE(16),1280)
  assert.equal(cover.readUInt32BE(20),640)
  assert(cover.length < 1_000_000)
}

const script = readFileSync(join(output,'locale.js'),'utf8')
for (const route of routes.slice(1)) {
  const article = readFileSync(join(output,route,'index.html'),'utf8')
  const ru = article.match(/data-ru="([^"]+)"/)[1]
  const url = origin+route+'?demo=1#help'
  let result
  runInNewContext(script,{URL,navigator:{language:'ru-RU'},location:{href:url,replace:target=>{result=target.href}},
    document:{documentElement:{lang:'en',dataset:{ru}}},localStorage:{getItem(){return null}}})
  assert.equal(result,origin+'ru/'+route+'?demo=1#help')
}
for (const [path,lang,choice,expected] of [
  ['','ru-RU',null,'ru/'],['','en-GB',null,''],['','es-ES',null,''],
  ['','ru','en',''],['','en','ru','ru/'],['?lang=en','ru','ru',''],
  ['ru/','en','en','ru/'],['#faq','ru',null,'ru/#faq'],['','ru','blocked','ru/']
]) {
  let result = origin+path
  const replace = url => {result=url.href}
  runInNewContext(script,{URL,navigator:{language:lang},location:{href:result,replace},
    document:{documentElement:{lang:path.startsWith('ru/')?'ru':'en'}},
    localStorage:{getItem(){if(choice==='blocked') throw Error(); return choice},setItem(){}},
    history:{replaceState:(_,title,url)=>replace(url)}})
  assert.equal(result,origin+expected)
}
const temp = mkdtempSync(join(tmpdir(),'lumapair-site-'))
try {
  for (const change of [x=>x.draft=true,x=>x.prerelease=true,x=>x.tag_name='v1.2.3-rc',
        x=>x.assets=[],x=>x.assets.find(a=>a.name==='LumaPair.exe').browser_download_url='https://example.org/',
        x=>x.assets.find(a=>a.name==='LumaPair.exe').digest='bad']) {
    const data = structuredClone(release)
    change(data)
    const file = join(temp,'invalid.json')
    writeFileSync(file,JSON.stringify(data))
    const test = spawnSync(process.execPath,[fileURLToPath(new URL('./build.mjs',import.meta.url)),file,temp])
    assert.equal(test.status,1)
    assert.match(String(test.stderr),/Expected a stable|Invalid release asset/)
  }
} finally { rmSync(temp,{recursive:true,force:true}) }
const guideChecks = spawnSync(process.execPath,[fileURLToPath(new URL('./test-guides.mjs',import.meta.url)),output,release.tag_name],{encoding:'utf8'})
assert.equal(guideChecks.status,0,guideChecks.stderr)
console.log(guideChecks.stdout.trim())
console.log(`Passed sitemap, page links, release notes, feature availability, hashes, images, ${9+guides.length} locale scenarios and 6 invalid releases.`)
