# Windows PowerShell 5.1. Uses only Windows Installer and the inbox cabinet tools.
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [Parameter(Mandatory=$true)][string]$Icon,
    [string]$DialogIcon = $Icon,
    [Parameter(Mandatory=$true)][string]$Output
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$version = '2.0.0'
# Change ProductCode for major upgrades. Keep the machine component GUIDs
# stable as long as their resources and key paths stay in the same locations.
$productCode = '{BBD4BD52-DC97-403D-A2A4-0592433E1058}'
$upgradeCode = '{6E7575D9-C20F-4D0A-B6C2-793E102EE1E5}'
$componentCode = '{EE89C9E8-165B-485F-A717-E77A074B3277}'
$agentCode = '{994CE6D5-7BB9-4266-A6A2-7E0ED2EDA202}'
$binary = Get-Item -LiteralPath $Exe
$art = Get-Item -LiteralPath $Icon
$dialogArt = Get-Item -LiteralPath $DialogIcon
if ($binary.Name -cne 'LumaPair.exe' -or $art.Extension -ne '.ico' -or
    [IO.Path]::GetExtension($Output) -ne '.msi') { throw 'Expected LumaPair.exe, an ICO and an MSI output path.' }
$info = $binary.VersionInfo
$fv = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart,$info.FileMinorPart,$info.FileBuildPart,$info.FilePrivatePart
if ($fv -ne "$version.20") { throw "Expected LumaPair.exe $version.20, got $fv" }
if ($info.ProductVersion -cne $version) { throw "Expected the stable executable, got $($info.ProductVersion)" }
$label = $version
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output))
$windows = [Environment]::GetFolderPath('System')
$work = Join-Path ([IO.Path]::GetTempPath()) ('LumaPair-msi-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$package = Join-Path $work 'setup.msi'
$cab = Join-Path $work 'app.cab'
$tables = @{_Streams=@('Name','Data')}
$installer = $database = $summary = $null

function Release-InstallerObject($Object) {
    if ($null -ne $Object) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($Object) }
}

function New-InstallerTable([string]$Table, [string]$Columns, [int]$Keys = 1) {
    $fields = @($Columns.Split(',') | ForEach-Object { $_.Trim() })
    $names = @($fields | ForEach-Object { $_.Split(' ')[0] })
    $tables[$Table] = $names
    $definitions = ($fields | ForEach-Object { $_ -replace '^(\w+) ', '`$1` ' }) -join ', '
    $primary = ($names[0..($Keys - 1)] | ForEach-Object { '`' + $_ + '`' }) -join ', '
    $query = 'CREATE TABLE `' + $Table + '` (' + $definitions + ' PRIMARY KEY ' + $primary + ')'
    $view = $database.OpenView($query)
    try { $view.Execute() } finally { $view.Close(); Release-InstallerObject $view }
}

function Add-InstallerRow([string]$Table, [object[]]$Values) {
    $names = $tables[$Table]
    if ($Values.Count -ne $names.Count) { throw "Column count mismatch in $Table" }
    $cols = ($names | ForEach-Object { '`' + $_ + '`' }) -join ','
    $params = (@('?') * $names.Count) -join ','
    $view = $database.OpenView('INSERT INTO `' + $Table + '` (' + $cols + ') VALUES (' + $params + ')')
    $record = $installer.CreateRecord($Values.Count)
    try {
        for ($i = 0; $i -lt $Values.Count; ++$i) {
            $item = $Values[$i]
            if ($null -eq $item) { continue }
            if ($item -is [IO.FileInfo]) { $record.SetStream($i + 1, $item.FullName) }
            elseif ($item -is [int]) { $record.IntegerData($i + 1) = $item }
            else { $record.StringData($i + 1) = [string]$item }
        }
        $view.Execute($record)
    } finally {
        $view.Close()
        Release-InstallerObject $record
        Release-InstallerObject $view
    }
}

