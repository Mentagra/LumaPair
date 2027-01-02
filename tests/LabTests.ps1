# Offline. No machine installation, application launch or registry access.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Msi)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
. (Join-Path $root 'ci\LabPlan.ps1')
. (Join-Path $root 'ci\LabDatabase.ps1')
$errors=$null
[void][Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'ci\InstallerLab.ps1'),[ref]$null,[ref]$errors)
if ($errors.Count) { throw 'Lab script syntax error.' }
$values=@(Get-LumaLabValues 'TEST' 'RUN' 'AGENT')
if ($values.Count -ne 5 -or @($values | Where-Object { $_.Count -ne 4 }).Count -or
    $values[3][0] -ne 'TEST\RGB' -or $values[2][1] -ne 'Manual' -or $values[4][2] -ne 'AGENT') {
    throw 'Synthetic registry data has the wrong shape.'
}
$rgb=$values[3][2]
$calibration=$values[0][2]
if (!(Test-LumaLabValue $rgb 'String' $rgb ([Microsoft.Win32.RegistryValueKind]::String)) -or
    !(Test-LumaLabValue $calibration 'MultiString' ([string[]]@($calibration)) 'MultiString') -or
    !(Test-LumaLabValue '47' 'DWord' 47 'DWord')) { throw 'Correct registry data rejected.' }
