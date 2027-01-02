# Validate the downloaded archive without executing or installing its files.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$head = git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE -or !$head -or $env:CI_COMMIT_SHA -cne $head) { throw 'Unexpected checkout.' }
$packages = @(Get-ChildItem -LiteralPath $dist -File -Filter '*.msi')
if ($packages.Count -ne 1 -or $packages[0].Name -cnotmatch '^LumaPair-(.+)-x64\.msi$') {
    throw 'Expected one installer in the downloaded archive.'
}
$exeVersion=$Matches[1]
& (Join-Path $PSScriptRoot 'VerifyArtifacts.ps1') -Dist $dist -Version $exeVersion -Commit $head

# Diagnostic digest for comparing independent builds with the .NET Framework
# compiler. Keep raw SHA-256 mandatory. Ignore only the COFF timestamp and
# the two unique encodings of the module ID, on an in-memory copy.
$image = [IO.File]::ReadAllBytes((Join-Path $dist 'LumaPair.exe'))
$pe = [BitConverter]::ToInt32($image,60)
if ($pe -lt 64 -or [BitConverter]::ToUInt32($image,$pe) -ne 0x4550) { throw 'Invalid PE header.' }
$encoding = [Text.Encoding]::GetEncoding(28591)
$binary = $encoding.GetString($image)
$module = [Reflection.Assembly]::ReflectionOnlyLoad($image).ManifestModule.ModuleVersionId
$id = $encoding.GetString($module.ToByteArray())
$symbol = '<PrivateImplementationDetails>{' + $module.ToString() + '}'
$exact = [StringComparison]::Ordinal
$index = $binary.IndexOf($id,$exact)
$start = $binary.IndexOf($symbol,[StringComparison]::OrdinalIgnoreCase)
if ($index -lt 0 -or $index -ne $binary.LastIndexOf($id,$exact) -or
    $start -lt 0 -or $start -ne $binary.LastIndexOf($symbol,[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Unexpected compiler identifier layout.'
}
[Array]::Clear($image,($pe+8),4)
[Array]::Clear($image,$index,16)
[Array]::Clear($image,($start+$symbol.Length-37),36)
$stream = [IO.MemoryStream]::new($image)
try { $digest = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
finally { $stream.Dispose() }
Write-Host "Normalized EXE SHA-256  $digest"

# These checks run in the receiving checkout after GitLab transfers the files.
. (Join-Path $PSScriptRoot 'Delivery.ps1')
$zip=Join-Path $dist ('LumaPair-'+$exeVersion+'-source.zip')
Confirm-LumaSourceZip $root $head $zip
$tables=Get-LumaTableDigest $packages[0].FullName
Write-Host 'Downloaded ZIP matches a fresh git archive.'
Write-Host "MSI logical tables SHA-256  $tables"
