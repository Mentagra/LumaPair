import {strict as assert} from 'node:assert'
import {createHash} from 'node:crypto'
import {requireApproval} from './approved-release.mjs'

const root='https://github.com/Mentagra/LumaPair/releases/'
const tag='v2.0.0', main='1'.repeat(40), commit='2'.repeat(40)
const env={GITHUB_REPOSITORY:'Mentagra/LumaPair',GITHUB_EVENT_NAME:'workflow_dispatch',
  GITHUB_REF:'refs/heads/main',GITHUB_SHA:main,APPROVED_TAG:tag,APPROVED_COMMIT:commit}
const assets=Object.entries({MSI:'LumaPair-2.0.0-x64.msi',EXE:'LumaPair.exe',
  MANIFEST:'SHA256SUMS.txt',SOURCE:'LumaPair-2.0.0-source.zip'}).map(([key,name])=>{
    const hex=createHash('sha256').update('fixture '+name).digest('hex')
    env['APPROVED_'+key]=hex.toUpperCase()
    return {name,size:32,digest:'sha256:'+hex,state:'uploaded',browser_download_url:root+'download/'+tag+'/'+name}
  })
const release={assets,tag_name:tag,html_url:root+'tag/'+tag,draft:false,prerelease:false,
  published_at:'2025-01-01T00:00:00Z'}
requireApproval(release,env,main,commit)
let count=0
function deny(r,e,m,c) {
  assert.throws(()=>requireApproval(r,e,m,c),/Unapproved|does not match/)
  count++
}
for(const change of [{GITHUB_EVENT_NAME:'push'},{GITHUB_EVENT_NAME:'release'},{GITHUB_EVENT_NAME:'pull_request'},
  {GITHUB_REF:'refs/heads/test'},{GITHUB_REPOSITORY:'owner/fork'},{APPROVED_TAG:'v1.6.0'},
  {APPROVED_COMMIT:main},{APPROVED_SOURCE:''},{APPROVED_EXE:'a'.repeat(64)}])
  deny(release,{...env,...change},main,commit)
deny(release,env,commit,commit)
deny(release,env,main,main)
for(const change of [{draft:true},{prerelease:true},{tag_name:'v2.0.1'},{assets:assets.slice(0,3)},
  {assets:[...assets,assets[0]]},{html_url:'https://example.org/'},{published_at:'invalid'}])
  deny({...release,...change},env,main,commit)
for(let i=0;i<assets.length;i++) {
  for(const change of [{size:0},{browser_download_url:'https://example.org/'},
    {state:'open'},{digest:assets[(i+1)%assets.length].digest}]) {
    const bad=structuredClone(release)
    Object.assign(bad.assets[i],change)
    deny(bad,env,main,commit)
  }
}
assert.equal(count,34)
console.log('Pages approval passed one accepted bundle and '+count+' rejection cases.')
