// Isolated test data only. No command-line paths or network access.
import {strict as assert} from 'node:assert'
import {createHash} from 'node:crypto'
import {existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync} from 'node:fs'
import {tmpdir} from 'node:os'
import {join} from 'node:path'
import {spawnSync} from 'node:child_process'
import {runInNewContext} from 'node:vm'

function fixture(tag) {
  const root = 'https://github.com/Mentagra/LumaPair/releases/'
  const names = ['LumaPair-'+tag.slice(1)+'-x64.msi','LumaPair.exe','SHA256SUMS.txt']
  if(tag==='v2.0.0') names.push('LumaPair-2.0.0-source.zip')
  return {
    tag_name:tag, draft:false, prerelease:false,
    html_url:root+'tag/'+tag, published_at:'2025-01-01T00:00:00Z',
    assets:names.map(name=>{
      const content = Buffer.from('Offline test fixture '+tag+' '+name)
      return {name, state:'uploaded', size:content.length,
        digest:'sha256:'+createHash('sha256').update(content).digest('hex'),
        browser_download_url:root+'download/'+tag+'/'+name}
    })
  }
}

// Minimal event model to exercise the generated buttons and the real JS offline.
// Layout, focus order and actual hardware need separate manual checks.
function element(dataset={}) {
  const listeners = new Map()
  return {
    dataset, hidden:true, style:{setProperty(){}}, classList:{add(){}},
    nextElementSibling:{}, get valueAsNumber(){return Number(this.value)},
    setAttribute(name,value){this[name]=value},
    addEventListener(name,fn){listeners.set(name,fn)},
    click(){listeners.get('click')()}, input(){listeners.get('input')()}, focus(){this.focused=true}
  }
}

function demo(output,page,ru) {
  const rows = Array.from(page.matchAll(/data-action="([^"]+)" data-focus="([012])"/g),
    ([,action,focus])=>element({action,focus}))
  assert.equal(rows.length,10)
  const actions = ru
    ? ['Снять экран №1','Снять экран №2','Сравнить на компьютере','Попробовать на 90 секунд',
       'Снять экран №1','Снять экран №2','Проверить новые цвета','Сохранить изменения','Начать заново','Начать заново']
    : ['Photograph screen №1','Photograph screen №2','Compare on PC','Try for 90 seconds',
       'Photograph screen №1','Photograph screen №2','Check the new colors','Keep changes','Start again','Start again']
  const choices = Array.from(page.matchAll(/data-balance="([^"]+)"/g),([,balance])=>element({balance}))
  const channels = Array.from(page.matchAll(/id="rgb-\d"[^>]+value="(\d+)"/g),([,value])=>Object.assign(element(),{value}))
  const [,manual,camera] = page.match(/data-manual="([^"]+)" data-camera="([^"]+)"/)
  const scene=element(), mode=element({manual,camera}), walk=element(), next=element(), back=element(), target=element()
  const curve=element(), slider=element(), lid=element(), laptop=element(), monitor=element()
  slider.value='50'
  const document = {querySelector:s=>({'.curve-example':curve,'#light':slider,'#lid':lid,'.color-demo':scene})[s]}
  curve.querySelector=s=>({'[data-input]':laptop,'[data-output]':monitor})[s]
  scene.querySelector=s=>({'.demo-mode':mode,'.walk':walk,'.pair-display:last-child .pair-value':target})[s]
  scene.querySelectorAll=s=>({'.pair-mix input':channels,'[data-balance]':choices})[s]
  walk.querySelectorAll=s=>s==='[data-action]'?rows:undefined
  walk.querySelector=s=>({'[data-next]':next,'[data-back]':back})[s]
  for (const script of ['color-match.js','sequence.js'])
    runInNewContext(readFileSync(join(output,script),'utf8'),{document})
  assert(!curve.hidden && !mode.hidden && !walk.hidden)
  for(const [input,expected] of [[0,0],[25,20],[50,60],[75,85],[80,88],[100,100]]) {
    slider.value=String(input)
    slider.input()
    assert.equal(laptop.textContent,input+'%')
    assert.equal(monitor.textContent,expected+'%')
  }
  slider.disabled=true
  lid.click()
  assert.equal(laptop.textContent,'—')
  assert.equal(monitor.textContent,'—')
  const check=step=>{
    assert.deepEqual(rows.filter(row=>!row.hidden),[rows[step]])
    assert.equal(scene.dataset.focus,'1202120000'[step])
    assert.equal(next.textContent,actions[step])
    assert.equal(back.hidden,step!==7)
    assert.equal(target.textContent,step>=4 && step<=8?'130 · 129 · 126':'157 · 136 · 105')
  }
  for(const revert of [true,false]) {
    for(let i=0;i<7;i++) {check(i);next.click()}
    check(7)
    if(revert) {back.click();assert(next.focused);check(9)}
    else {next.click();check(8)}
    next.click()
    check(0)
  }
  mode.click()
  assert(walk.hidden && !scene.dataset.focus)
  assert.equal(mode.textContent,camera)
  channels[1].value='150'
  channels[1].input()
  assert.equal(target.textContent,'157 · 150 · 105')
  mode.click()
  assert(!walk.hidden)
  assert.equal(mode.textContent,manual)
  check(0)
}

