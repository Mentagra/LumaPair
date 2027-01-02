# Standalone x64 runtime. Update the version and digest together using the
# win-x64/node.exe entry in https://nodejs.org/dist/v24.24.0/SHASUMS256.txt.
# This script is loaded only by the build. Nothing is packed into the MSI.
function Assert-LumaNodeFile {
    param([Parameter(Mandatory)][string]$File, [Parameter(Mandatory)][string]$Expected)
    $item = Get-Item -LiteralPath $File -Force -ErrorAction Stop
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Refusing a linked Node runtime or directory.'
    }
    if ((Get-FileHash -LiteralPath $File -Algorithm SHA256 -ErrorAction Stop).Hash -ine $Expected) {
        throw 'Node SHA-256 mismatch. Refusing to execute this file. Check the project runtime cache.'
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $File -ErrorAction Stop
    if ($signature.Status -ne 'Valid' -or $null -eq $signature.SignerCertificate -or
        $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -cne 'OpenJS Foundation') {
        throw "Node Authenticode verification failed ($($signature.Status)). Expected OpenJS Foundation."
    }
}

function Get-LumaPinnedNode {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$CacheRoot)
    $ErrorActionPreference = 'Stop'
    $version = '24.24.0'
    $digest = '48d1892809ac34d21aed7b21b3fbf6d6a4273b34a6637215e02f2d8fcefcb38e'
    if (![Environment]::Is64BitProcess -or $env:PROCESSOR_ARCHITECTURE -ine 'AMD64' -or
        [Environment]::OSVersion.Platform -ne 'Win32NT') { throw 'The pinned Node runtime requires Windows x64.' }
    if ($CacheRoot -notmatch '^[A-Za-z]:\\' -or $CacheRoot -match '/|(^|\\)\.\.?(\\|$)' -or
        [IO.Path]::GetFullPath($CacheRoot) -ine $CacheRoot) {
        throw 'Expected a local absolute Node cache path.'
    }
    for ($parent = [IO.DirectoryInfo]::new($CacheRoot); $null -ne $parent; $parent = $parent.Parent) {
        if ($parent.Exists -and ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing a linked Node cache directory.'
        }
    }
    $directory = Join-Path $CacheRoot "node-v$version-win-x64"
    foreach ($folder in $CacheRoot,$directory) {
        $entry = [IO.Directory]::CreateDirectory($folder)
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Refusing a linked Node cache directory.'
        }
    }
    $node = Join-Path $directory 'node.exe'
    if (Test-Path -LiteralPath $node) {
        $origin = 'cache'
    } else {
        $origin = 'download'
        # No MSI, npm, PATH edits, elevated shell or code from an unverified file.
        # A failed transfer must never create a usable cache entry.
        $uri = "https://nodejs.org/dist/v$version/win-x64/node.exe"
        Add-Type -AssemblyName System.Net.Http
        $handler = [Net.Http.HttpClientHandler]::new()
        $handler.AllowAutoRedirect = $false
        $handler.UseCookies = $false
        $http = [Net.Http.HttpClient]::new($handler)
        $http.Timeout = [TimeSpan]::FromSeconds(150)
        $http.MaxResponseContentBufferSize = 134217728
        $partial = Join-Path $directory ("fetch-" + [Guid]::NewGuid().ToString('N') + '.exe')
        try {
            Write-Host "Installing project-local Node.js $version from nodejs.org (win-x64)."
            $bytes = $http.GetByteArrayAsync($uri).GetAwaiter().GetResult()
            [IO.File]::WriteAllBytes($partial,$bytes)
            Assert-LumaNodeFile -File $partial -Expected $digest
            # Concurrent jobs may have installed the same version meanwhile.
            try { [IO.File]::Move($partial,$node) }
            catch [IO.IOException] { if (![IO.File]::Exists($node)) { throw } }
        } finally {
            $http.Dispose()
            if ([IO.File]::Exists($partial)) { [IO.File]::Delete($partial) }
        }
    }
    Assert-LumaNodeFile -File $node -Expected $digest
    Write-Host "Node.js $version source=$origin SHA-256 verified, Authenticode valid (OpenJS Foundation)."
    return $node
}

