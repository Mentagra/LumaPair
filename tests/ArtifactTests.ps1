# Run offline with a completed distribution. Optionally cross-check another version.
# All mutations are confined to this test's temporary directory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dist,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Commit,
    [string]$OtherDist
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$verify = Join-Path $PSScriptRoot '..\ci\VerifyArtifacts.ps1'
. (Join-Path $PSScriptRoot '..\ci\Delivery.ps1')
$original = @(Get-ChildItem -LiteralPath $Dist -File)
if ($OtherDist) {
    $other = @(Get-ChildItem -LiteralPath $OtherDist -Filter 'LumaPair-*-x64.msi' -File)
    if ($other.Count -ne 1) { throw 'Supply a second build with a different version.' }
}
$log = [string[]]@(& $verify -Dist $Dist -Version $Version -Commit $Commit 6>&1)
if ($log.Count -ne 4) { throw 'Expected four SHA-256 reports.' }
foreach ($item in $original) {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $item.FullName).Hash
    if ($log -cnotcontains "Verified SHA-256  $hash  $($item.Name)") { throw 'Incorrect artifact report.' }
}

function Assert-ArtifactRejected([string]$Reason) {
    $errorMessage = ''
    try { & $verify -Dist $scratch -Version $Version -Commit $Commit 6>$null }
    catch { $errorMessage = $_.Exception.Message }
    if (!$errorMessage.StartsWith($Reason,[StringComparison]::Ordinal)) {
        throw "Expected rejection for $Reason."
    }
}
function Write-TestManifest {
    $lines = foreach ($path in $msi,$exe,$zip) {
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        "$hash  $([IO.Path]::GetFileName($path))"
    }
    [IO.File]::WriteAllLines($manifest,[string[]]$lines,[Text.Encoding]::ASCII)
}
function Set-TestInstallerProperty([string]$Property,[string]$Value) {
    # Call only with fixed test values on the temporary package copy.
    $installer = New-Object -ComObject WindowsInstaller.Installer
    try {
        $database = $installer.OpenDatabase($msi,1)
        try {
            $update = $database.OpenView("UPDATE ``Property`` SET ``Value`` = '$Value' WHERE ``Property`` = '$Property'")
            try { [void]$update.Execute() }
            finally { [void]$update.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($update) }
            [void]$database.Commit()
        } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) }
    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer) }
}

$parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$name = 'lp-artifacts-' + [guid]::NewGuid().ToString('N')
$scratch = Join-Path $parent $name
$null = New-Item -ItemType Directory -Path $scratch
try {
    Copy-Item -LiteralPath $original.FullName -Destination $scratch
    $manifest = Join-Path $scratch 'SHA256SUMS.txt'
    $msi = Join-Path $scratch "LumaPair-$Version-x64.msi"
    $exe = Join-Path $scratch 'LumaPair.exe'
    $zip = Join-Path $scratch "LumaPair-$Version-source.zip"
    $canonical = [IO.File]::ReadAllText($manifest)
    foreach ($bad in $canonical.Replace('  ',' '),$canonical.TrimEnd(),($canonical + $canonical),$canonical.ToLowerInvariant()) {
        [IO.File]::WriteAllText($manifest,$bad,[Text.Encoding]::ASCII)
        Assert-ArtifactRejected 'Artifact manifest'
    }
    [IO.File]::WriteAllText($manifest,$canonical,[Text.Encoding]::ASCII)
    if ($OtherDist) { Copy-Item -LiteralPath (Join-Path $OtherDist 'LumaPair.exe') -Destination $exe -Force }
    else { [IO.File]::WriteAllBytes($exe,[byte[]](0,1,2,3)) }
    Assert-ArtifactRejected 'Artifact manifest'
    # Recompute the manifest to exercise the independent version and Git checks.
    Write-TestManifest
    Assert-ArtifactRejected 'Executable version'
    Copy-Item -LiteralPath (Join-Path $Dist 'LumaPair.exe') -Destination $exe -Force
    # Two builds can have the same version and length but different timestamps.
    # The normalized diagnostic digest intentionally ignores this COFF field.
    $image = [IO.File]::ReadAllBytes($exe)
    $stamp = [BitConverter]::ToInt32($image,60) + 8
    $image[$stamp] = $image[$stamp] -bxor 1
    [IO.File]::WriteAllBytes($exe,$image)
    Write-TestManifest
    Assert-ArtifactRejected 'Installer payload differs'
    Copy-Item -LiteralPath (Join-Path $Dist 'LumaPair.exe') -Destination $exe -Force
    # Matching binaries are insufficient if the next installer cannot find
    # this registration. Recompute the manifest after changing the family.
    Set-TestInstallerProperty 'UpgradeCode' '{9FC0A942-BD65-41AD-97CB-889B281358A8}'
    Write-TestManifest
    Assert-ArtifactRejected 'Installer identity'
    Copy-Item -LiteralPath (Join-Path $Dist ([IO.Path]::GetFileName($msi))) -Destination $msi -Force
    if ($OtherDist) { Copy-Item -LiteralPath $other[0].FullName -Destination $msi -Force }
    else { Set-TestInstallerProperty 'ProductName' 'WrongName' }
    Write-TestManifest
    Assert-ArtifactRejected 'Installer identity'
    $originalDigest=Get-LumaTableDigest (Join-Path $Dist ([IO.Path]::GetFileName($msi)))
    if ($originalDigest -cnotmatch '\A[A-F0-9]{64}\z' -or (Get-LumaTableDigest $msi) -ceq $originalDigest) {
        throw 'MSI table substitution escaped the delivery digest.'
    }
    Copy-Item -LiteralPath (Join-Path $Dist ([IO.Path]::GetFileName($msi))) -Destination $msi -Force

    $member = 'LumaPair/README.md'
    foreach ($change in 'missing','duplicate','extra','modified') {
        Copy-Item -LiteralPath (Join-Path $Dist ([IO.Path]::GetFileName($zip))) -Destination $zip -Force
        $archive = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Update)
        try {
            switch ($change) {
                'missing' { $archive.GetEntry($member).Delete(); $expected = 'Missing source' }
                'duplicate' { [void]$archive.CreateEntry($member); $expected = 'Unexpected or duplicate' }
                'extra' { [void]$archive.CreateEntry('LumaPair/untracked.txt'); $expected = 'Unexpected or duplicate' }
                'modified' {
                    $stream = $archive.GetEntry($member).Open()
                    try {
                        $first = $stream.ReadByte()
                        $stream.Position = 0
                        $stream.WriteByte($first -bxor 1)
                    } finally { $stream.Dispose() }
                    $expected = 'Source archive contents'
                }
            }
        } finally { $archive.Dispose() }
        Write-TestManifest
        Assert-ArtifactRejected $expected
        if ($change -eq 'modified') {
            $reason=''
            try { Confirm-LumaSourceZip (Split-Path $PSScriptRoot) $Commit $zip }
            catch { $reason=$_.Exception.Message }
            if ($reason -cne 'Downloaded ZIP differs from fresh git archive.') { throw 'ZIP rebuild did not detect substitution.' }
        }
    }
    Write-Host 'Independent delivery checks rejected changed MSI rows and a modified archive.'
    Write-Host 'Artifact checks passed 13 rejection cases and four SHA-256 reports.'
} finally {
    $folder = Get-Item -LiteralPath $scratch -Force
    if ($folder.Parent.FullName -ine $parent -or $folder.Name -cne $name -or
        ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected test directory.' }
    Remove-Item -LiteralPath $folder.FullName -Recurse -Force
}