const scratch = mkdtempSync(join(tmpdir(),'lumapair-pages-test-'))
try {
  const data = join(scratch,'fixture.json')
  const run = (script,out)=>spawnSync(process.execPath,[join(import.meta.dirname,script),data,out],{encoding:'utf8'})
  for (const tag of ['v1.6.0','v2.0.0']) {
    const out = join(scratch,tag)
    const modern = tag==='v2.0.0'
    writeFileSync(data,JSON.stringify(fixture(tag)))
    for (const script of ['build.mjs','test.mjs']) {
      const result = run(script,out)
      assert.equal(result.status,0,result.stderr)
      if(result.stdout) console.log(tag,result.stdout.trim())
    }
    for(const name of ['sequence.js','sequence.css','media/color-steps.svg'])
      assert.equal(existsSync(join(out,name)),modern,name)
    assert.equal(existsSync(join(out,'media/color-match.svg')),!modern)
    for (const path of ['','ru']) {
      const page = readFileSync(join(out,path,'index.html'),'utf8')
      if (modern) demo(out,page,Boolean(path))
      else {
        assert.doesNotMatch(page,/v2\.0\.0|data-action=|90 (?:seconds|секунд)/)
        assert(page.includes(path?'45 секунд':'45 seconds'))
      }
    }
  }
  const invalid = [
    x=>delete x.published_at, x=>x.published_at='2099-12-31T00:00:00Z',
    x=>x.html_url='https://example.org/', x=>x.tag_name='v02.0.0',
    x=>x.assets.push(x.assets[1]), x=>x.assets[1].digest=x.assets[0].digest,
    x=>x.assets[0].digest='sha256:'+'0'.repeat(64), x=>x.assets[2].state='open',
    x=>x.assets.pop(), x=>x.assets[3].digest=x.assets[2].digest,
    x=>x.assets[3].browser_download_url=x.assets[0].browser_download_url,
    x=>x.assets.push({...x.assets[3],name:'extra.zip'})
  ]
  for (const mutate of invalid) {
    const release = fixture('v2.0.0')
    mutate(release)
    writeFileSync(data,JSON.stringify(release))
    const out = join(scratch,'rejected')
    const result = run('build.mjs',out)
    assert.equal(result.status,1)
    assert.match(result.stderr,/Expected a stable|Invalid release asset/)
    assert(!existsSync(out))
  }
  console.log('Passed both language demos, release isolation and '+invalid.length+' additional invalid releases.')
} finally {
  rmSync(scratch,{recursive:true,force:true})
}
