# Offline check for both branch and tag jobs. Never launch or install an artifact.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dist,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$Commit
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($Commit -cnotmatch '\A[0-9a-f]{40}\z' -or
    $Version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-(?:preview|rc)\.[1-9][0-9]*)?\z') {
    throw 'Invalid artifact version or commit.'
}
$root = Split-Path -Parent $PSScriptRoot
$names = @("LumaPair-$Version-x64.msi",'LumaPair.exe',"LumaPair-$Version-source.zip",'SHA256SUMS.txt')
$items = @(Get-ChildItem -LiteralPath $Dist -Force)
if ($items.Count -ne $names.Count) { throw 'Unexpected artifact count.' }
$files = foreach ($name in $names) {
    $item = $items | Where-Object { $_.Name.Equals($name,[StringComparison]::Ordinal) }
    if (!$item -or $item.PSIsContainer -or !$item.Length -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Expected four nonempty regular artifacts.'
    }
    $item
}
$msi,$exe,$zip,$manifest = $files
$lines = foreach ($file in $files) {
    $hash = Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256
    '{0}  {1}' -f $hash.Hash,$file.Name
}
# Match the producer's three ASCII lines byte for byte, including the final CRLF.
$expected = ($lines[0..2] -join "`r`n") + "`r`n"
if ($manifest.Length -ne $expected.Length -or
    !$expected.Equals([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($manifest.FullName)),[StringComparison]::Ordinal)) {
    throw 'Artifact manifest format or digest mismatch.'
}

# Compare each uncompressed member to its Git blob, including binary files.
# The repository uses SHA-1 object IDs. Distribution hashes above use SHA-256.
function Get-ArchivedBlobId($Entry) {
    $hash = [Security.Cryptography.SHA1]::Create()
    $sink = [Security.Cryptography.CryptoStream]::new([IO.Stream]::Null,$hash,[Security.Cryptography.CryptoStreamMode]::Write)
    try {
        $header = [Text.Encoding]::ASCII.GetBytes("blob $($Entry.Length)`0")
        $sink.Write($header,0,$header.Length)
        $stream = $Entry.Open()
        try { $stream.CopyTo($sink) } finally { $stream.Dispose() }
        $sink.FlushFinalBlock()
        return [BitConverter]::ToString($hash.Hash).Replace('-','')
    } finally { $sink.Dispose(); $hash.Dispose() }
}
$members = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$members.Add('LumaPair/',$null)
$tree = git -C $root ls-tree -r -t -l $Commit
if ($LASTEXITCODE -or !$tree) { throw 'Unable to read the committed Git tree.' }
foreach ($row in $tree) {
    if ($row -cnotmatch '\A(?:100644|100755|040000) (blob|tree) ([0-9a-f]{40}) +(-|[0-9]+)\t([^"\t]+)\z') {
        throw 'Unsupported entry in the source tree.'
    }
    $path = 'LumaPair/' + $Matches[4]
    if ($Matches[1] -eq 'tree') { $members.Add($path + '/',$null) }
    else { $members.Add($path,@{ Id=$Matches[2]; Size=[long]$Matches[3] }) }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip.FullName)
try {
    foreach ($entry in $archive.Entries) {
        if (!$members.ContainsKey($entry.FullName)) { throw 'Unexpected or duplicate source archive entry.' }
        $blob = $members[$entry.FullName]
        [void]$members.Remove($entry.FullName)
        if (!$blob) {
            if ($entry.Length) { throw 'Nonempty directory entry in source archive.' }
        } elseif ($entry.Length -ne $blob.Size -or (Get-ArchivedBlobId $entry) -ine $blob.Id) {
            throw 'Source archive contents differ from the commit.'
        }
    }
    if ($members.Count) { throw 'Missing source archive entries.' }
    foreach ($source in 'Program.cs','LegacyUpgrade.cs') {
        $reader = [IO.StreamReader]::new($archive.GetEntry("LumaPair/src/App/$source").Open())
        try {
            if ($source -eq 'Program.cs') { $program = $reader.ReadToEnd() }
            else { $legacy = $reader.ReadToEnd() }
        } finally { $reader.Dispose() }
    }
} finally { $archive.Dispose() }

$info = $exe.VersionInfo
$base = $Version.Split('-')[0]
# 1.x did not declare an informational version. New builds must bind both
# the release channel and the separate four-field file version to the commit.
$declared = $program.Contains('AssemblyInformationalVersion(')
if ($info.ProductName -cne 'LumaPair' -or $info.FileVersion -cnotmatch ('\A'+[regex]::Escape($base)+'\.[0-9]+\z') -or
    !$program.Contains('AssemblyFileVersion("' + $info.FileVersion + '")') -or
    (($declared -or $Version -ne $base -or $info.FileMajorPart -ge 2) -and
        (!$program.Contains('AssemblyInformationalVersion("' + $Version + '")') -or $info.ProductVersion -cne $Version)) -or
    (!$declared -and $info.ProductVersion -cnotin $Version,$info.FileVersion)) {
    throw 'Executable version differs from the committed version.'
}
. (Join-Path $PSScriptRoot 'InstallerPayload.ps1')
$installer = New-Object -ComObject WindowsInstaller.Installer
try {
    $database = $installer.OpenDatabase($msi.FullName,0)
    try {
        $code = Read-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductCode'"
        if (!$legacy.Contains('Current = "' + $code + '"') -or
            (Read-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'UpgradeCode'") -cne '{6E7575D9-C20F-4D0A-B6C2-793E102EE1E5}' -or
            (Read-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductVersion'") -cne $base -or
            (Read-MsiValue "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductName'") -cne 'LumaPair' -or
            (Read-MsiValue 'SELECT `Cabinet` FROM `Media` WHERE `DiskId` = 1 AND `LastSequence` = 1') -cne '#app.cab' -or
            (Read-MsiValue "SELECT ``Version`` FROM ``File`` WHERE ``File`` = 'LumaPair.exe' AND ``Sequence`` = 1") -cne $info.FileVersion -or
            [long](Read-MsiValue "SELECT ``FileSize`` FROM ``File`` WHERE ``File`` = 'LumaPair.exe'") -ne $exe.Length) {
            throw 'Installer identity or version differs from the application.'
        }
        $cabinet = Read-MsiValue "SELECT ``Data`` FROM ``_Streams`` WHERE ``Name`` = 'app.cab'" -Cabinet
    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($database) }
} finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($installer) }

Assert-LumaPayload $cabinet $exe $lines[1].Substring(0,64)
foreach ($line in $lines) { Write-Host "Verified SHA-256  $line" }
