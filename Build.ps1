param([switch]$NoMsi, [string]$OutDir = (Join-Path $PSScriptRoot 'dist'), [switch]$TestNativeKeys,
    [switch]$TestPhonePage, [switch]$UsePinnedNode)
$ErrorActionPreference = 'Stop'
if ($env:GITLAB_CI -eq 'true' -and (!$UsePinnedNode -or !$TestPhonePage)) {
    throw 'GitLab CI requires -TestPhonePage -UsePinnedNode.'
}
if ($UsePinnedNode -and !$TestPhonePage) { throw 'Use -UsePinnedNode with -TestPhonePage.' }
if ($TestPhonePage) {
    . (Join-Path $PSScriptRoot 'ci\NodeRuntime.ps1')
    if ($UsePinnedNode) {
        Write-LumaNodeInventory -Stage 'build'
        $cache = if ($env:LUMAPAIR_NODE_CACHE) { $env:LUMAPAIR_NODE_CACHE }
                 else { Join-Path $env:LOCALAPPDATA 'LumaPair-Build-Node' }
        $node = Get-LumaPinnedNode -CacheRoot $cache
    } else {
        $found = Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (!$found) { throw 'Node.js is required for -TestPhonePage. Use -UsePinnedNode to install the verified runtime.' }
        $node = $found.Source
    }
    Write-Host 'Checking executable Node.js version.'
    $runtime = Get-LumaNodeVersion -File $node
    Write-Host "Phone checks required. Node.js $runtime."
    if ($UsePinnedNode) {
        $flags = '-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File .\tests\NodeRuntimeTests.ps1 -VerifiedNode "' + $node + '"'
        $check = Invoke-LumaBuildProcess (Join-Path $PSHOME 'powershell.exe') $flags 120
        Write-Host $check.Output
        if ($check.ErrorText) { [Console]::Error.WriteLine($check.ErrorText) }
        $summary = "Node preflight passed 12 rejection cases and verified warm cache $runtime."
        $reports = @($check.Output -split '\r?\n' | Where-Object { $_ -clike 'Node preflight passed*' })
        if ($check.Code -ne 0 -or $check.ErrorText -or $reports.Count -ne 1 -or $reports[0] -cne $summary) {
            throw 'Node runtime preflight tests failed or did not complete.'
        }
    }
}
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
$msi = Join-Path $OutDir 'LumaPair-2.0.0-x64.msi'
$code = @(
    'src\App\Model.cs'
    'src\App\Workspaces.cs'
    'src\Automation\WeeklySchedule.cs'
    'src\Automation\Scenes.cs'
    'src\Hardware\MonitorCommands.cs'
    'src\Hardware\RgbCommands.cs'
    'src\Hardware\GpuColor.cs'
    'src\App\WindowsBalance.cs'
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
    'src\App\BrightnessFit.cs'
    'src\Hardware\BrightnessFacts.cs'
    'src\UI\BrightnessCards.cs'
    'src\UI\BrightnessMatch.cs'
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
$testCode += Join-Path $PSScriptRoot 'tests\BrightnessFactsTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\BrightnessFitTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\MeasuredCurveTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\MapTests.cs'
$testCode += Join-Path $PSScriptRoot 'tests\ProcessTests.cs'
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
    $plan = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'tests\PhonePlan.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($plan.page.Count -lt 65 -or $plan.checks.Count -lt 5) { throw 'Incomplete phone test plan.' }
    Invoke-LumaPhoneCheck $node 'site/test-approval.mjs' @(
        '^Pages approval passed one accepted bundle and 34 rejection cases\.$')
    Invoke-LumaPhoneCheck $node 'site/test-versions.mjs' @(
        '^v1\.6\.0 Passed 12 bilingual guide pages, metadata, alternate language routes, links and images\.$',
        '^v2\.0\.0 Passed 12 bilingual guide pages, metadata, alternate language routes, links and images\.$',
        '^Passed both language demos, release isolation and 12 additional invalid releases\.$')
    Invoke-LumaPhoneCheck $node 'tests/PhoneSuite.js' @(
        ('^Phone page: ' + $plan.page.Count + ' fixtures passed, 0 skipped/todo\.$'),
        ('^Phone contracts: ' + $plan.checks.Count + ' fixtures passed, 0 skipped/todo\.$'))
    # Generate test images in memory without contacting devices or a LAN.
    Invoke-LumaPhoneCheck $node 'tests/PhoneLab.js --strict --details' '^Strict default: 160 scenes, 96 usable, 64 negative, 0 errors, seed 0\.$'
    Invoke-LumaPhoneCheck $node 'tests/PhoneLab.js --camera --strict --details' '^Strict camera: 18 scenes, 6 usable, 12 negative, 0 errors, seed 0\.$'
    Invoke-LumaPhoneCheck $node 'tests/PhoneLab.js --large --strict --details' '^Strict large: 12 scenes, 8 usable, 4 negative, 0 errors, seed 0\.$'
}
& $csc $common /target:winexe /main:LumaPair.Program "/out:$exe" $code
if ($LASTEXITCODE) {throw 'Release compilation failed'}
if (!$NoMsi) {
    & (Join-Path $PSScriptRoot 'tests\ServiceGuardTests.ps1')
    & (Join-Path $PSScriptRoot 'Installer\Build-Msi.ps1') -Exe $exe -Icon $icon -DialogIcon $dialogIcon -Output $msi
    & (Join-Path $PSScriptRoot 'tests\InstallerTests.ps1') -Msi $msi
    & (Join-Path $PSScriptRoot 'tests\LabTests.ps1') -Msi $msi
    & (Join-Path $PSScriptRoot 'tests\LabInputTests.ps1') -Msi $msi -Exe $exe
}
Get-Item -LiteralPath $exe,$icon,$ui | Select-Object Name,Length
Get-FileHash -LiteralPath $exe -Algorithm SHA256
