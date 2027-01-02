# Run in a separate x64 Windows PowerShell 5.1 process after provisioning.
# -VerifiedNode must point into the existing node-vX.Y.Z-win-x64 cache.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$VerifiedNode)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$build = Join-Path $root 'Build.ps1'
. (Join-Path $root 'ci\NodeRuntime.ps1')

if ($VerifiedNode -notmatch '^[A-Za-z]:\\.+\\(node-v(\d+\.\d+\.\d+)-win-x64)\\node\.exe$' -or
    ![IO.File]::Exists($VerifiedNode)) { throw 'Expected a provisioned local Node cache entry.' }
$versionDir = $Matches[1]
$version = $Matches[2]
$cache = Split-Path -Parent (Split-Path -Parent $VerifiedNode)

# The production download branch loads this assembly before creating its client.
# Never turn a missing cache entry into a download during these tests.
function Stop-LumaNodeDownload {
    param([string]$AssemblyName)
    throw 'Unexpected runtime download in an offline test.'
}
Set-Alias -Name Add-Type -Value Stop-LumaNodeDownload -Scope Script

function Assert-PhoneGateFailure {
    param([string]$Case, [string]$Expected, [switch]$Pinned, [switch]$NoPhone, [switch]$RunsFixture)
    $env:LUMAPAIR_TEST_NODE = $Case
    $marker = Join-Path $scratch $Case
    $reason = $null
    $failure = 'no error'
    try {
        # An existing file as parent stops even a regressed gate before compilation.
        & $build -TestPhonePage:(!$NoPhone) -UsePinnedNode:$Pinned -NoMsi -OutDir "$fixture\blocked"
    } catch {
        $reason = $_.Exception.Message
        $failure = "$($_.Exception.GetType().Name) on line $($_.InvocationInfo.ScriptLineNumber)"
    }
    if (!$reason -or $reason -notmatch $Expected -or [IO.File]::Exists($marker) -ne [bool]$RunsFixture -or
        [IO.Directory]::Exists((Join-Path $scratch 'LumaPair-Build'))) {
        throw "Unexpected Node preflight outcome for $Case ($failure)."
    }
    Write-Host "Node preflight rejected $Case as expected."
}

$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$name = 'lp-node-test-' + [Guid]::NewGuid().ToString('N')
$scratch = Join-Path $parent $name
$saved = @{}
$null = New-Item -ItemType Directory -Path $scratch
try {
    foreach ($key in 'LOCALAPPDATA','APPDATA','USERPROFILE','TEMP','TMP','Path','PSModulePath','GITLAB_CI','LUMAPAIR_NODE_CACHE',
        'LUMAPAIR_TEST_NODE','NODE_OPTIONS','NODE_PATH','NODE_COMPILE_CACHE','NODE_V8_COVERAGE') {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key,$null)
    }
    foreach ($key in 'LOCALAPPDATA','APPDATA','USERPROFILE','TEMP','TMP') {
        [Environment]::SetEnvironmentVariable($key,$scratch)
    }
    # Use Windows PowerShell's own hash and signature cmdlets even if launched from pwsh.
    $env:PSModulePath = Join-Path $PSHOME 'Modules'
    # Compile our own tiny console fixture. No downloaded executables or npm.
    $source = Join-Path $scratch 'Probe.cs'
    $fixture = Join-Path $scratch 'node.exe'
    [IO.File]::WriteAllText($source,@'
using System;
using System.IO;
class Probe {
    static int Main(string[] args) {
        string mode = Environment.GetEnvironmentVariable("LUMAPAIR_TEST_NODE");
        File.WriteAllText(Path.Combine(Path.GetTempPath(),mode),"ran");
        if (args.Length != 2 || args[0] != "-p" || args[1] != "process.versions.node") return 2;
        if (mode == "silent") return 0;
        if (mode == "duplicate") { Console.WriteLine("Done\nDone"); return 0; }
        if (mode == "stderr") Console.Error.WriteLine("probe failed");
        Console.WriteLine(mode == "old" ? "23.99.0" : mode == "malformed" ? "unknown" : "24.0.0");
        return mode == "broken" ? 7 : 0;
    }
}
'@)
    $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /target:exe "/out:$fixture" $source
    if ($LASTEXITCODE) { throw 'Node fixture compilation failed.' }

    if (Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue) {
        throw 'Unexpected executable visible with empty PATH.'
    }
    Assert-PhoneGateFailure 'absent' 'Node\.js is required'
    $env:Path = $scratch
    if ((Get-Command node.exe -CommandType Application -ErrorAction Stop).Source -ine $fixture) {
        throw 'Expected only the test fixture on PATH.'
    }
    foreach ($case in 'old','malformed','silent','broken','stderr') {
        Assert-PhoneGateFailure $case 'working Node\.js 24\+' -RunsFixture
    }
    $env:GITLAB_CI = 'true'
    Assert-PhoneGateFailure 'unpinned' 'GitLab CI requires -TestPhonePage -UsePinnedNode'
    Assert-PhoneGateFailure 'skipped' 'GitLab CI requires -TestPhonePage -UsePinnedNode' -NoPhone
    $env:LUMAPAIR_NODE_CACHE = "$scratch\cache/../escape"
    Assert-PhoneGateFailure 'traversal' 'local absolute Node cache' -Pinned
    if (Test-Path -LiteralPath (Join-Path $scratch 'escape')) { throw 'Invalid cache path was used.' }
    $env:LUMAPAIR_NODE_CACHE = Join-Path $scratch 'cache'
    $bad = [IO.Directory]::CreateDirectory((Join-Path $env:LUMAPAIR_NODE_CACHE $versionDir))
    [IO.File]::Copy($fixture,(Join-Path $bad.FullName 'node.exe'))
    Assert-PhoneGateFailure 'corrupt' 'SHA-256 mismatch' -Pinned

    # A damaged CLI may return 0 without executing tests. It must emit
    # exactly one completion summary for each requested suite.
    foreach ($mode in 'silent','duplicate') {
        $env:LUMAPAIR_TEST_NODE = $mode
        $rejected = $false
        try { Invoke-LumaPhoneCheck $fixture '-p process.versions.node' '^Done$' }
        catch {
            if ($_.Exception.Message -notlike 'Missing or duplicate completion report*') { throw }
            $rejected = $true
        }
        if (!$rejected) { throw "Accepted $mode completion report." }
    }

    # Keep the impostor first on PATH. Only execute the verified cache entry.
    $env:LUMAPAIR_TEST_NODE = 'warm'
    $node = Get-LumaPinnedNode -CacheRoot $cache
    if ($node -ine $VerifiedNode) { throw 'Unexpected executable selected from the warm cache.' }
    $reported = Get-LumaNodeVersion -File $node
    if ($reported -cne $version -or [IO.File]::Exists((Join-Path $scratch 'warm'))) {
        throw 'Warm cache did not run the verified version independently of PATH.'
    }
    Write-Host "Node preflight passed 12 rejection cases and verified warm cache $version."
} finally {
    foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key,$saved[$key]) }
    $folder = Get-Item -LiteralPath $scratch -Force
    if ($folder.Parent.FullName -ine $parent -or $folder.Name -cne $name -or
        ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $folder.FullName -Recurse -Force
}
