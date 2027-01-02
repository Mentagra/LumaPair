// Deploy only the exact public bundle independently accepted by the maintainer.
// No GitHub token is required. Never download or execute release code here.
import {readFileSync} from 'node:fs'
import {pathToFileURL} from 'node:url'

const repo = 'Mentagra/LumaPair'
const tag = 'v2.0.0'
const root = 'https://github.com/'+repo+'/releases/'
const names = {
  MSI:'LumaPair-2.0.0-x64.msi', EXE:'LumaPair.exe',
  SOURCE:'LumaPair-2.0.0-source.zip', MANIFEST:'SHA256SUMS.txt'
}

export function requireApproval(release, env, mainCommit, tagCommit) {
  if (env.GITHUB_REPOSITORY!==repo || env.GITHUB_EVENT_NAME!=='workflow_dispatch' ||
      env.GITHUB_REF!=='refs/heads/main' || !/^[0-9a-f]{40}$/.test(mainCommit) ||
      env.GITHUB_SHA!==mainCommit || !/^[0-9a-f]{40}$/.test(tagCommit) ||
      env.APPROVED_COMMIT!==tagCommit || env.APPROVED_TAG!==tag)
    throw Error('Unapproved repository, trigger, branch or revision')
  if (release.tag_name!==tag || release.html_url!==root+'tag/'+tag ||
      release.draft!==false || release.prerelease!==false ||
      typeof release.published_at!=='string' || !(Date.parse(release.published_at)<=Date.now()) ||
      !Array.isArray(release.assets) || release.assets.length!==4)
    throw Error('The latest public release does not match the approval')
  const seen = new Set()
  for (const [key,name] of Object.entries(names)) {
    const matches = release.assets.filter(a=>a?.name===name)
    const a=matches[0], sha=env['APPROVED_'+key]
    if (typeof sha!=='string' || !/^[0-9a-f]{64}$/i.test(sha) || /^(.)\1+$/i.test(sha) ||
        seen.has(sha.toLowerCase()) || matches.length!==1 || a.state!=='uploaded' ||
        !Number.isSafeInteger(a.size) || a.size<1 || a.digest!=='sha256:'+sha.toLowerCase() ||
        a.browser_download_url!==root+'download/'+tag+'/'+name)
      throw Error('Unapproved release asset '+name)
    seen.add(sha.toLowerCase())
  }
}

if (process.argv[1] && import.meta.url===pathToFileURL(process.argv[1]).href) {
  const [file,mainCommit,tagCommit]=process.argv.slice(2)
  requireApproval(JSON.parse(readFileSync(file,'utf8')),process.env,mainCommit,tagCommit)
  console.log('Approved tag, revisions and four asset digests match.')
}
