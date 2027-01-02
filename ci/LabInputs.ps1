# Load functions only. No installer operations, registry or sign-in prompts.
. (Join-Path $PSScriptRoot 'InstallerPayload.ps1')
function Get-LumaPackage([string]$Directory,[string]$Expected,[string]$ExeHash) {
    $dir=(Get-Item -LiteralPath $Directory).FullName
    $msi=@(Get-ChildItem -LiteralPath $dir -File -Filter 'LumaPair-*-x64.msi')
    if ($msi.Count -ne 1) { throw 'Expected exactly one MSI per directory.' }
    $file=$msi[0].FullName
    $exe=Join-Path $dir 'LumaPair.exe'
    Test-LumaLabHash $file $Expected
    Test-LumaLabHash $exe $ExeHash
    $version=(Get-Item -LiteralPath $exe).VersionInfo
    if ($version.ProductName -cne 'LumaPair') { throw 'Wrong product.' }
    # Even two separately approved digests can be paired incorrectly.
    $installer=$database=$null
    try {
        $installer=New-Object -ComObject WindowsInstaller.Installer
        $database=$installer.OpenDatabase($file,0)
        if ((Get-LumaLabRow $database 'SELECT `Cabinet` FROM `Media`') -cne '#app.cab') {
            throw 'Unexpected installer media.'
        }
        $cabinet=Read-MsiValue "SELECT ``Data`` FROM ``_Streams`` WHERE ``Name`` = 'app.cab'" -Cabinet
    } finally {
        foreach ($obj in @($database,$installer)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
    Assert-LumaPayload $cabinet (Get-Item -LiteralPath $exe) $ExeHash
    [pscustomobject]@{Path=$file; Binary=$ExeHash; Version=[version]$version.FileVersion;
        Product=(Get-LumaLabProduct $file $version.FileVersion)}
}

function Test-LumaLabRedirect([uri]$Location) {
    return ($null -ne $Location -and $Location.IsAbsoluteUri -and $Location.Scheme -ceq 'https' -and
        $Location.IsDefaultPort -and !$Location.UserInfo -and !$Location.Fragment -and
        $Location.Host -cmatch '\A(?:gitlab\.com|(?:[a-z0-9-]+\.)*storage\.googleapis\.com|(?:[a-z0-9-]+\.)+gitlab-static\.net)\z')
}

# One project and two exact artifact paths. Never forward the job header to
# object storage. Do not log response bodies, signed URLs or transport errors.
function Receive-LumaLabFile([uri]$Origin,[string]$Target) {
    if ($Origin.AbsoluteUri -cnotmatch '\Ahttps://gitlab\.com/api/v4/projects/example-project/jobs/[1-9][0-9]{0,17}/artifacts/dist/LumaPair(?:\.exe|-[0-9a-z.-]+-x64\.msi)\z' -or
        !$env:CI_JOB_TOKEN) { throw 'Invalid installer lab request.' }
    Add-Type -AssemblyName System.Net.Http
    $handler=[Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect=$false
    $handler.UseCookies=$false
    $client=[Net.Http.HttpClient]::new($handler)
    $response=$output=$null
    try {
        $client.MaxResponseContentBufferSize=32MB
        $client.Timeout=[TimeSpan]::FromSeconds(60)
        $client.DefaultRequestHeaders.Add('JOB-TOKEN',$env:CI_JOB_TOKEN)
        $response=$client.GetAsync($Origin).GetAwaiter().GetResult()
        $client.DefaultRequestHeaders.Clear()
        if ([int]$response.StatusCode -in 301,302,303,307,308) {
            $next=$response.Headers.Location
            if (!(Test-LumaLabRedirect $next)) { throw 'Invalid redirect.' }
            $response.Dispose()
            $response=$client.GetAsync($next).GetAwaiter().GetResult()
        }
        if ([int]$response.StatusCode -ne 200) { throw 'Unexpected status.' }
        $output=[IO.File]::Open($Target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        $response.Content.CopyToAsync($output).GetAwaiter().GetResult() | Out-Null
    } catch { throw 'Lab input unavailable. Verify access, job ID, artifact path and retention.' }
    finally {
        if ($output) { $output.Dispose() }
        if ($response) { $response.Dispose() }
        $client.Dispose()
    }
}

function New-LumaLabInput([string]$Directory,[string]$JobId,[string]$Version,[string]$MsiHash,[string]$ExeHash,
    [scriptblock]$Receive = { param($uri,$path) Receive-LumaLabFile $uri $path }) {
    if ($JobId -cnotmatch '\A[1-9][0-9]{0,17}\z' -or
        $Version -cnotmatch '\A(?:1\.6\.0|2\.0\.0(?:-(?:rc|preview)\.[1-9][0-9]?)?)\z' -or
        $MsiHash -cnotmatch '\A[0-9a-fA-F]{64}\z' -or $ExeHash -cnotmatch '\A[0-9a-fA-F]{64}\z' -or
        $MsiHash -ieq $ExeHash) { throw 'Invalid input manifest.' }
    $dir=(New-Item -ItemType Directory -Path $Directory -ErrorAction Stop).FullName
    $base="https://gitlab.com/api/v4/projects/example-project/jobs/$JobId/artifacts/dist"
    $msi="LumaPair-$Version-x64.msi"
    & $Receive "$base/$msi" (Join-Path $dir $msi)
    Test-LumaLabHash (Join-Path $dir $msi) $MsiHash
    & $Receive "$base/LumaPair.exe" (Join-Path $dir 'LumaPair.exe')
    Test-LumaLabHash (Join-Path $dir 'LumaPair.exe') $ExeHash
}