if ((Test-LumaLabValue $rgb 'String' ([string[]]@($rgb)) 'MultiString') -or
    (Test-LumaLabValue $rgb 'String' ($rgb.Split('|')) 'MultiString') -or
    (Test-LumaLabValue 'AGENT' 'String' 'AGENT' 'ExpandString') -or
    (Test-LumaLabValue 'AGENT' 'String' 'agent' 'String') -or
    (Test-LumaLabValue '1' 'DWord' '1' 'String') -or
    (Test-LumaLabValue '47' 'DWord' 47L 'QWord') -or
    (Test-LumaLabValue $calibration 'MultiString' $calibration 'String') -or
    (Test-LumaLabValue $calibration 'MultiString' ([string[]]@($calibration,'')) 'MultiString')) {
    throw 'Changed registry data or type accepted.'
}
$product='{12345678-1234-1234-1234-1234567890AB}'
$other='{12345678-1234-1234-1234-1234567890AC}'
$start='Action start 12:00:00: RemoveExistingProducts.'
$target="RemoveExistingProducts: LUMAPAIR_REMOVE=$product"
$wrong=$target.Replace($product,$other)
$end='Action ended 12:00:00: RemoveExistingProducts. Return value 1.'
$run='Action start 12:00:01: InstallExecute.'
$copy='InstallFiles: LUMAPAIR_FILE=LumaPair.exe'
$fileOp='MSI (s) (A0:BC) [12:00:01:223]: Executing op: FileCopy(SourceName=LumaPair.exe,SourceCabKey=LumaPair.exe,DestName=LumaPair.exe,Attributes=512)'
$done='Action ended 12:00:02: InstallExecute. Return value 1.'
$inject='Action start 12:00:03: LabRollback.'
$failure='Product: LumaPair -- LUMAPAIR_EXPECTED_ROLLBACK'
$abort='Action ended 12:00:03: LabRollback. Return value 3.'
$removed=@($start,$target,$end)
$executed=@($run,$copy,$done)
$fault=@($inject,$failure,$abort)
$tail=$executed+$fault
if (!(Test-LumaRollbackTrace ($removed+$tail) $product) -or
    !(Test-LumaRollbackTrace ($removed+@($run,$fileOp,"File: C:\Other.exe; Won't Overwrite",$done)+$fault) $product) -or
    !(Test-LumaRollbackTrace ($removed+@($run,$fileOp,$done,$inject,"MSI (s) (A0:BC) [12:00:03:000]: $failure",$abort)) $product) -or
    !(Test-LumaRollbackTrace (@($start,$target,$start,$end,$end)+$tail) $product)) {
    throw 'Valid rollback trace rejected.'
}
foreach ($removal in @(
    @($start,$end),
    @($start,"Property(S): LPEQ = $product",$end),
    @($start,$wrong,$end),
    @($start,$target,$wrong,$end),
    @($start,$target,$target,$end),
    @($start,$start,$target,$end,$end),
    @($start,$target,$start,$end),
    @($start,$target,$start,$end.Replace('1.','3.'),$end),
    @('Skipping action: RemoveExistingProducts',$target,$end),
    @($target,$start,$end),
    @($start,$target,$end.Replace('1.','3.')),
    @($start,$target,$failure,$end)
)) {
    if (Test-LumaRollbackTrace ($removal+$tail) $product) { throw 'Unverified removal accepted.' }
}
foreach ($operation in @(
    @('Skipping action: InstallExecute'),
    @($run,$done),
    @($copy,$run,$done),
    @($run,$copy.Replace('LumaPair.exe','Other.exe'),$done),
    @($run,$fileOp.Replace('DestName=LumaPair.exe','DestName=Other.exe'),$done),
    @($run,$fileOp.Replace('Executing op','Scheduling op'),$done),
    @($run,$fileOp,"MSI (s) (A0:BC) [12:00:01:223]: File: C:\Program Files\LumaPair\LumaPair.exe; Won't Overwrite; Existing file is of an equal version",$done),
    @($run,$copy,"MSI (s) (A0:BC) [12:00:01:223]: File: C:\Program Files\LumaPair\LumaPair.exe; Won't copy; Existing file is a higher version",$done),
    @($run,$copy,$done.Replace('1.','3.')),
    @($run,$copy)
)) {
    if (Test-LumaRollbackTrace ($removed+$operation+$fault) $product) { throw 'Unverified InstallExecute accepted.' }
}
foreach ($faultTrace in @(
    @('Property(S): TEST = LUMAPAIR_EXPECTED_ROLLBACK'),
    @($inject,'Property(S): TEST = LUMAPAIR_EXPECTED_ROLLBACK',$abort),
    @($inject,$failure,$abort.Replace('3.','1.')),
    @($inject,$abort),
    @($inject,$failure),
    @($failure,$inject,$abort)
)) {
    if (Test-LumaRollbackTrace ($removed+$executed+$faultTrace) $product) { throw 'Unverified type 19 error accepted.' }
}
$cases=@(Get-LumaLabPlan | ForEach-Object { "$($_.Initial)/$($_.Choice)/$($_.Expected)" })
if (($cases -join ' ') -cne '0/keep/0 0/0/0 0/1/1 1/keep/1 1/0/0 1/1/1') { throw 'Service transition matrix.' }
$d=Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $d
$path=Join-Path $d 'rollback-only.msi'
$hash=(Get-FileHash -LiteralPath $Msi).Hash
foreach ($bad in '',('0'*64),($hash+'x')) {
    $failed=$false
    try { Test-LumaLabHash $Msi $bad } catch { $failed=$true }
    if (!$failed) { throw 'Untrusted package accepted.' }
}
function Assert-LabRejected([scriptblock]$Check,[string]$Expected) {
    try { & $Check } catch {
        if ($_.Exception.Message -cne $Expected) { throw }
        return
    }
    throw "Missing rejection. Expected $Expected"
}
$engine=$db=$shell=$link=$null
$shortcut=Join-Path $d 'LumaPair.lnk'
$fixtureDir=Join-Path $d 'LumaPair'
$fixtureExe=Join-Path $fixtureDir 'LumaPair.exe'
$wrongDir=Join-Path $fixtureDir 'LumaPair'
$wrongExe=Join-Path $wrongDir 'LumaPair.exe'
$backup=Join-Path $d ('repair-'+[guid]::NewGuid().ToString('N')+'.bak')
try {
    # These bytes are deliberately not executable. No installer is launched.
    $null=New-Item -ItemType Directory -Path $fixtureDir
    $data=[byte[]](3,1,4,1,5,9)
    [IO.File]::WriteAllBytes($fixtureExe,$data)
    $fixtureHash=(Get-FileHash -LiteralPath $fixtureExe).Hash
    $null=New-Item -ItemType Directory -Path $wrongDir
    [IO.File]::WriteAllBytes($wrongExe,$data)
    Assert-LabRejected { Invoke-LumaLabRepair $wrongExe $fixtureHash $backup { throw 'Unexpected call.' } } 'Unexpected repair paths.'
    Test-LumaLabHash $wrongExe $fixtureHash
    Assert-LabRejected { Invoke-LumaLabRepair $fixtureExe $fixtureHash $backup {} } 'Repair did not restore LumaPair.exe.'
    Test-LumaLabHash $fixtureExe $fixtureHash
    Assert-LabRejected { Invoke-LumaLabRepair $fixtureExe $fixtureHash $backup { throw 'Interrupted repair.' } } 'Interrupted repair.'
    Test-LumaLabHash $fixtureExe $fixtureHash
    $hashFailure='Lab input did not match its separately approved SHA-256.'
    Assert-LabRejected { Invoke-LumaLabRepair $fixtureExe ('0'*64) $backup { throw 'Unexpected call.' } } $hashFailure
    if (Test-Path -LiteralPath $backup) { throw 'Unexpected repair backup.' }
    Invoke-LumaLabRepair $fixtureExe $fixtureHash $backup {
        if (Test-Path -LiteralPath $fixtureExe) { throw 'The target was never removed.' }
        Test-LumaLabHash $backup $fixtureHash
        [IO.File]::WriteAllBytes($fixtureExe,$data)
    }
    Test-LumaLabHash $fixtureExe $fixtureHash
    Test-LumaLabHash $backup $fixtureHash
    Assert-LabRejected { Invoke-LumaLabRepair $fixtureExe $fixtureHash $backup {} } 'Unexpected repair paths.'
    Remove-Item -LiteralPath $backup
    Assert-LabRejected {
        Invoke-LumaLabRepair $fixtureExe $fixtureHash $backup { [IO.File]::WriteAllText($fixtureExe,'other') }
    } $hashFailure
    Test-LumaLabHash $backup $fixtureHash
    if ([IO.File]::ReadAllText($fixtureExe) -cne 'other') { throw 'An unexpected replacement was overwritten.' }

    New-LumaFailureFixture $Msi $path
    $exe=Get-Item -LiteralPath (Join-Path (Split-Path $Msi) 'LumaPair.exe')
    $version=$exe.VersionInfo.FileVersion
    $actual=Get-LumaLabProduct $Msi $version
    if ((Get-LumaLabProduct $path $version) -cne $actual) { throw 'Product changed.' }
    Assert-LumaLabCandidate $actual ([version]$version)
    $mismatch='Candidate ProductCode or file version differs from this checkout.'
    Assert-LabRejected { Assert-LumaLabCandidate $other $version } $mismatch
    Assert-LabRejected { Assert-LumaLabCandidate $actual '2.0.0.16' } $mismatch
    Assert-LabRejected { Get-LumaLabProduct $Msi '2.0.0.16' } 'MSI and portable executable versions differ.'

    # Use a real link in the isolated directory. No shortcut is executed.
    $shell=New-Object -ComObject WScript.Shell
    $link=$shell.CreateShortcut($shortcut)
    $link.TargetPath=$exe.FullName
    $link.Save()
    Assert-LumaLabShortcut $shortcut $exe.FullName
    $badLink='Unexpected shortcut target or arguments.'
    $link.Arguments='--service'
    $link.Save()
    Assert-LabRejected { Assert-LumaLabShortcut $shortcut $exe.FullName } $badLink
    $link.Arguments=''
    $link.TargetPath=$path
    $link.Save()
    Assert-LabRejected { Assert-LumaLabShortcut $shortcut $exe.FullName } $badLink
    Test-LumaLabHash $Msi $hash
    $failed=$false
    try { New-LumaFailureFixture $Msi $path } catch { $failed=$true }
    if (!$failed -or (Get-FileHash -LiteralPath $path).Hash -eq $hash) { throw 'Unsafe rollback fixture.' }
    $engine=New-Object -ComObject WindowsInstaller.Installer
    $db=$engine.OpenDatabase($path,1)
    $template=Get-LumaLabRow $db "SELECT ``Template`` FROM ``ActionText`` WHERE ``Action`` = 'RemoveExistingProducts'"
    $files=Get-LumaLabRow $db "SELECT ``Template`` FROM ``ActionText`` WHERE ``Action`` = 'InstallFiles'"
    $msg=Get-LumaLabRow $db "SELECT ``Target`` FROM ``CustomAction`` WHERE ``Action`` = 'LabRollback' AND ``Type`` = 19"
    $sequence="SELECT ``Sequence`` FROM ``InstallExecuteSequence`` WHERE ``Action`` = "
    $remove=[int](Get-LumaLabRow $db ($sequence+"'RemoveExistingProducts'"))
    $begin=[int](Get-LumaLabRow $db ($sequence+"'InstallInitialize'"))
    $publish=[int](Get-LumaLabRow $db ($sequence+"'PublishProduct'"))
    $execute=[int](Get-LumaLabRow $db ($sequence+"'InstallExecute' AND ``Condition`` = 'NOT Installed'"))
    $stop=[int](Get-LumaLabRow $db ($sequence+"'LabRollback' AND ``Condition`` = 'NOT Installed'"))
    $final=[int](Get-LumaLabRow $db ($sequence+"'InstallFinalize'"))
    if ($template -cne 'LUMAPAIR_REMOVE=[1]' -or $files -cne 'LUMAPAIR_FILE=[1]' -or
        $msg -cne 'LUMAPAIR_EXPECTED_ROLLBACK' -or $begin -ge $remove -or $remove -ge $publish -or
        $publish -ge $execute -or $execute -ge $stop -or $stop -ge $final) {
        throw 'Injected failure outside the upgrade transaction.'
    }
    # A broken shortcut must fail inspection of the temporary MSI itself.
    $change=$db.OpenView("UPDATE ``Shortcut`` SET ``Arguments`` = '--service'")
    try { [void]$change.Execute() }
    finally { [void]$change.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($change) }
    [void]$db.Commit()
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
    $db=$null
    Assert-LabRejected { Get-LumaLabProduct $path $version } 'Unexpected MSI shortcut.'
    Test-LumaLabHash $Msi $hash
} finally {
    foreach ($obj in @($link,$shell,$db,$engine)) {
        if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
    }
    if (Test-Path -LiteralPath $shortcut) { Remove-Item -LiteralPath $shortcut }
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    foreach ($item in $wrongExe,$wrongDir,$fixtureExe,$backup,$fixtureDir) {
        if (Test-Path -LiteralPath $item) { Remove-Item -LiteralPath $item }
    }
    Remove-Item -LiteralPath $d
}
Write-Host 'Installer lab offline: 6 service transitions, 4 input guards, checkout identity, shortcut and rollback fixture verified. No installation.'
