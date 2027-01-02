# Exercise the exact staging and approval path without HTTP or msiexec.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Msi,[Parameter(Mandatory)][string]$Exe)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. (Join-Path $root 'ci\LabPlan.ps1')
. (Join-Path $root 'ci\LabDatabase.ps1')
. (Join-Path $root 'ci\LabInputs.ps1')
function Assert-InputRejected([scriptblock]$Action,[string]$Message) {
    try { & $Action } catch {
        if ($_.Exception.Message -like $Message) { return }
        throw
    }
    throw "Expected error $Message"
}
$exePath=(Get-Item -LiteralPath $Exe).FullName
$msiPath=(Get-Item -LiteralPath $Msi).FullName
$v=[IO.Path]::GetFileName($msiPath) -creplace '^LumaPair-(.+)-x64\.msi$','$1'
$mh=(Get-FileHash -LiteralPath $msiPath).Hash
$eh=(Get-FileHash -LiteralPath $exePath).Hash
$bad='Lab input did not match its separately approved SHA-256.'
foreach ($url in 'http://gitlab.com/x','https://gitlab.com.bad.invalid/x','https://gitlab.com@bad.invalid/x',
    'https://storage.googleapis.com:444/x','file:///c:/tmp','/relative','https://bad.invalid/x') {
    if (Test-LumaLabRedirect $url) { throw 'Invalid artifact redirect accepted.' }
}
if (!(Test-LumaLabRedirect 'https://storage.googleapis.com/bucket/artifact?example=1')) {
    throw 'Expected an HTTPS redirect to object storage.'
}
$dir=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $dir) { throw 'Expected a fresh staging directory.' }
$origin='https://gitlab.com/api/v4/projects/example-project/jobs/42/artifacts/dist/'
$read={
    param($url,$path)
    if ($url -ceq ($origin+'LumaPair.exe')) { [IO.File]::Copy($exePath,$path,$false) }
    elseif ($url -ceq ($origin+"LumaPair-$v-x64.msi")) { [IO.File]::Copy($msiPath,$path,$false) }
    else { throw 'Unexpected request.' }
}
$stagedExe=Join-Path $dir 'LumaPair.exe'
$stagedMsi=Join-Path $dir "LumaPair-$v-x64.msi"
Assert-InputRejected { New-LumaLabInput $dir '../42' $v $mh $eh $read } 'Invalid input manifest.'
Assert-InputRejected { New-LumaLabInput $dir 42 '../2.0.0' $mh $eh $read } 'Invalid input manifest.'
Assert-InputRejected { New-LumaLabInput $dir 42 $v $mh $mh $read } 'Invalid input manifest.'
try {
    New-LumaLabInput $dir 42 $v $mh $eh $read
    $p=Get-LumaPackage $dir $mh $eh
    Assert-LumaLabCandidate $p.Product $p.Version
    if ($p.Binary -cne $eh) { throw 'Unexpected portable digest.' }
    Assert-InputRejected { Get-LumaPackage $dir $eh $mh } $bad
    [IO.File]::AppendAllText($stagedExe,'X')
    if ((Get-Item -LiteralPath $stagedExe).VersionInfo.FileVersion -ne $p.Version.ToString()) {
        throw 'Expected identical version metadata on the changed binary.'
    }
    Assert-InputRejected { Get-LumaPackage $dir $mh $eh } $bad
    $wrongHash=(Get-FileHash -LiteralPath $stagedExe).Hash
    Assert-InputRejected { Get-LumaPackage $dir $mh $wrongHash } 'Unexpected installer cabinet layout.'
    $bytes=[IO.File]::ReadAllBytes($exePath)
    $bytes[-1]=$bytes[-1] -bxor 1
    [IO.File]::WriteAllBytes($stagedExe,$bytes)
    $wrongHash=(Get-FileHash -LiteralPath $stagedExe).Hash
    Assert-InputRejected { Get-LumaPackage $dir $mh $wrongHash } 'Installer payload differs from the portable executable.'
} finally {
    foreach ($path in $stagedMsi,$stagedExe,$dir) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
}
Write-Host 'Installer staging offline: exact project paths and independent MSI and EXE pins passed. No download or installation.'
