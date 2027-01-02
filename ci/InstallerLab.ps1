# Run only on a fresh, disposable GitLab-hosted Windows VM. Never in Build.ps1.
[CmdletBinding()]
param(
    [switch]$DisposableRunner,
    [Parameter(Mandatory)][string]$Baseline,
    [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$BaselineHash,
    [Parameter(Mandatory)][string]$CandidateHash,
    [Parameter(Mandatory)][string]$BaselineExeHash,
    [Parameter(Mandatory)][string]$CandidateExeHash,
    [switch]$FetchApprovedJobs
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'ServiceGuard.ps1')
. (Join-Path $PSScriptRoot 'LabPlan.ps1')
. (Join-Path $PSScriptRoot 'LabDatabase.ps1')
. (Join-Path $PSScriptRoot 'LabInputs.ps1')
$principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
$admin=$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
Assert-LumaServiceHost $DisposableRunner.IsPresent $env:CI_RUNNER_TAGS $env:GITLAB_CI $env:CI_SERVER_HOST $env:CI_PROJECT_PATH ([Environment]::UserInteractive) $admin
if ($env:CI_PROJECT_ID -cne 'example-project' -or $env:CI_RUNNER_ID -notmatch '^[1-9][0-9]*$' -or
    $env:CI_RUNNER_ID -eq 'example-runner' -or ![Environment]::Is64BitProcess -or
    $env:CI_PIPELINE_SOURCE -ne 'web' -or $env:CI_COMMIT_TAG -or
    $env:CI_COMMIT_BRANCH -cne 'lab/installer-acceptance' -or
    $env:CI_DEBUG_TRACE -eq 'true' -or $env:CI_DEBUG_SERVICES -eq 'true') {
    throw 'Expected an explicitly started private lab on a separate Windows VM.'
}
$binary=Join-Path $env:ProgramFiles 'LumaPair\LumaPair.exe'
$shortcut=Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'LumaPair.lnk'
$startup='HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Run'
$agent='"'+$binary+'" --tray'
$profile='HKEY_CURRENT_USER\Software\LumaPair'
$userRun='HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run'
$marker='HKEY_LOCAL_MACHINE\Software\LumaPair'
$values=@(Get-LumaLabValues $profile $userRun $agent)
function Confirm-LumaRegistryValue([string]$Path,[string]$Name,[string]$Expected,[string]$Kind) {
    $hive,$subkey=$Path -split '\\',2
    $base=switch ($hive) {
        'HKEY_CURRENT_USER' { [Microsoft.Win32.Registry]::CurrentUser }
        'HKEY_LOCAL_MACHINE' { [Microsoft.Win32.Registry]::LocalMachine }
        default { throw 'Unexpected registry hive.' }
    }
    $key=$base.OpenSubKey($subkey)
    if (!$key) { throw 'Missing registry key.' }
    try {
        $actual=$key.GetValue($Name,$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        if (!(Test-LumaLabValue $Expected $Kind $actual $key.GetValueKind($Name))) {
            throw 'Registry value or type changed.'
        }
    } finally { $key.Dispose() }
}
function Confirm-LumaProfile {
    foreach ($entry in $values) {
        Confirm-LumaRegistryValue @entry
    }
}
function Confirm-LumaRegistration([string]$Installed) {
    $engine=New-Object -ComObject WindowsInstaller.Installer
    try {
        foreach ($code in $old.Product,$new.Product) {
            $expected=if ($code -eq $Installed) { 5 } else { -1 }
            if ($engine.ProductState($code) -ne $expected) { throw 'Unexpected product registration.' }
        }
    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($engine) }
}
function Confirm-LumaAbsent {
    Confirm-LumaRegistration ''
    if ((Test-Path -LiteralPath (Split-Path $binary)) -or (Test-Path -LiteralPath $shortcut) -or
        (Get-Process -Name LumaPair -ErrorAction SilentlyContinue) -or
        (Get-Service -Name LumaPair -ErrorAction SilentlyContinue) -or
        $null -ne [Microsoft.Win32.Registry]::GetValue($startup,'LumaPairAgent',$null) -or
        (Test-Path -LiteralPath 'HKLM:\Software\LumaPair')) { throw 'VM is not clean.' }
}
function Confirm-LumaInstalled($Package,[int]$Enabled) {
    Confirm-LumaRegistration $Package.Product
    Test-LumaLabHash $binary $Package.Binary
    Assert-LumaLabShortcut $shortcut $binary
    $service=Get-CimInstance -ClassName Win32_Service -Filter "Name='LumaPair'"
    if ($Enabled) {
        Confirm-LumaRegistryValue $startup 'LumaPairAgent' $agent 'String'
        Confirm-LumaRegistryValue $marker 'ServiceMode' '1' 'DWord'
        if (!$service -or $service.State -ne 'Running' -or
            $service.StartMode -ne 'Auto' -or $service.StartName -ine 'NT AUTHORITY\LocalService' -or
            $service.PathName -ine ('"'+$binary+'" --service')) { throw 'Service configuration mismatch.' }
        Restart-Service -Name LumaPair
        $service=Get-CimInstance -ClassName Win32_Service -Filter "Name='LumaPair'"
        if (!$service -or $service.State -ne 'Running' -or $service.ProcessId -le 0) { throw 'Service restart failed.' }
    } elseif ($service -or $null -ne [Microsoft.Win32.Registry]::GetValue($startup,'LumaPairAgent',$null) -or
        $null -ne [Microsoft.Win32.Registry]::GetValue($marker,'ServiceMode',$null)) { throw 'Unexpected service or machine startup.' }
    $procs=@(Get-Process -Name LumaPair -ErrorAction SilentlyContinue)
    if ($procs.Count -ne $Enabled -or ($Enabled -and $procs[0].Id -ne $service.ProcessId)) {
        throw 'Unexpected agent or service process.'
    }
    Confirm-LumaProfile
}
function Invoke-LumaLabMsi([string]$Action,[string]$File,[string]$Choice='keep',[switch]$Fault) {
    $trace=Join-Path $sandbox ([guid]::NewGuid().ToString('N')+'.log')
    $flags=$Action+' "'+$File+'" /qn /norestart /L*v "'+$trace+'"'
    if ($Choice -ne 'keep') { $flags+=' INSTALLSERVICE='+$Choice }
    $p=Start-Process -FilePath "$env:SystemRoot\System32\msiexec.exe" -WindowStyle Hidden -ArgumentList $flags -PassThru
    try {
        if (!$p.WaitForExit(180000)) { throw 'Installer timed out. Discard the VM.' }
        if ($Fault) {
            if ($p.ExitCode -ne 1603 -or !(Test-LumaRollbackTrace (Get-Content -LiteralPath $trace) $old.Product)) {
                throw 'Expected the injected failure during major upgrade.'
            }
        } elseif ($p.ExitCode -ne 0) { throw "Unexpected Windows Installer exit $($p.ExitCode)." }
    } finally { $p.Dispose() }
}
if ($FetchApprovedJobs) {
    if ($env:BASELINE_JOB -eq $env:CANDIDATE_JOB) { throw 'Expected two distinct jobs.' }
    New-LumaLabInput $Baseline $env:BASELINE_JOB $env:BASELINE_VERSION $BaselineHash $BaselineExeHash
    New-LumaLabInput $Candidate $env:CANDIDATE_JOB $env:CANDIDATE_VERSION $CandidateHash $CandidateExeHash
    Write-Host "Verified MSI and EXE pins for jobs $env:BASELINE_JOB and $env:CANDIDATE_JOB."
}
$old=Get-LumaPackage $Baseline $BaselineHash $BaselineExeHash
$new=Get-LumaPackage $Candidate $CandidateHash $CandidateExeHash
Assert-LumaLabCandidate $new.Product $new.Version
if ($old.Product -eq $new.Product -or $old.Version -ge $new.Version -or $old.Version -lt [version]'1.6.0' -or
    $new.Version.Major -ne 2 -or $old.Binary -eq $new.Binary) { throw 'Invalid upgrade pair.' }
Confirm-LumaAbsent
if ((Test-Path -LiteralPath 'HKCU:\Software\LumaPair') -or
    $null -ne [Microsoft.Win32.Registry]::GetValue($userRun,'LumaPair',$null)) { throw 'Expected a new user.' }
$sandbox=(New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N')))).FullName
$faultMsi=Join-Path $sandbox 'rollback-only.msi'
New-LumaFailureFixture $new.Path $faultMsi
Test-LumaLabHash $new.Path $CandidateHash
foreach ($entry in $values) {
    $value=$entry[2]
    if ($entry[3] -eq 'MultiString') { $value=[string[]]@($value) }
    if ($entry[3] -eq 'DWord') { $value=[int]$value }
    [Microsoft.Win32.Registry]::SetValue($entry[0],$entry[1],$value,[Microsoft.Win32.RegistryValueKind]$entry[3])
}
Confirm-LumaProfile
foreach ($case in Get-LumaLabPlan) {
    Confirm-LumaAbsent
    Invoke-LumaLabMsi '/i' $old.Path $case.Initial
    Confirm-LumaInstalled $old $case.Initial
    Invoke-LumaLabMsi '/i' $faultMsi $case.Choice -Fault
    Confirm-LumaInstalled $old $case.Initial
    Invoke-LumaLabMsi '/i' $new.Path $case.Choice
    Confirm-LumaInstalled $new $case.Expected
    # Confirm-LumaInstalled just verified the process, its path and ownership.
    # Wait for the service executable to unlock before moving the test copy.
    if ($case.Expected) {
        $worker=Get-Process -Name LumaPair
        try {
            # Keep a process handle even if it exits before WaitForExit.
            $null=$worker.Handle
            Stop-Service -Name LumaPair
            if (!$worker.WaitForExit(30000)) { throw 'Service executable is still in use.' }
        } finally { $worker.Dispose() }
    }
    $backup=Join-Path $sandbox ('repair-'+[guid]::NewGuid().ToString('N')+'.bak')
    Invoke-LumaLabRepair $binary $new.Binary $backup { Invoke-LumaLabMsi '/fa' $new.Path }
    Confirm-LumaInstalled $new $case.Expected
    Invoke-LumaLabMsi '/x' $new.Path
    Confirm-LumaAbsent
    Confirm-LumaProfile
    Invoke-LumaLabMsi '/i' $new.Path $case.Expected
    Confirm-LumaInstalled $new $case.Expected
    Invoke-LumaLabMsi '/x' $new.Path
    Confirm-LumaAbsent
    Confirm-LumaProfile
    Write-Host "Verified $($old.Version) to $($new.Version), service $($case.Initial) / $($case.Choice)."
}
Write-Host 'Disposable installer lab passed all six transitions. Discard the VM.'