function New-InstallerSequence([string]$Name, $Steps) {
    New-InstallerTable $Name 'Action CHAR(72) NOT NULL, Condition CHAR(255), Sequence SHORT'
    foreach ($step in $Steps.GetEnumerator()) {
        $fields = @($step.Value)
        $condition = if ($fields.Count -gt 1) { $fields[1] }
        Add-InstallerRow $Name @($step.Key, $condition, $fields[0])
    }
}

function Add-InstallerDialog([string]$Id, [string]$Title, [string]$Body, [string]$Label, [bool]$AllowCancel, [string]$CancelLabel = 'Отмена') {
    $cancel = if ($AllowCancel) { 'Cancel' } else { 'Proceed' }
    Add-InstallerRow Dialog @($Id,50,50,324,150,3,'LumaPair','Proceed','Proceed',$cancel)
    Add-InstallerRow Control @($Id,'Logo','Icon',16,17,32,32,0x600001,$null,'AppIcon',$null,$null)
    Add-InstallerRow Control @($Id,'Heading','Text',58,16,254,22,3,$null,('{\Heading}' + $Title),$null,$null)
    Add-InstallerRow Control @($Id,'Body','Text',58,43,249,59,3,$null,$Body,$null,$null)
    Add-InstallerRow Control @($Id,'Rule','Line',0,106,324,1,1,$null,$null,$null,$null)
    $x = if ($AllowCancel) { 135 } else { 225 }
    Add-InstallerRow Control @($Id,'Proceed','PushButton',$x,118,84,20,3,$null,$Label,$cancel,$null)
    Add-InstallerRow ControlEvent @($Id,'Proceed','EndDialog','Return','1',1)
    if ($AllowCancel) {
        Add-InstallerRow Control @($Id,'Cancel','PushButton',225,118,84,20,3,$null,$CancelLabel,'Proceed',$null)
        Add-InstallerRow ControlEvent @($Id,'Cancel','EndDialog','Exit','1',1)
    }
}

function Add-ServiceDialog([string]$Id, [bool]$Russian, [bool]$Keep) {
    $default = if ($Keep) { 'Yes' } else { 'No' }
    if ($Russian) {
        $title = if ($Keep) { 'Сохранить службу Windows LumaPair?' } else { 'Установить LumaPair в качестве службы Windows?' }
        $body = 'Служба запускается вместе с Windows. При входе в систему у каждого пользователя появится значок LumaPair в трее. Настройки из приложения применяются сразу.'
        $note = if ($Keep) { 'Если выбрать «Нет», служба LumaPair будет удалена. Приложение и настройки сохранятся.' } else { 'Выберите «Нет», чтобы установить только приложение.' }
        $yes = 'Да'; $no = 'Нет'; $cancel = 'Отмена'
    } else {
        $title = if ($Keep) { 'Keep the LumaPair Windows service?' } else { 'Install LumaPair as a Windows service?' }
        $body = 'The service starts with Windows. When each user signs in, LumaPair opens in the tray and applies their preferences. Changes take effect immediately.'
        $note = if ($Keep) { 'Choosing No removes the LumaPair service and keeps the app and your preferences.' } else { 'Choose No to install only the app.' }
        $yes = 'Yes'; $no = 'No'; $cancel = 'Cancel'
    }
    Add-InstallerRow Dialog @($Id,50,50,360,185,3,'LumaPair',$default,$default,'Cancel')
    Add-InstallerRow Control @($Id,'Logo','Icon',16,17,32,32,0x600001,$null,'AppIcon',$null,$null)
    Add-InstallerRow Control @($Id,'Heading','Text',58,16,288,32,3,$null,('{\Heading}' + $title),$null,$null)
    Add-InstallerRow Control @($Id,'Body','Text',58,49,288,49,3,$null,$body,$null,$null)
    Add-InstallerRow Control @($Id,'Note','Text',58,101,288,36,3,$null,$note,$null,$null)
    Add-InstallerRow Control @($Id,'Rule','Line',0,141,360,1,1,$null,$null,$null,$null)
    Add-InstallerRow Control @($Id,'Yes','PushButton',81,153,84,20,3,$null,$yes,'No',$null)
    Add-InstallerRow Control @($Id,'No','PushButton',171,153,84,20,3,$null,$no,'Cancel',$null)
    Add-InstallerRow Control @($Id,'Cancel','PushButton',261,153,84,20,3,$null,$cancel,'Yes',$null)
    Add-InstallerRow ControlEvent @($Id,'Yes','[INSTALLSERVICE]','1','1',1)
    Add-InstallerRow ControlEvent @($Id,'No','[INSTALLSERVICE]','0','1',1)
    foreach ($choice in 'Yes','No') {
        Add-InstallerRow ControlEvent @($Id,$choice,'EndDialog','Return','1',2)
    }
    Add-InstallerRow ControlEvent @($Id,'Cancel','EndDialog','Exit','1',1)
}