function Invoke-LumaBuildProcess {
    param([string]$File, [string]$Arguments, [int]$Seconds)
    # Do not let Windows PowerShell capture a console program via its
    # interactive native-command adapter on a headless scheduled task.
    $start = [Diagnostics.ProcessStartInfo]::new($File,$Arguments)
    $start.WorkingDirectory = Split-Path -Parent $PSScriptRoot
    foreach ($name in 'NODE_OPTIONS','NODE_PATH','NODE_COMPILE_CACHE','NODE_V8_COVERAGE') {
        $start.EnvironmentVariables.Remove($name)
    }
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $probe = [Diagnostics.Process]::Start($start)
    try {
        $probe.StandardInput.Close()
        $stdout = $probe.StandardOutput.ReadToEndAsync()
        $stderr = $probe.StandardError.ReadToEndAsync()
        if (!$probe.WaitForExit(1000 * $Seconds)) {
            $probe.Kill()
            throw "Node.js timed out after $Seconds seconds."
        }
        if (!$stdout.Wait(15000) -or !$stderr.Wait(15000)) {
            throw 'Build process exited without closing its output streams.'
        }
        return [pscustomobject]@{ Code=$probe.ExitCode; Output=$stdout.GetAwaiter().GetResult().Trim()
            ErrorText=$stderr.GetAwaiter().GetResult().Trim() }
    } finally {
        $probe.Dispose()
    }
}

function Get-LumaNodeVersion {
    param([Parameter(Mandatory)][string]$File)
    $result = Invoke-LumaBuildProcess $File '-p process.versions.node' 20
    if ($result.Code -ne 0 -or $result.ErrorText -or
        $result.Output -notmatch '^\d+\.\d+\.\d+$' -or ([version]$result.Output).Major -lt 24) {
        throw "Phone tests require a working Node.js 24+ runtime (exit $($result.Code)). Use -UsePinnedNode."
    }
    return $result.Output
}

function Invoke-LumaPhoneCheck {
    param([string]$File, [string]$Arguments, [string[]]$Reports)
    Write-Host "Running $Arguments"
    $result = Invoke-LumaBuildProcess $File $Arguments 360
    if ($result.Output) { Write-Host $result.Output }
    if ($result.ErrorText) { [Console]::Error.WriteLine($result.ErrorText) }
    if ($result.Code -ne 0 -or $result.ErrorText) { throw "Phone check failed ($($result.Code)): $Arguments" }
    if ($Arguments -ceq 'tests/PhoneSuite.js' -and @($result.Output -split '\r?\n').Count -ne 2) {
        throw 'Expected exactly one page report and one contract report.'
    }
    if ($Arguments -like 'tests/PhoneLab.js *' -and
        @($result.Output -split '\r?\n' | Where-Object { $_ -cmatch '^Strict ' }).Count -ne 1) {
        throw 'Expected exactly one scene report.'
    }
    foreach ($report in $Reports) {
        if (@($result.Output -split '\r?\n' | Where-Object { $_ -cmatch $report }).Count -ne 1) {
            throw "Missing or duplicate completion report: $Arguments"
        }
    }
}

function Write-LumaNodeInventory {
    param([string]$Stage)
    # No environment dump, account names, home paths, command line or credentials.
    $command = Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $found = if ($command) { 'present' } else { 'absent' }
    $machine = Test-Path -LiteralPath 'HKLM:\SOFTWARE\Node.js'
    $user = Test-Path -LiteralPath 'HKCU:\SOFTWARE\Node.js'
    $default = Test-Path -LiteralPath (Join-Path $env:ProgramFiles 'nodejs\node.exe')
    $userInstall = Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\nodejs\node.exe')
    Write-Host "Node inventory [$Stage] PATH=$found HKLM=$machine HKCU=$user ProgramFiles=$default LocalPrograms=$userInstall"
}
