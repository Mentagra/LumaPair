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
    $upgrades = @(Read-InstallerTable Upgrade UpgradeCode,VersionMin,VersionMax,Attributes,ActionProperty)
    $prior = $upgrades | Where-Object ActionProperty -eq 'OLDERVERSION'
    $later = $upgrades | Where-Object ActionProperty -eq 'NEWERVERSION'
    $same = $upgrades | Where-Object ActionProperty -eq 'LPEQ'
    $preview1 = '{8E3CF98C-B85B-46FC-A994-E3565C5238DB}'
    $preview2 = '{726D0526-B871-401D-91E1-8559A881645B}'
    $preview3 = '{DB050B54-0DC1-4057-8822-F04C0A73B9B2}'
    $preview4 = '{EE964FBE-1DFD-4881-9004-9BFE91CB88DF}'
    $preview5 = '{EF08F56D-0501-4971-A635-D789F9C87E9C}'
    $preview6 = '{B16C109D-7C8F-46B7-BCF1-663E2DFE8BB0}'
    $preview7 = '{715604BC-9F7F-420B-BB6A-A53B00646868}'
    $preview8 = '{36E72919-05DA-472E-8B09-FB57FBCD8416}'
    $preview9 = '{C2AD2149-492C-4D81-8471-9706B59AE3D7}'
    $preview10 = '{CD0A2B2A-D593-49DC-96E8-F4FDB8C370C5}'
    $preview11 = '{DCB120FF-0FF5-4A62-AB89-E498BC1AF915}'
    $preview12 = '{BAEA81D7-D45E-48BA-8CBB-B7655FFA6685}'
    $preview13 = '{EE4E680A-B3A2-4B3A-890A-CF8B6FB27C9E}'
    $preview14 = '{F6B94DCD-47DA-4A00-A67B-356CE3640FF9}'
    $rc1 = '{EC643732-4B7C-4033-B983-F3BFE95E8132}'
    $rc2 = '{BD194A2F-1DE2-4848-9237-12D8945667C4}'
    $rc3 = '{A3BDC868-3461-4D1F-AD36-FCF2A922E995}'
    $rc4 = '{3C7BD61B-C793-4738-9674-774A00A0E075}'
    $rc5 = '{29BA6C2F-7769-4E93-923C-406FE8A07F14}'
    $rc6 = '{C52718FA-38C3-4E20-8908-65150CAFDEFC}'
    $public16 = '{BEEE4378-2788-45B2-A66D-A51E02EAE531}'
    $prereleases = @($preview1,$preview2,$preview3,$preview4,$preview5,$preview6,$preview7,$preview8,$preview9,$preview10,$preview11,$preview12,$preview13,$preview14,$rc1,$rc2,$rc3,$rc4,$rc5,$rc6)
    Assert-Installer (($prereleases | Sort-Object -Unique).Count -eq $prereleases.Count) 'distinct prerelease product codes'
    $expectedGate = 'Installed OR NOT LPEQ'
    for ($i=0; $i -lt $prereleases.Count; $i++) {
        $key = 'p' + ($i+1)
        Assert-Installer ($properties[$key] -ceq $prereleases[$i]) "$key product code"
        $expectedGate += " OR LPEQ=$key"
    }
    $conditions = Read-InstallerTable LaunchCondition Condition
    $gate = $conditions | Where-Object Condition -Match 'LPEQ'
    $newerGate = $conditions | Where-Object Condition -Match 'NEWERVERSION'
    Assert-Installer ($upgrades.Count -eq 3 -and $gate.Condition -ceq $expectedGate -and
        $same.UpgradeCode -eq $properties.UpgradeCode -and $same.VersionMin -eq $version -and
        $same.VersionMax -eq $version -and $same.Attributes -eq '768' -and $gate.Condition.Length -le 255 -and
        $properties.ProductCode -notin $prereleases -and
        ($properties.SecureCustomProperties -split ';') -contains 'LPEQ') 'isolate same-version builds'
    Assert-Installer ($properties.ProductCode -ceq '{BBD4BD52-DC97-403D-A2A4-0592433E1058}' -and
        $properties.ProductCode -ne '{81639320-02E4-4A12-88E1-04E2F83F71C5}' -and
        $properties.ProductCode -ne '{588CC36C-8D8E-4D3B-A592-593566A710D0}' -and
        $properties.ProductCode -ne '{1220177E-7655-4D30-9E0D-E710F66103C4}' -and
        $properties.ProductCode -ne '{91B2B9DB-FE2B-4A11-9C51-A8875D0D914A}' -and
        $properties.ProductCode -ne '{B52B7C17-9D3A-4239-B109-312390ED263D}' -and
        $properties.ProductCode -ne $public16 -and
        $properties.UpgradeCode -eq '{6E7575D9-C20F-4D0A-B6C2-793E102EE1E5}' -and
        $prior.UpgradeCode -eq $properties.UpgradeCode -and [version]$prior.VersionMin -lt [version]'1.2.2' -and
        [version]'1.4.0' -lt [version]$prior.VersionMax -and
        [version]'1.4.1' -lt [version]$prior.VersionMax -and
        [version]'1.5.0' -lt [version]$prior.VersionMax -and
        [version]'1.6.0' -lt [version]$prior.VersionMax -and
        [version]'1.3.0' -lt [version]$prior.VersionMax -and $prior.VersionMax -eq $version -and
        $prior.Attributes -eq '0') 'Previous machine-wide versions are in the major upgrade range'
    Assert-Installer ($later.UpgradeCode -eq $properties.UpgradeCode -and $later.VersionMin -eq $version -and
        !$later.VersionMax -and $later.Attributes -eq '2' -and
        ($properties.SecureCustomProperties -split ';') -contains 'NEWERVERSION') 'block newer products without removing them'
    $legacy = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\App\LegacyUpgrade.cs'))
    $program = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\App\Program.cs'))
    $application = Read-InstallerTable Component Component,ComponentId,KeyPath,Directory_ | Where-Object Component -eq 'Application'
    $exe = Read-InstallerTable File File,Version,Component_
    $manifest = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\App\app.manifest'))
    Assert-Installer ($properties.ProductName -ceq 'LumaPair' -and $version -ceq '2.0.0' -and
        $manifest.assembly.assemblyIdentity.version -ceq "$version.0" -and
        $program.Contains('AssemblyVersion("' + $version + '.0")') -and
        $program.Contains('AssemblyFileVersion("' + $version + '.20")') -and $exe.Version -eq "$version.20" -and
        [version]$exe.Version -gt [version]'2.0.0.19' -and
        $program.Contains('AssemblyInformationalVersion("' + $version + '")')) 'stable file and product version'
    $headings = @(Read-InstallerTable Control Dialog_,Control,Text | Where-Object Control -eq 'Heading')
    foreach ($id in 'WelcomeDlg','UpgradeDlg','FinishDlg','WelcomeEn','UpgradeEn','FinishEn') {
        $heading = @($headings | Where-Object Dialog_ -eq $id)
        $suffix = if ($id.StartsWith('Finish')) { "LumaPair $version" } else { $version + '?' }
        Assert-Installer ($heading.Count -eq 1 -and $heading[0].Text.EndsWith($suffix,[StringComparison]::Ordinal) -and
            $heading[0].Text -notmatch '(?i:RC\d|preview)') "$id stable release label"
    }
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
    foreach ($step in 'FindRelatedProducts','AppSearch','LaunchConditions','CostFinalize','InstallInitialize','RemoveExistingProducts','StopServices','DeleteServices',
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

    # OpenPackage(1) ignores registered products but costing still compares files on disk.
    $dirs = @(Read-InstallerTable Directory Directory,Directory_Parent,DefaultDir)
    $programFiles = $dirs | Where-Object Directory -eq 'ProgramFiles64Folder'
    $appDir = $dirs | Where-Object Directory -eq 'AppDir'
    Assert-Installer ($programFiles.Directory_Parent -eq 'TARGETDIR' -and $programFiles.DefaultDir -eq '.' -and
        $appDir.Directory_Parent -eq 'ProgramFiles64Folder' -and $appDir.DefaultDir -eq 'LumaPair' -and
        $application.Directory_ -eq 'AppDir') 'application belongs in 64-bit Program Files'
    $costRoot = Join-Path ([IO.Path]::GetTempPath()) ('LumaPair-' + [guid]::NewGuid().ToString('N'))
    $cases = @(
        @('default','','','',0), @('yes','1','','',1), @('no','0','','',0), @('stale marker','','#1','',0),
        @('upgrade on','','#1','old',1), @('upgrade off','','','old',0),
        @('1.6.0 with service','1','#1',$public16,1),
        @('1.6.0 keep service','','#1',$public16,1),
        @('1.6.0 no service','','',$public16,0),
        @('1.6.0 explicit off','0','',$public16,0),
        @('1.6.0 opt out','0','#1',$public16,0),
        @('1.6.0 opt in','1','',$public16,1),
        @('preview keep service','','#1','',1,'',$preview1),
        @('preview explicit service','1','#1','',1,'',$preview1),
        @('preview no service','','','',0,'',$preview1),
        @('preview 2 keep service','','#1','',1,'',$preview2),
        @('preview 2 explicit service','1','#1','',1,'',$preview2),
        @('preview 2 no service','','','',0,'',$preview2),
        @('preview 2 opt out','0','#1','',0,'',$preview2),
        @('preview 2 opt in','1','','',1,'',$preview2),
        @('preview 3 keep service','','#1','',1,'',$preview3),
        @('preview 3 explicit service','1','#1','',1,'',$preview3),
        @('preview 3 no service','','','',0,'',$preview3),
        @('preview 3 opt out','0','#1','',0,'',$preview3),
        @('preview 3 opt in','1','','',1,'',$preview3),
        @('preview 4 keep service','','#1','',1,'',$preview4),
        @('preview 4 explicit service','1','#1','',1,'',$preview4),
        @('preview 4 no service','','','',0,'',$preview4),
        @('preview 4 opt out','0','#1','',0,'',$preview4),
        @('preview 4 opt in','1','','',1,'',$preview4),
        @('preview 5 keep service','','#1','',1,'',$preview5),
        @('preview 5 explicit service','1','#1','',1,'',$preview5),
        @('preview 5 no service','','','',0,'',$preview5),
        @('preview 5 opt out','0','#1','',0,'',$preview5),
        @('preview 5 opt in','1','','',1,'',$preview5),
        @('preview 6 keep service','','#1','',1,'',$preview6),
        @('preview 6 explicit service','1','#1','',1,'',$preview6),
        @('preview 6 no service','','','',0,'',$preview6),
        @('preview 6 opt out','0','#1','',0,'',$preview6),
        @('preview 6 opt in','1','','',1,'',$preview6),
        @('preview 7 keep service','','#1','',1,'',$preview7),
        @('preview 7 explicit service','1','#1','',1,'',$preview7),
        @('preview 7 no service','','','',0,'',$preview7),
        @('preview 7 opt out','0','#1','',0,'',$preview7),
        @('preview 7 opt in','1','','',1,'',$preview7),
        @('preview 8 keep service','','#1','',1,'',$preview8),
        @('preview 8 explicit service','1','#1','',1,'',$preview8),
        @('preview 8 no service','','','',0,'',$preview8),
        @('preview 8 opt out','0','#1','',0,'',$preview8),
        @('preview 8 opt in','1','','',1,'',$preview8),
        @('preview 9 keep service','','#1','',1,'',$preview9),
        @('preview 9 explicit service','1','#1','',1,'',$preview9),
        @('preview 9 no service','','','',0,'',$preview9),
        @('preview 9 opt out','0','#1','',0,'',$preview9),
        @('preview 9 opt in','1','','',1,'',$preview9),
        @('preview 10 keep service','','#1','',1,'',$preview10),
        @('preview 10 explicit service','1','#1','',1,'',$preview10),
        @('preview 10 no service','','','',0,'',$preview10),
        @('preview 10 opt out','0','#1','',0,'',$preview10),
        @('preview 10 opt in','1','','',1,'',$preview10),
        @('preview 11 keep service','','#1','',1,'',$preview11),
        @('preview 11 explicit service','1','#1','',1,'',$preview11),
        @('preview 11 no service','','','',0,'',$preview11),
        @('preview 11 opt out','0','#1','',0,'',$preview11),
        @('preview 11 opt in','1','','',1,'',$preview11),
        @('preview 12 keep service','','#1','',1,'',$preview12),
        @('preview 12 explicit service','1','#1','',1,'',$preview12),
        @('preview 12 no service','','','',0,'',$preview12),
        @('preview 12 opt out','0','#1','',0,'',$preview12),
        @('preview 12 opt in','1','','',1,'',$preview12),
        @('preview 13 keep service','','#1','',1,'',$preview13),
        @('preview 13 explicit service','1','#1','',1,'',$preview13),
        @('preview 13 no service','','','',0,'',$preview13),
        @('preview 13 opt out','0','#1','',0,'',$preview13),
        @('preview 13 opt in','1','','',1,'',$preview13),
        @('preview 14 keep service','','#1','',1,'',$preview14),
        @('preview 14 explicit service','1','#1','',1,'',$preview14),
        @('preview 14 no service','','','',0,'',$preview14),
        @('preview 14 opt out','0','#1','',0,'',$preview14),
        @('preview 14 opt in','1','','',1,'',$preview14),
        @('RC1 keep service','','#1','',1,'',$rc1),
        @('RC1 explicit service','1','#1','',1,'',$rc1),
        @('RC1 no service','','','',0,'',$rc1),
        @('RC1 opt out','0','#1','',0,'',$rc1),
        @('RC1 opt in','1','','',1,'',$rc1),
        @('RC2 keep service','','#1','',1,'',$rc2),
        @('RC2 explicit service','1','#1','',1,'',$rc2),
        @('RC2 no service','','','',0,'',$rc2),
        @('RC2 opt out','0','#1','',0,'',$rc2),
        @('RC2 opt in','1','','',1,'',$rc2),
        @('RC3 keep service','','#1','',1,'',$rc3),
        @('RC3 explicit service','1','#1','',1,'',$rc3),
        @('RC3 no service','','','',0,'',$rc3),
        @('RC3 explicit off','0','','',0,'',$rc3),
        @('RC3 opt out','0','#1','',0,'',$rc3),
        @('RC3 opt in','1','','',1,'',$rc3),
        @('RC4 keep service','','#1','',1,'',$rc4),
        @('RC4 explicit service','1','#1','',1,'',$rc4),
        @('RC4 no service','','','',0,'',$rc4),
        @('RC4 opt out','0','#1','',0,'',$rc4),
        @('RC4 opt in','1','','',1,'',$rc4),
        @('RC5 keep service','','#1','',1,'',$rc5),
        @('RC5 explicit service','1','#1','',1,'',$rc5),
        @('RC5 no service','','','',0,'',$rc5),
        @('RC5 opt out','0','#1','',0,'',$rc5),
        @('RC5 opt in','1','','',1,'',$rc5),
        @('RC6 keep service','','#1','',1,'',$rc6),
        @('RC6 explicit service','1','#1','',1,'',$rc6),
        @('RC6 no service','','','',0,'',$rc6),
        @('RC6 explicit off','0','','',0,'',$rc6),
        @('RC6 opt out','0','#1','',0,'',$rc6),
        @('RC6 opt in','1','','',1,'',$rc6),
        @('opt out','0','#1','old',0), @('opt in','1','','old',1),
        @('legacy app','','','',0,'LumaPair'), @('legacy service','1','','',1,'LumaPair')
    )
    foreach ($case in $cases) {
        $name,$choice,$prior,$old,$expected,$userProduct,$equal = $case
        $session = $installer.OpenPackage($Msi,1)
        try {
            $session.Property('INSTALLSERVICE') = $choice
            $session.Property('SERVICEINSTALLED') = $prior
            $session.Property('OLDERVERSION') = $old
            $unknown = '{12345678-1234-1234-1234-123456789012}'
            foreach ($invalid in $unknown,"$rc2;$unknown","$unknown;$rc2","$preview14;$rc2","$rc1;$rc2","$rc2;$rc2",$rc2.Substring(0,37),
                "$rc3;$unknown","$unknown;$rc3","$rc2;$rc3","$rc3;$rc3",$rc3.Substring(0,37),"$rc4;$unknown","$rc3;$rc4","$rc4;$rc4",$rc4.Substring(0,37),
                "$rc5;$unknown","$rc4;$rc5","$rc5;$rc5",$rc5.Substring(0,37),
                "$rc6;$unknown","$unknown;$rc6","$rc5;$rc6","$rc6;$rc5","$rc6;$rc6",$rc6.Substring(0,37),$public16,$properties.ProductCode) {
                $session.Property('LPEQ') = $invalid
                Assert-Installer ($session.EvaluateCondition($gate.Condition) -eq 0) "must block ambiguous or unknown product $invalid"
            }
            $session.Property('LPEQ') = [string]$equal
            Assert-Installer ($session.EvaluateCondition($gate.Condition) -eq 1) "$name allowed build"
            $session.Property('NEWERVERSION') = $unknown
            Assert-Installer ($session.EvaluateCondition($newerGate.Condition) -eq 0) "$name cannot downgrade a newer product"
            $session.Property('NEWERVERSION') = ''
            Assert-Installer ($session.EvaluateCondition($newerGate.Condition) -eq 1) "$name newer version absent"
            $session.Property('USERPRODUCT') = [string]$userProduct
            foreach ($language in '1049','1033') {
                $session.Property('UserLanguageID') = $language
                $suffix = if ($language -eq '1049') { 'Dlg' } else { 'En' }
                $first = if ($old -or $equal -or $userProduct) { 'Upgrade' } else { 'Welcome' }
                $second = if (($old -or $equal) -and $prior) { 'Keep' } else { 'Service' }
                $actions = @($ui | Where-Object { !$_.Condition -or $session.EvaluateCondition($_.Condition) -eq 1 } | ForEach-Object { $_.Action })
                Assert-Installer (($actions -join ',') -eq "FindRelatedProducts,AppSearch,LaunchConditions,$first$suffix,$second$suffix,CostInitialize,FileCost,CostFinalize,ExecuteAction,MigrateUser,Finish$suffix") "$name UI $language"
            }
            $session.Property('ProgramFiles64Folder') = $costRoot + '\'
            foreach ($step in 'CostInitialize','FileCost','CostFinalize') {
                Assert-Installer ($session.DoAction($step) -eq 1) "$name $step"
            }
            $session.SetInstallLevel(1)
            Assert-Installer ($session.Property('ProgramFiles64Folder').TrimEnd('\') -eq $costRoot) "$name isolated cost root"
            $directory = Join-Path $costRoot 'LumaPair'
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
