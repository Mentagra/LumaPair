# Read-only Windows Installer contract tests. No install, service or EXE is run.
param([Parameter(Mandatory=$true)][string]$Msi)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Msi = (Resolve-Path -LiteralPath $Msi).Path
$installer = New-Object -ComObject WindowsInstaller.Installer
$installer.UILevel = 2
$database = $installer.OpenDatabase($Msi,0)

function Assert-Installer([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "MSI check failed: $Message" }
}

function Read-InstallerTable([string]$Table, [string[]]$Columns) {
    $quoted = $Columns | ForEach-Object { [char]96 + $_ + [char]96 }
    $view = $database.OpenView('SELECT ' + ($quoted -join ',') + ' FROM ' + [char]96 + $Table + [char]96)
    try {
        [void]$view.Execute()
        while ($record = $view.Fetch()) {
            try {
                $row = @{}
                for ($j=0; $j -lt $Columns.Count; $j++) { $row[$Columns[$j]] = $record.StringData($j+1) }
                [pscustomobject]$row
            } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record) }
        }
    } finally {
        [void]$view.Close()
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
    }
}

try {
    $properties = @{}
    Read-InstallerTable Property Property,Value | ForEach-Object { $properties[$_.Property] = $_.Value }
    $version = $properties.ProductVersion
    $legacy = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\App\LegacyUpgrade.cs'))
    $program = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\App\Program.cs'))
    $application = Read-InstallerTable Component Component,ComponentId,KeyPath | Where-Object Component -eq 'Application'
    $exe = Read-InstallerTable File File,Version,Component_
    Assert-Installer ($program.Contains('AssemblyFileVersion("' + $version + '.0")') -and $exe.Version -eq "$version.0") 'file and product version'
    Assert-Installer ($legacy.Contains('Current = "' + $properties.ProductCode + '"') -and
        $legacy.Contains('Application = "' + $application.ComponentId + '"')) 'legacy migration identity'
    Assert-Installer ($exe.File -eq 'LumaPair.exe' -and $exe.Component_ -eq 'Application' -and $application.KeyPath -eq $exe.File) 'service EXE key path'
    Assert-Installer ($properties.ALLUSERS -eq '1' -and ($properties.SecureCustomProperties -split ';') -contains 'INSTALLSERVICE') 'elevated choice'
    $service = Read-InstallerTable ServiceInstall Name,ServiceType,StartType,ErrorControl,StartName,Arguments,Component_
    Assert-Installer ($service.Name -eq 'LumaPair' -and $service.ServiceType -eq '16' -and $service.StartType -eq '2' -and
        $service.ErrorControl -eq '32769' -and $service.StartName -eq 'NT AUTHORITY\LocalService' -and
        $service.Arguments -eq '--service' -and $service.Component_ -eq 'Application') 'service registration'
    $control = Read-InstallerTable ServiceControl Name,Event,Wait,Component_
    Assert-Installer ($control.Name -eq $service.Name -and $control.Event -eq '163' -and $control.Wait -eq '1' -and
        $control.Component_ -eq 'ServiceAgent') 'start, stop and remove service'
    $registry = @(Read-InstallerTable Registry Root,Key,Name,Value,Component_)
    $marker = $registry | Where-Object Name -eq 'ServiceMode'
    $run = $registry | Where-Object Name -eq 'LumaPairAgent'
    $search = Read-InstallerTable RegLocator Root,Key,Name,Type | Where-Object Name -eq 'ServiceMode'
    Assert-Installer ($registry.Count -eq 2 -and !($registry | Where-Object { $_.Root -ne '2' -or $_.Component_ -ne 'ServiceAgent' })) 'only service mode writes HKLM'
    Assert-Installer ($marker.Key -eq 'Software\LumaPair' -and $marker.Value -eq '#1' -and $search.Key -eq $marker.Key -and
        $search.Name -eq $marker.Name -and $search.Root -eq $marker.Root -and $search.Type -eq '18') '64-bit service marker'
    Assert-Installer ($run.Key -eq 'Software\Microsoft\Windows\CurrentVersion\Run' -and $run.Value -eq '"[#LumaPair.exe]" --tray') 'agent startup'

    $ui = @(Read-InstallerTable InstallUISequence Action,Condition,Sequence | Sort-Object { [int]$_.Sequence })
    $execute = @{}
    Read-InstallerTable InstallExecuteSequence Action,Condition,Sequence | ForEach-Object { $execute[$_.Action] = $_ }
    $before = 0
    foreach ($step in 'AppSearch','CostFinalize','InstallInitialize','RemoveExistingProducts','StopServices','DeleteServices',
        'RemoveRegistryValues','RemoveFiles','InstallFiles','WriteRegistryValues','InstallServices','StartServices','InstallFinalize') {
        $position = [int]$execute[$step].Sequence
        Assert-Installer ($position -gt $before) "sequence of $step"
        $before = $position
    }
    $migration = Read-InstallerTable CustomAction Action,Type,Source,Target
    Assert-Installer ($migration.Action -eq 'MigrateUser' -and $migration.Type -eq '82' -and $migration.Source -eq $exe.File -and
        $migration.Target -eq '--migrate' -and !$execute.ContainsKey('MigrateUser')) 'synchronous post-install migration in UI only'
    $buttons = @(Read-InstallerTable ControlEvent Dialog_,Control_,Event,Argument,Ordering | ForEach-Object {
        $_.Dialog_ + '/' + $_.Control_ + '/' + $_.Event + '/' + $_.Argument + '/' + $_.Ordering
    })
    foreach ($id in 'ServiceDlg','ServiceEn','KeepDlg','KeepEn') {
        foreach ($event in 'Yes/[INSTALLSERVICE]/1/1','No/[INSTALLSERVICE]/0/1','Yes/EndDialog/Return/2','No/EndDialog/Return/2','Cancel/EndDialog/Exit/1') {
            Assert-Installer ($buttons -contains "$id/$event") "$id/$event"
        }
    }

    # OpenPackage option 1 ignores existing products on the build machine and
    # prevents system changes. Only one Session may be open in each process.
    $cases = @(
        @('default','','','',0), @('yes','1','','',1), @('no','0','','',0), @('stale marker','','#1','',0),
        @('upgrade on','','#1','old',1), @('upgrade off','','','old',0),
        @('opt out','0','#1','old',0), @('opt in','1','','old',1),
        @('legacy app','','','',0,'LumaPair'), @('legacy service','1','','',1,'LumaPair')
    )
    foreach ($case in $cases) {
        $name,$choice,$prior,$old,$expected,$userProduct = $case
        $session = $installer.OpenPackage($Msi,1)
        try {
            $session.Property('INSTALLSERVICE') = $choice
            $session.Property('SERVICEINSTALLED') = $prior
            $session.Property('OLDERVERSION') = $old
            $session.Property('USERPRODUCT') = [string]$userProduct
            foreach ($language in '1049','1033') {
                $session.Property('UserLanguageID') = $language
                $suffix = if ($language -eq '1049') { 'Dlg' } else { 'En' }
                $first = if ($old -or $userProduct) { 'Upgrade' } else { 'Welcome' }
                $second = if ($old -and $prior) { 'Keep' } else { 'Service' }
                $actions = @($ui | Where-Object { !$_.Condition -or $session.EvaluateCondition($_.Condition) -eq 1 } | ForEach-Object { $_.Action })
                Assert-Installer (($actions -join ',') -eq "FindRelatedProducts,AppSearch,LaunchConditions,$first$suffix,$second$suffix,CostInitialize,FileCost,CostFinalize,ExecuteAction,MigrateUser,Finish$suffix") "$name UI $language"
            }
            foreach ($step in 'CostInitialize','FileCost','CostFinalize') {
                Assert-Installer ($session.DoAction($step) -eq 1) "$name $step"
            }
            $session.SetInstallLevel(1)
            $directory = Join-Path $session.Property('ProgramFiles64Folder') 'LumaPair'
            Assert-Installer ($session.Property('AppDir').TrimEnd('\') -eq $directory -and $session.EvaluateCondition('$Application = 3') -eq 1) "$name application"
            Assert-Installer ($session.EvaluateCondition('$ServiceAgent = 3') -eq $expected -and
                $session.EvaluateCondition($execute.InstallServices.Condition) -eq $expected) "$name service"
            foreach ($flag in 'Installed','REMOVE') {
                $session.Property($flag) = '1'
                foreach ($step in $ui | Where-Object Condition) {
                    Assert-Installer ($session.EvaluateCondition($step.Condition) -eq 0) "$flag must skip $($step.Action)"
                }
                $session.Property($flag) = ''
            }
        } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($session) }
    }
    Write-Output "MSI $version verified. $($cases.Count) installation plans and both wizard languages passed."
} finally {
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer)
}