try {
    & (Join-Path $windows 'makecab.exe') /D CompressionType=LZX /D CompressionMemory=21 $binary.FullName $cab | Out-Null
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $cab)) { throw 'makecab failed' }
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.OpenDatabase($package,3)
    [IO.File]::WriteAllText((Join-Path $work 'code.idt'),"`r`n`r`n1251`t_ForceCodepage`r`n",[Text.Encoding]::ASCII)
    $database.Import($work,'code.idt')
    $summary = $database.SummaryInformation(20)
    $summary.Property(1) = 1251
    $summary.Property(2) = 'Installation Database'
    $summary.Property(3) = 'LumaPair'
    $summary.Property(4) = 'LumaPair'
    $summary.Property(7) = 'x64;1049'
    $summary.Property(9) = [guid]::NewGuid().ToString('B').ToUpperInvariant()
    $summary.Property(14) = 500
    $summary.Property(15) = 2     # compressed media, machine installation may elevate
    $summary.Property(18) = 'LumaPair MSI Builder'
    $summary.Property(19) = 2
    $summary.Persist()
    Release-InstallerObject $summary
    $summary = $null

    New-InstallerTable Property 'Property CHAR(72) NOT NULL, Value CHAR(0) NOT NULL LOCALIZABLE'
    $properties = [ordered]@{
        ProductName='LumaPair'; ProductLanguage='1049'; ProductVersion=$version
        Manufacturer='LumaPair'; ProductCode=$productCode; UpgradeCode=$upgradeCode
        ARPPRODUCTICON='LumaPair.ico'; ARPNOMODIFY='1'; INSTALLLEVEL='1'
        ALLUSERS='1'; DefaultUIFont='Body'
        SecureCustomProperties='OLDERVERSION;LPEQ;NEWERVERSION;INSTALLSERVICE;SERVICEINSTALLED'
        MSIRESTARTMANAGERCONTROL='DisableShutdown'
    }
    foreach ($property in $properties.GetEnumerator()) {
        Add-InstallerRow Property @($property.Key,$property.Value)
    }

    New-InstallerTable Upgrade 'UpgradeCode CHAR(38) NOT NULL, VersionMin CHAR(20), VersionMax CHAR(20), Language CHAR(255), Attributes SHORT NOT NULL, Remove CHAR(255), ActionProperty CHAR(72) NOT NULL' 5
    # MSI ignores prerelease labels. Isolate equal versions with both bounds
    # inclusive and permit only a single known earlier prerelease, never an
    # ambiguous list that could include a stable or newer build.
    # The first machine package is 1.2.0. The user process migrates older
    # per-user packages after this transaction has succeeded.
    Add-InstallerRow Upgrade @($upgradeCode,'1.1.0',$version,$null,0,$null,'OLDERVERSION')
    Add-InstallerRow Upgrade @($upgradeCode,$version,$version,$null,768,$null,'LPEQ')
    Add-InstallerRow Upgrade @($upgradeCode,$version,$null,$null,2,$null,'NEWERVERSION')
    New-InstallerTable LaunchCondition 'Condition CHAR(255) NOT NULL, Description CHAR(255) NOT NULL LOCALIZABLE'
    # Lowercase p keeps these properties private. All 20 prerelease codes
    # fit into the 255-character condition using the short property names.
    $prereleases = @(
        '{8E3CF98C-B85B-46FC-A994-E3565C5238DB}'
        '{726D0526-B871-401D-91E1-8559A881645B}'
        '{DB050B54-0DC1-4057-8822-F04C0A73B9B2}'
        '{EE964FBE-1DFD-4881-9004-9BFE91CB88DF}'
        '{EF08F56D-0501-4971-A635-D789F9C87E9C}'
        '{B16C109D-7C8F-46B7-BCF1-663E2DFE8BB0}'
        '{715604BC-9F7F-420B-BB6A-A53B00646868}'
        '{36E72919-05DA-472E-8B09-FB57FBCD8416}'
        '{C2AD2149-492C-4D81-8471-9706B59AE3D7}'
        '{CD0A2B2A-D593-49DC-96E8-F4FDB8C370C5}'
        '{DCB120FF-0FF5-4A62-AB89-E498BC1AF915}'
        '{BAEA81D7-D45E-48BA-8CBB-B7655FFA6685}'
        '{EE4E680A-B3A2-4B3A-890A-CF8B6FB27C9E}'
        '{F6B94DCD-47DA-4A00-A67B-356CE3640FF9}'
        '{EC643732-4B7C-4033-B983-F3BFE95E8132}' # RC1
        '{BD194A2F-1DE2-4848-9237-12D8945667C4}' # RC2
        '{A3BDC868-3461-4D1F-AD36-FCF2A922E995}' # RC3
        '{3C7BD61B-C793-4738-9674-774A00A0E075}' # RC4
        '{29BA6C2F-7769-4E93-923C-406FE8A07F14}' # RC5
        '{C52718FA-38C3-4E20-8908-65150CAFDEFC}' # RC6
    )
    $knownBuild = 'Installed OR NOT LPEQ'
    for ($i=0; $i -lt $prereleases.Count; $i++) {
        $key = 'p' + ($i+1)
        Add-InstallerRow Property @($key,$prereleases[$i])
        $knownBuild += " OR LPEQ=$key"
    }
    if ($knownBuild.Length -gt 255) { throw 'Prerelease upgrade condition exceeds the MSI column width.' }
    Add-InstallerRow LaunchCondition @($knownBuild,'Another build of LumaPair is installed. Установлена другая сборка LumaPair.')
    Add-InstallerRow LaunchCondition @('Installed OR NOT NEWERVERSION','A newer LumaPair version is already installed. Уже установлена более новая версия LumaPair.')
    Add-InstallerRow LaunchCondition @('ALLUSERS = "1"','Install LumaPair for all users. Установите LumaPair для всех пользователей.')
    Add-InstallerRow LaunchCondition @('Installed OR NOT INSTALLSERVICE OR INSTALLSERVICE = "0" OR INSTALLSERVICE = "1"','INSTALLSERVICE must be 0 or 1. Укажите INSTALLSERVICE=0 или INSTALLSERVICE=1.')
    New-InstallerTable Directory 'Directory CHAR(72) NOT NULL, Directory_Parent CHAR(72), DefaultDir CHAR(255) NOT NULL LOCALIZABLE'
    Add-InstallerRow Directory @('TARGETDIR',$null,'SourceDir')
    Add-InstallerRow Directory @('ProgramFiles64Folder','TARGETDIR','.')
    Add-InstallerRow Directory @('ProgramMenuFolder','TARGETDIR','.')
    Add-InstallerRow Directory @('AppDir','ProgramFiles64Folder','LumaPair')

    # RegLocator 18 reads a raw value from the 64-bit registry view. DWORD 1
    # is returned as "#1". Only an existing machine installation can opt in
    # implicitly. An explicit choice wins on a major upgrade.
    New-InstallerTable Signature 'Signature CHAR(72) NOT NULL, FileName CHAR(255) NOT NULL LOCALIZABLE, MinVersion CHAR(20), MaxVersion CHAR(20), MinSize LONG, MaxSize LONG, MinDate LONG, MaxDate LONG, Languages CHAR(255)'
    New-InstallerTable RegLocator 'Signature_ CHAR(72) NOT NULL, Root SHORT NOT NULL, Key CHAR(255) NOT NULL, Name CHAR(255), Type SHORT'
    Add-InstallerRow RegLocator @('ServiceMarker',2,'Software\LumaPair','ServiceMode',18)
    # The packed 1.1.0 per-user ProductCode is a greeting hint only.
    # Migration independently verifies the old product, context and paths.
    Add-InstallerRow RegLocator @('LegacyMarker',1,'Software\Microsoft\Installer\Products\F3721B06D7F5B0147B9A66FB652D8354','ProductName',18)
    New-InstallerTable AppSearch 'Property CHAR(72) NOT NULL, Signature_ CHAR(72) NOT NULL' 2
    Add-InstallerRow AppSearch @('SERVICEINSTALLED','ServiceMarker')
    Add-InstallerRow AppSearch @('USERPRODUCT','LegacyMarker')
    $useService = '(NOT Installed AND INSTALLSERVICE = "1") OR (SERVICEINSTALLED = "#1" AND (Installed OR ((OLDERVERSION OR LPEQ) AND NOT INSTALLSERVICE)))'

    New-InstallerTable Component 'Component CHAR(72) NOT NULL, ComponentId CHAR(38), Directory_ CHAR(72) NOT NULL, Attributes SHORT NOT NULL, Condition CHAR(255), KeyPath CHAR(72)'
    Add-InstallerRow Component @('Application',$componentCode,'AppDir',256,$null,'LumaPair.exe')
    Add-InstallerRow Component @('ServiceAgent',$agentCode,'AppDir',260,$useService,'Mode')
    New-InstallerTable Feature 'Feature CHAR(38) NOT NULL, Feature_Parent CHAR(38), Title CHAR(64) LOCALIZABLE, Description CHAR(255) LOCALIZABLE, Display SHORT, Level SHORT NOT NULL, Directory_ CHAR(72), Attributes SHORT NOT NULL'
    Add-InstallerRow Feature @('Main',$null,'LumaPair',$null,1,1,'AppDir',8)
    New-InstallerTable FeatureComponents 'Feature_ CHAR(38) NOT NULL, Component_ CHAR(72) NOT NULL' 2
    Add-InstallerRow FeatureComponents @('Main','Application')
    Add-InstallerRow FeatureComponents @('Main','ServiceAgent')
    New-InstallerTable File 'File CHAR(72) NOT NULL, Component_ CHAR(72) NOT NULL, FileName CHAR(255) NOT NULL LOCALIZABLE, FileSize LONG NOT NULL, Version CHAR(72), Language CHAR(20), Attributes SHORT, Sequence SHORT NOT NULL'
    Add-InstallerRow File @('LumaPair.exe','Application','LumaPair.exe',[int]$binary.Length,$fv,$null,512,1)
    New-InstallerTable Media 'DiskId SHORT NOT NULL, LastSequence SHORT NOT NULL, DiskPrompt CHAR(64) LOCALIZABLE, Cabinet CHAR(255), VolumeLabel CHAR(32), Source CHAR(72)'
    Add-InstallerRow Media @(1,1,$null,'#app.cab',$null,$null)
    Add-InstallerRow _Streams @('app.cab',(Get-Item -LiteralPath $cab))

    # Non-advertised shortcut uses the icon embedded in the target EXE.
    # The separate .ico is used by Installed apps and the wizard.
    New-InstallerTable Icon 'Name CHAR(72) NOT NULL, Data OBJECT NOT NULL'
    Add-InstallerRow Icon @('LumaPair.ico',$art)
    New-InstallerTable Shortcut 'Shortcut CHAR(72) NOT NULL, Directory_ CHAR(72) NOT NULL, Name CHAR(128) NOT NULL LOCALIZABLE, Component_ CHAR(72) NOT NULL, Target CHAR(72) NOT NULL, Arguments CHAR(255), Description CHAR(255) LOCALIZABLE, Hotkey SHORT, Icon_ CHAR(72), IconIndex SHORT, ShowCmd SHORT, WkDir CHAR(72)'
    Add-InstallerRow Shortcut @('Launch','ProgramMenuFolder','LumaPair','Application','[#LumaPair.exe]',$null,'LumaPair',$null,$null,$null,1,'AppDir')

    # Never change a user's preferences or startup choice from the elevated
    # installer. Only service mode needs the machine-wide interactive agent.
    New-InstallerTable Registry 'Registry CHAR(72) NOT NULL, Root SHORT NOT NULL, Key CHAR(255) NOT NULL LOCALIZABLE, Name CHAR(255) LOCALIZABLE, Value CHAR(0) LOCALIZABLE, Component_ CHAR(72) NOT NULL'
    Add-InstallerRow Registry @('Mode',2,'Software\LumaPair','ServiceMode','#1','ServiceAgent')
    Add-InstallerRow Registry @('Agent',2,'Software\Microsoft\Windows\CurrentVersion\Run','LumaPairAgent','"[#LumaPair.exe]" --tray','ServiceAgent')

    # ServiceInstall must use the EXE key path. Gate that action on the
    # optional component and attach the SCM controls directly to that component.
    New-InstallerTable ServiceInstall 'ServiceInstall CHAR(72) NOT NULL, Name CHAR(255) NOT NULL, DisplayName CHAR(255) LOCALIZABLE, ServiceType LONG NOT NULL, StartType LONG NOT NULL, ErrorControl LONG NOT NULL, LoadOrderGroup CHAR(255), Dependencies CHAR(255), StartName CHAR(255), Password CHAR(255), Arguments CHAR(255), Component_ CHAR(72) NOT NULL, Description CHAR(255) LOCALIZABLE'
    Add-InstallerRow ServiceInstall @('Controller','LumaPair','LumaPair',16,2,32769,$null,$null,'NT AUTHORITY\LocalService',$null,'--service','Application','Coordinates LumaPair display rules for the active Windows session.')
    New-InstallerTable ServiceControl 'ServiceControl CHAR(72) NOT NULL, Name CHAR(255) NOT NULL, Event SHORT NOT NULL, Arguments CHAR(255), Wait SHORT, Component_ CHAR(72) NOT NULL'
    # Stop/start during install and repair, stop/delete during removal. Wait for SCM.
    Add-InstallerRow ServiceControl @('Controller','LumaPair',163,$null,1,'ServiceAgent')
    New-InstallerTable CustomAction 'Action CHAR(72) NOT NULL, Type SHORT NOT NULL, Source CHAR(72), Target CHAR(0)'
    # Type 18 executes a file from the installed package. Wait for migration
    # in the interactive user's context. First launch retries if necessary.
    Add-InstallerRow CustomAction @('MigrateUser',82,'LumaPair.exe','--migrate')

    New-InstallerTable Binary 'Name CHAR(72) NOT NULL, Data OBJECT NOT NULL'
    Add-InstallerRow Binary @('AppIcon',$dialogArt)
    New-InstallerTable TextStyle 'TextStyle CHAR(72) NOT NULL, FaceName CHAR(32) NOT NULL LOCALIZABLE, Size SHORT NOT NULL, Color LONG, StyleBits SHORT'
    Add-InstallerRow TextStyle @('Body','Segoe UI',9,$null,0)
    Add-InstallerRow TextStyle @('Heading','Segoe UI',13,$null,1)
    New-InstallerTable Dialog 'Dialog CHAR(72) NOT NULL, HCentering SHORT NOT NULL, VCentering SHORT NOT NULL, Width SHORT NOT NULL, Height SHORT NOT NULL, Attributes LONG, Title CHAR(128) LOCALIZABLE, Control_First CHAR(50) NOT NULL, Control_Default CHAR(50), Control_Cancel CHAR(50)'
    New-InstallerTable Control 'Dialog_ CHAR(72) NOT NULL, Control CHAR(50) NOT NULL, Type CHAR(20) NOT NULL, X SHORT NOT NULL, Y SHORT NOT NULL, Width SHORT NOT NULL, Height SHORT NOT NULL, Attributes LONG, Property CHAR(50), Text CHAR(0) LOCALIZABLE, Control_Next CHAR(50), Help CHAR(50) LOCALIZABLE' 2
    New-InstallerTable ControlEvent 'Dialog_ CHAR(72) NOT NULL, Control_ CHAR(50) NOT NULL, Event CHAR(50) NOT NULL, Argument CHAR(255) NOT NULL, Condition CHAR(255), Ordering SHORT' 5
    $ru = 'Установка для всех пользователей требует прав администратора. Если LumaPair запущена, выберите «Выйти» в меню значка в трее. Настройки сохранятся.'
    $en = 'Installation for all users requires administrator permission. If LumaPair is running, right-click its tray icon and choose Quit. Your settings will be kept.'
    Add-InstallerDialog 'WelcomeDlg' "Установить LumaPair $($label)?" $ru 'Далее' $true
    Add-InstallerDialog 'UpgradeDlg' "Обновить LumaPair до $($label)?" $ru 'Далее' $true
    Add-InstallerDialog 'WelcomeEn' "Install LumaPair $($label)?" $en 'Next' $true 'Cancel'
    Add-InstallerDialog 'UpgradeEn' "Update LumaPair to $($label)?" $en 'Next' $true 'Cancel'
    Add-ServiceDialog 'ServiceDlg' $true $false
    Add-ServiceDialog 'ServiceEn' $false $false
    Add-ServiceDialog 'KeepDlg' $true $true
    Add-ServiceDialog 'KeepEn' $false $true
    Add-InstallerDialog 'FinishDlg' "LumaPair $label" 'Установка завершена. Запустите LumaPair из меню «Пуск».' 'Готово' $false
    Add-InstallerDialog 'FinishEn' "LumaPair $label" 'Installation complete. Open LumaPair from the Start menu.' 'Finish' $false 'Cancel'

    $install = 'NOT Installed AND NOT REMOVE'
    $upgrade = '(OLDERVERSION OR LPEQ OR USERPRODUCT = "LumaPair")'
    $keep = '((OLDERVERSION OR LPEQ) AND SERVICEINSTALLED = "#1")'
    New-InstallerSequence InstallUISequence ([ordered]@{
        FindRelatedProducts=25; AppSearch=50; LaunchConditions=100
        WelcomeDlg=@(600,"$install AND NOT $upgrade AND UserLanguageID = 1049")
        WelcomeEn=@(601,"$install AND NOT $upgrade AND UserLanguageID <> 1049")
        UpgradeDlg=@(610,"$install AND $upgrade AND UserLanguageID = 1049")
        UpgradeEn=@(611,"$install AND $upgrade AND UserLanguageID <> 1049")
        ServiceDlg=@(620,"$install AND NOT $keep AND UserLanguageID = 1049")
        ServiceEn=@(621,"$install AND NOT $keep AND UserLanguageID <> 1049")
        KeepDlg=@(630,"$install AND $keep AND UserLanguageID = 1049")
        KeepEn=@(631,"$install AND $keep AND UserLanguageID <> 1049")
        CostInitialize=800; FileCost=900; CostFinalize=1000; ExecuteAction=1300
        MigrateUser=@(1310,$install)
        FinishDlg=@(1320,"$install AND UserLanguageID = 1049")
        FinishEn=@(1321,"$install AND UserLanguageID <> 1049")
    })
    New-InstallerSequence InstallExecuteSequence ([ordered]@{
        FindRelatedProducts=25; AppSearch=50; LaunchConditions=100; CostInitialize=800; FileCost=900
        CostFinalize=1000; InstallValidate=1400; InstallInitialize=1500
        RemoveExistingProducts=1501; ProcessComponents=1600; UnpublishFeatures=1800
        StopServices=1900; DeleteServices=2000; RemoveRegistryValues=2600
        RemoveShortcuts=3200; RemoveFiles=3500; RemoveFolders=3600; InstallFiles=4000
        CreateShortcuts=4500; WriteRegistryValues=5000
        InstallServices=@(5800,'$ServiceAgent = 3'); StartServices=5900
        RegisterUser=6000; RegisterProduct=6100
        PublishFeatures=6300; PublishProduct=6400; InstallFinalize=6600
    })
    New-InstallerSequence AdminUISequence ([ordered]@{
        CostInitialize=800; FileCost=900; CostFinalize=1000; ExecuteAction=1300
    })
    New-InstallerSequence AdminExecuteSequence ([ordered]@{
        CostInitialize=800; FileCost=900; CostFinalize=1000; InstallValidate=1400
        InstallInitialize=1500; InstallAdminPackage=3900; InstallFiles=4000; InstallFinalize=6600
    })
    $database.Commit()
    Release-InstallerObject $database
    $database = $null
    $database = $installer.OpenDatabase($package,0)
    # Read through the public COM interface in binary mode (one byte per BSTR
    # character). Compare every stream and extract the actual packaged CAB.
    $streams = [ordered]@{'app.cab'=$cab; 'Icon.LumaPair.ico'=$art.FullName; 'Binary.AppIcon'=$dialogArt.FullName}
    foreach ($entry in $streams.GetEnumerator()) {
        $view = $database.OpenView('SELECT `Data` FROM `_Streams` WHERE `Name` = ''' + $entry.Key + '''')
        $row = $null
        try {
            $view.Execute()
            $row = $view.Fetch()
            if (!$row -or $row.DataSize(1) -ne (Get-Item -LiteralPath $entry.Value).Length) {
                throw "Missing or truncated stream $($entry.Key)"
            }
            $bytes = [Text.Encoding]::GetEncoding(28591).GetBytes($row.ReadStream(1,$row.DataSize(1),1))
            $hash = [Security.Cryptography.SHA256]::Create()
            try { $digest = [BitConverter]::ToString($hash.ComputeHash($bytes)).Replace('-','') }
            finally { $hash.Dispose() }
            if ($digest -ne (Get-FileHash -LiteralPath $entry.Value).Hash) { throw "Invalid stream $($entry.Key)" }
            if ($entry.Key -eq 'app.cab') { [IO.File]::WriteAllBytes($cab,$bytes) }
        } finally {
            Release-InstallerObject $row
            $view.Close()
            Release-InstallerObject $view
        }
    }
    & (Join-Path $windows 'expand.exe') '-R' '-F:*' $cab $work | Out-Null
    if ($LASTEXITCODE -ne 0 -or
        (Get-FileHash -LiteralPath (Join-Path $work 'LumaPair.exe')).Hash -ne
        (Get-FileHash -LiteralPath $binary.FullName).Hash) { throw 'Cabinet payload mismatch' }


    [IO.File]::Copy($package,$Output,$true)
    Get-FileHash -LiteralPath $Output -Algorithm SHA256
} finally {
    Release-InstallerObject $summary
    Release-InstallerObject $database
    Release-InstallerObject $installer
    # Only files made above, never recursive removal.
    foreach ($name in 'LumaPair.exe','app.cab','code.idt','setup.msi') {
        $file = Join-Path $work $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file -Force }
    }
    [IO.Directory]::Delete($work,$false)
}
