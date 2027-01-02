# Windows PowerShell 5.1. Prepare all builds, publish only a verified GitLab.com tag.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $root 'tests\PublisherTests.ps1')
$dist = Join-Path $root 'dist'
$exe = Get-Item -LiteralPath (Join-Path $dist 'LumaPair.exe')
$info = $exe.VersionInfo
$version = '{0}.{1}.{2}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart
if ($info.ProductName -cne 'LumaPair' -or $info.FileVersion -cne "$version.$($info.FilePrivatePart)") {
    throw 'Expected a versioned LumaPair executable.'
}
$prerelease = $info.ProductVersion -cmatch ('^' + [regex]::Escape($version) + '-(?:preview|rc)\.[1-9][0-9]*$')
if ($prerelease) {
    if ($env:CI_COMMIT_TAG) { throw 'A prerelease cannot be published as a stable release.' }
    $version = $info.ProductVersion
} elseif ($info.ProductVersion -cne $version -and ($info.FileMajorPart -ge 2 -or $info.ProductVersion -cne $info.FileVersion)) {
    throw 'Unexpected product version. Cannot determine the release channel.'
}
$msi = Get-Item -LiteralPath (Join-Path $dist "LumaPair-$version-x64.msi")
if ($msi.Length -eq 0) { throw 'Installer is empty.' }

$commit = git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0 -or $commit -cne $env:CI_COMMIT_SHA) {
    throw 'The checkout differs from the pipeline commit.'
}
$tag = $env:CI_COMMIT_TAG
if ($tag) {
    if ($tag -cne "v$version" -or $env:CI_COMMIT_REF_NAME -cne $tag -or
        $env:CI_COMMIT_BRANCH -or $env:CI_PIPELINE_SOURCE -eq 'merge_request_event') {
        throw "Expected a tag pipeline for v$version matching the executable."
    }
    $tagCommit = git -C $root rev-parse --verify "refs/tags/$tag^{commit}"
    if ($LASTEXITCODE -ne 0 -or $tagCommit -cne $commit) { throw 'Tag does not point to the checkout.' }
}

# Archive the verified commit, never the working directory or runner credentials.
$zip = Join-Path $dist "LumaPair-$version-source.zip"
git -C $root archive --format=zip --prefix=LumaPair/ "--output=$zip" $commit -- .
if ($LASTEXITCODE -ne 0) { throw 'Source archive failed.' }
$files = @($msi, $exe, (Get-Item -LiteralPath $zip))
$sums = foreach ($file in $files) {
    $hash = Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName
    '{0}  {1}' -f $hash.Hash, $file.Name
}
$manifest = Join-Path $dist 'SHA256SUMS.txt'
[IO.File]::WriteAllLines($manifest, [string[]]$sums, [Text.Encoding]::ASCII)
& (Join-Path $PSScriptRoot 'VerifyArtifacts.ps1') -Dist $dist -Version $version -Commit $commit
& (Join-Path $root 'tests\ArtifactTests.ps1') -Dist $dist -Version $version -Commit $commit
if (!$tag) { return }

# An internal build may be unsigned. Publishing a tag requires both checks
# on the exact packaged bytes, before using any publication endpoint.
. (Join-Path $PSScriptRoot 'Publisher.ps1')
Assert-LumaSignedPair $exe.FullName $msi.FullName $env:LUMAPAIR_SIGNER_DER_SHA256 $env:LUMAPAIR_SIGNER_SUBJECT $env:LUMAPAIR_VERIFY_SDK

if ($env:GITLAB_CI -cne 'true' -or $env:CI_PROJECT_PATH -ine 'example.invalid/lumapair' -or
    $env:CI_API_V4_URL -cne 'https://gitlab.com/api/v4' -or
    $env:CI_PROJECT_ID -cnotmatch '\A[1-9][0-9]*\z' -or [string]::IsNullOrWhiteSpace($env:CI_JOB_TOKEN)) {
    throw 'Missing or unexpected GitLab.com job context.'
}
$project = "$env:CI_API_V4_URL/projects/$env:CI_PROJECT_ID"
$package = "$project/packages/generic/lumapair/$version"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Invoke-LumaPairApi([string]$Uri, [hashtable]$Options) {
    # Do not forward credentials to redirects or echo request headers and response bodies.
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri $Uri -TimeoutSec 120 -MaximumRedirection 0 -Headers @{'JOB-TOKEN' = $env:CI_JOB_TOKEN} @Options
    } catch [Net.WebException] {
        $status = 0
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        if ($Options.Method -eq 'Get' -and $status -eq 404) { return }
        throw "GitLab $($Options.Method) failed (HTTP $status)."
    } catch {
        throw "GitLab $($Options.Method) failed."
    }
    if ($Options.Method -eq 'Get' -and $response.StatusCode -eq 200) {
        return ($response.Content | ConvertFrom-Json)
    }
    if ($response.StatusCode -ne 201) { throw "Unexpected GitLab status $($response.StatusCode)." }
}

$existing = Invoke-LumaPairApi "$project/releases/$tag" @{ Method = 'Get' }
if ($existing) {
    if ($existing.commit.id -cne $commit) { throw 'Existing release belongs to a different commit.' }
    Write-Host "Release $tag already exists. Keeping its published files."
    return
}

$files += Get-Item -LiteralPath $manifest
$links = foreach ($file in $files) {
    $url = "$package/$($file.Name)"
    Invoke-LumaPairApi $url @{ Method = 'Put'; InFile = $file.FullName; ContentType = 'application/octet-stream' }
    @{ name = $file.Name; url = $url; link_type = 'package'; direct_asset_path = "/$($file.Name)" }
}
$notes = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'),[Text.Encoding]::UTF8) -split '(?m)^## '
$section = $notes | Where-Object { $_.StartsWith("[$version](") } | Select-Object -First 1
$description = "Windows x64. Installer, portable executable, source code and SHA-256 checksums for $commit."
if ($section) { $description = ($section -split "\n",2)[1].Trim() + "`n`n" + $description }
$body = @{
    tag_name = $tag
    name = "LumaPair $version"
    description = $description
    assets = @{ links = $links }
} | ConvertTo-Json -Depth 6 -Compress
Invoke-LumaPairApi "$project/releases" @{ Method = 'Post'; ContentType = 'application/json; charset=utf-8'; Body = [Text.Encoding]::UTF8.GetBytes($body) }
Write-Host "Published LumaPair $version."
