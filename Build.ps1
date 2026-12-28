param([switch]$NoMsi, [string]$OutDir = (Join-Path $PSScriptRoot 'dist'), [switch]$TestNativeKeys, [switch]$TestPhonePage)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$work = Join-Path $env:LOCALAPPDATA 'LumaPair-Build'
$null = New-Item -ItemType Directory -Force -Path $work, $OutDir
$OutDir = (Resolve-Path -LiteralPath $OutDir).Path
$icon = Join-Path $work 'LumaPair.ico'
$dialogIcon = Join-Path $work 'Setup.ico'
$gen = Join-Path $work 'Icon.exe'
$ui = Join-Path $work 'Main.xaml.gz'
$tests = Join-Path $work 'Tests.exe'
$exe = Join-Path $OutDir 'LumaPair.exe'
$msi = Join-Path $OutDir 'LumaPair-1.6.0-x64.msi'
$code = @(
    'src\App\Model.cs'
    'src\App\Workspaces.cs'
    'src\Automation\WeeklySchedule.cs'
    'src\Automation\Scenes.cs'
    'src\Hardware\MonitorCommands.cs'
    'src\Hardware\RgbCommands.cs'
    'src\Hardware\ColorSources.cs'
    'src\App\ColorMatch.cs'
    'src\App\PhoneSession.cs'
    'src\UI\PairingQr.cs'
    'src\UI\ColorMatchPanel.cs'
    'src\App\RgbBalance.cs'
    'src\App\RgbTrial.cs'
    'src\UI\RgbCharts.cs'
    'src\UI\RgbEditor.cs'
    'src\UI\MonitorControls.cs'
    'src\UI\WorkspaceEditor.cs'
    'src\UI\ScheduleEditor.cs'
    'src\UI\AutomationEditor.cs'
    'src\App\Calibration.cs'
    'src\App\ProfileFile.cs'
    'src\App\UpdateCheck.cs'
    'src\App\LegacyUpgrade.cs'
    'src\Service\Policy.cs'
    'src\Service\PolicyPipe.cs'
    'src\Service\LumaService.cs'
    'src\App\Localization.cs'
    'src\Automation\Sensors.cs'
    'src\Hardware\Displays.cs'
    'src\Hardware\Probe.cs'
    'src\Hardware\Transport.cs'
    'src\Automation\Engine.cs'
    'src\Automation\AdaptiveSync.cs'
    'src\UI\Theme.cs'
    'src\UI\Interface.cs'
    'src\UI\ProfileActions.cs'
    'src\UI\Modes.cs'
    'src\UI\QuickActions.cs'
    'src\UI\TrayPanel.cs'
    'src\UI\DisplayMap.cs'
    'src\UI\WheelInput.cs'
    'src\UI\Hotkeys.cs'
    'src\UI\ShortcutEditor.cs'
    'src\UI\PowerEditor.cs'
    'src\UI\CalibrationEditor.cs'
    'src\App\Program.cs'
) | ForEach-Object { Join-Path $PSScriptRoot $_ }
$testCode = 'RuleTests.cs','PolicyTests.cs','LegacyUpgradeTests.cs','ControllerTests.cs','PowerTests.cs','DisplaysTests.cs','HotkeyTests.cs','LanguageTests.cs','ThemeTests.cs','ModeShortcutTests.cs','TrayTests.cs','WheelTests.cs','AdaptiveTests.cs','CalibrationTests.cs','ProfileTests.cs','Tests.cs' |
    ForEach-Object { Join-Path $PSScriptRoot ('tests\' + $_) }
$testCode += Join-Path $PSScriptRoot 'tests\ProbeTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\MapTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\ColorSourcesTests.cs'
$testCode += 'PhoneSessionTests.cs','ColorMatchTests.cs','PairingQrTests.cs' |
    ForEach-Object { Join-Path $PSScriptRoot ('tests\' + $_) }
$testCode += 'RgbChartTests.cs','RgbTrialTests.cs','RgbEditorTests.cs' |
    ForEach-Object { Join-Path $PSScriptRoot ('tests\' + $_) }
$testCode += 'MonitorControlTests.cs','WorkspaceTests.cs','ScheduleTests.cs','SceneTests.cs','RgbHardwareTests.cs' |
    ForEach-Object { Join-Path $PSScriptRoot ('tests\' + $_) }
$common = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/warnaserror+','/debug-','/r:System.Management.dll','/r:System.ServiceProcess.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xaml.dll')
$common += '/r:System.Net.Http.dll'
$common += "/resource:$PSScriptRoot\src\UI\PhoneMatch.html,PhoneMatch.html"
$common += 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { '/r:'+(Join-Path $framework ('WPF\'+$_.ToString()+'.dll')) }
& $csc /nologo /optimize+ /r:System.Drawing.dll "/out:$gen" (Join-Path $PSScriptRoot 'assets\Icon.cs')
if ($LASTEXITCODE) {throw 'Icon compiler failed'}
& $gen $icon $dialogIcon
if ($LASTEXITCODE) {throw 'Icon failed'}
$gzip = [IO.Compression.GzipStream]::new([IO.File]::Create($ui),[IO.Compression.CompressionMode]::Compress)
try {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot 'src\UI\Main.xaml'))
    $gzip.Write($bytes,0,$bytes.Length)
} finally { $gzip.Dispose() }
$common += @("/win32icon:$icon",("/win32manifest:"+(Join-Path $PSScriptRoot 'src\App\app.manifest')),"/resource:$ui,ui")
# Validate the complete catalog before embedding its compact UTF-8 payload.
$encoding = [Text.UTF8Encoding]::new($false,$true)
$catalogs = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'locales') -Filter '*.txt' -File
$reference = [IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'locales\en.txt'),$encoding)
$keys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($line in $reference) {
    if (!$keys.Add($line.Substring(5))) { throw "Duplicate English string $line" }
}
foreach ($file in $code) {
    $source = [IO.File]::ReadAllText($file,$encoding)
    foreach ($match in [regex]::Matches($source,'L\.Text\("([^"]+)"\)')) {
        if (!$keys.Contains($match.Groups[1].Value)) { throw "Missing UI text in $file at $($match.Index)" }
    }
}
$layout = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src\UI\Main.xaml'),$encoding)
foreach ($a in $layout.SelectNodes('//@Content|//@Text|//@ToolTip|//@AutomationProperties.Name')) {
    if ($a.Value -cmatch '^[A-Za-z]' -and !$keys.Contains($a.Value)) { throw "Missing XAML text $($a.Value)" }
}
foreach ($file in $catalogs) {
    $entries = [IO.File]::ReadAllLines($file.FullName,$encoding)
    if ($entries.Length -ne $reference.Length) { throw "Incomplete locale $($file.Name)" }
    for ($i = 0; $i -lt $entries.Length; $i++) {
        $id = "S{0:D3}" -f ($i+1)
        if ($entries[$i] -cnotmatch "^$id\t([^\t{}]+)$" -or $Matches[1].Trim() -cne $Matches[1]) {
            throw "Invalid translation $id in $($file.Name)"
        }
        $entries[$i] = $Matches[1]
    }
    $output = Join-Path $work ($file.BaseName + '.gz')
    $gzip = [IO.Compression.GzipStream]::new([IO.File]::Create($output),[IO.Compression.CompressionMode]::Compress)
    try {
        $bytes = $encoding.GetBytes([string]::Join("`n",$entries))
        $gzip.Write($bytes,0,$bytes.Length)
    } finally { $gzip.Dispose() }
    $common += "/resource:$output,locale.$($file.BaseName)"
}
& $csc $common /target:exe /main:LumaPair.Tests "/out:$tests" "/resource:$PSScriptRoot\tests\fixtures\profile-1.4.1.json,legacy-profile" $code $testCode
if ($LASTEXITCODE) {throw 'Test compilation failed'}
if ($TestNativeKeys) { & $tests $work --native-keys }
else { & $tests $work }
if ($LASTEXITCODE) {throw 'Tests failed'}
if ($TestPhonePage) {
    # Use the runner's existing runtime only. Do not fetch packages or install Node.
    $node = Get-Command -Name 'node.exe' -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($node -and [Diagnostics.FileVersionInfo]::GetVersionInfo($node.Source).ProductMajorPart -ge 18) {
        & $node.Source --test (Join-Path $PSScriptRoot 'tests\PhonePageTests.js')
        if ($LASTEXITCODE) {throw 'Phone page tests failed'}
    } else {
        Write-Warning 'Phone page tests skipped. Node.js 18+ is unavailable.'
    }
}
& $csc $common /target:winexe /main:LumaPair.Program "/out:$exe" $code
if ($LASTEXITCODE) {throw 'Release compilation failed'}
if (!$NoMsi) {
    & (Join-Path $PSScriptRoot 'Installer\Build-Msi.ps1') -Exe $exe -Icon $icon -DialogIcon $dialogIcon -Output $msi
    & (Join-Path $PSScriptRoot 'tests\InstallerTests.ps1') -Msi $msi
}
Get-Item -LiteralPath $exe,$icon,$ui | Select-Object Name,Length
Get-FileHash -LiteralPath $exe -Algorithm SHA256
