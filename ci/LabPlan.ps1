# This module never launches msiexec. The same plan is checked in ordinary CI.
function Get-LumaLabPlan {
    foreach ($initial in 0,1) {
        foreach ($choice in 'keep','0','1') {
            $expected = if ($choice -eq 'keep') { $initial } else { [int]$choice }
            [pscustomobject]@{Initial=$initial; Choice=$choice; Expected=$expected}
        }
    }
}

function Test-LumaLabHash([string]$Path,[string]$Expected) {
    if ($Expected -cnotmatch '\A[0-9a-fA-F]{64}\z' -or
        (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash -ine $Expected) {
        throw 'Lab input did not match its separately approved SHA-256.'
    }
}

function Assert-LumaRepairFile([string]$Path,[string]$Expected) {
    $item=Get-Item -LiteralPath $Path -Force
    if ($item -isnot [IO.FileInfo] -or
        ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ($item.Directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Unexpected repair file.'
    }
    Test-LumaLabHash $item.FullName $Expected
}

function Invoke-LumaLabRepair([string]$Path,[string]$Expected,[string]$Backup,[scriptblock]$Repair) {
    $item=Get-Item -LiteralPath $Path -Force
    $dir=Get-Item -LiteralPath (Split-Path -Parent $Backup) -Force
    $temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $relative='LumaPair\LumaPair.exe'
    if ($dir -isnot [IO.DirectoryInfo] -or !$dir.Parent -or
        $dir.Parent.FullName -ine $temp -or $dir.Name -cnotmatch '\A[a-f0-9]{32}\z' -or
        ($item.FullName -ine (Join-Path $dir.FullName $relative) -and
         $item.FullName -ine (Join-Path $env:ProgramFiles $relative)) -or
        [IO.Path]::GetFileName($Backup) -cnotmatch '\Arepair-[a-f0-9]{32}\.bak\z' -or
        (Test-Path -LiteralPath $Backup) -or
        ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected repair paths.' }
    $saved=Join-Path $dir.FullName ([IO.Path]::GetFileName($Backup))
    $original=$item.FullName
    Assert-LumaRepairFile $original $Expected
    [IO.File]::Move($original,$saved)
    try {
        Assert-LumaRepairFile $saved $Expected
        if (Test-Path -LiteralPath $original) { throw 'Repair target still exists.' }
        & $Repair
        if (!(Test-Path -LiteralPath $original -PathType Leaf)) { throw 'Repair did not restore LumaPair.exe.' }
        Assert-LumaRepairFile $original $Expected
        Assert-LumaRepairFile $saved $Expected
    } finally {
        # Never overwrite an unexpected replacement. Keep the saved copy in
        # the disposable VM if the installer wrote anything at the original path.
        if (!(Test-Path -LiteralPath $original)) {
            Assert-LumaRepairFile $saved $Expected
            $parent=Get-Item -LiteralPath (Split-Path -Parent $original) -Force
            if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected repair directory.' }
            [IO.File]::Move($saved,$original)
        }
    }
}

# Read declarations from this checkout, never from either staged bundle.
function Assert-LumaLabCandidate([string]$Product,[string]$FileVersion) {
    $root=Split-Path -Parent $PSScriptRoot
    $installer=[IO.File]::ReadAllText((Join-Path $root 'Installer\Build-Msi.ps1'))
    $program=[IO.File]::ReadAllText((Join-Path $root 'src\App\Program.cs'))
    $codes=[regex]::Matches($installer,'(?m)^\$productCode *= *''(\{[A-F0-9-]{36}\})''\r?$')
    $versions=[regex]::Matches($program,'(?m)^\[assembly: AssemblyFileVersion\("([0-9]+(?:\.[0-9]+){3})"\)\]\r?$')
    if ($codes.Count -ne 1 -or $codes[0].Groups[1].Value -cne $Product -or
        $versions.Count -ne 1 -or $versions[0].Groups[1].Value -cne $FileVersion) {
        throw 'Candidate ProductCode or file version differs from this checkout.'
    }
}

function Assert-LumaLabShortcut([string]$Path,[string]$Binary) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw 'Shortcut missing.' }
    $shell=$link=$null
    try {
        $shell=New-Object -ComObject WScript.Shell
        # CreateShortcut opens an existing .lnk. Never launch or save it.
        $link=$shell.CreateShortcut($Path)
        if (![string]::Equals($link.TargetPath,$Binary,[StringComparison]::OrdinalIgnoreCase) -or $link.Arguments) {
            throw 'Unexpected shortcut target or arguments.'
        }
    } finally {
        foreach ($obj in @($link,$shell)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
}

# Apply the queued candidate changes inside the transaction, then fail before
# InstallFinalize. Only the disposable copy gets the extra standard action,
# diagnostic templates and type 19 error. No external custom code runs.
function New-LumaFailureFixture([string]$Source,[string]$Target) {
    $sourcePath = (Get-Item -LiteralPath $Source).FullName
    if ([IO.Path]::GetFileName($Target) -cne 'rollback-only.msi') { throw 'Unexpected fixture name.' }
    [IO.File]::Copy($sourcePath,$Target,$false)
    $engine = $db = $summary = $null
    try {
        $engine = New-Object -ComObject WindowsInstaller.Installer
        $db = $engine.OpenDatabase($Target,1)
        $summary = $db.SummaryInformation(1)
        $summary.Property(9) = [guid]::NewGuid().ToString('B').ToUpperInvariant()
        [void]$summary.Persist()
        # Field 1 identifies the removed product and installed file respectively.
        $commands = @(
            'CREATE TABLE `ActionText` (`Action` CHAR(72) NOT NULL, `Description` CHAR(0) LOCALIZABLE, `Template` CHAR(0) LOCALIZABLE PRIMARY KEY `Action`)',
            "INSERT INTO ``ActionText`` (``Action``,``Description``,``Template``) VALUES ('RemoveExistingProducts','Removing lab baseline','LUMAPAIR_REMOVE=[1]')",
            "INSERT INTO ``ActionText`` (``Action``,``Description``,``Template``) VALUES ('InstallFiles','Copying lab candidate','LUMAPAIR_FILE=[1]')",
            "INSERT INTO ``CustomAction`` (``Action``,``Type``,``Target``) VALUES ('LabRollback',19,'LUMAPAIR_EXPECTED_ROLLBACK')",
            "INSERT INTO ``InstallExecuteSequence`` (``Action``,``Condition``,``Sequence``) VALUES ('InstallExecute','NOT Installed',6500)",
            "INSERT INTO ``InstallExecuteSequence`` (``Action``,``Condition``,``Sequence``) VALUES ('LabRollback','NOT Installed',6599)"
        )
        foreach ($sql in $commands) {
            $view=$db.OpenView($sql)
            try { [void]$view.Execute() }
            finally { [void]$view.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) }
        }
        [void]$db.Commit()
    } finally {
        foreach ($obj in @($summary,$db,$engine)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
}

# Keep this comparison independent of the registry for the offline tests.
function Test-LumaLabValue([string]$Expected,[string]$Kind,$Actual,[string]$ActualKind) {
    if ($ActualKind -cne $Kind) { return $false }
    switch ($Kind) {
        'DWord' { return ($Actual -is [int] -and $Actual -eq [int]$Expected) }
        'MultiString' {
            return ($Actual -is [string[]] -and $Actual.Length -eq 1 -and
                [string]::Equals($Actual[0],$Expected,[StringComparison]::Ordinal))
        }
        'String' { return ($Actual -is [string] -and [string]::Equals($Actual,$Expected,[StringComparison]::Ordinal)) }
        default { return $false }
    }
}

function Get-LumaLabValues([string]$profile,[string]$userRun,[string]$agent) {
    $id='A'*64
    $rgb=$id+'.5.100.100.100'
    return @(
        @($profile,'Calibration',($id+'=0,15,40,75,100'),'MultiString'),
        @($profile,'Offsets',($id+'=3'),'MultiString'),
        @($profile,'Manual','47','DWord'),
        @(($profile+'\RGB'),$rgb,'1|50,50,45,100,100,100,5|50,48,38,100,100,100,5|','String'),
        @($userRun,'LumaPair',$agent,'String')
    )
}
