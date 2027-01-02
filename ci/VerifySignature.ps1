# Windows PowerShell 5.1 release-time check. Never signs, installs or starts the artifact.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9A-Fa-f]{64}\z')][string]$CertificateSha256,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$ExpectedSubject,
    [Parameter(Mandatory)][ValidatePattern('\A10\.0\.[0-9]+\.[0-9]+\z')][string]$SdkVersion
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Publisher.ps1')

function Assert-LumaReleaseChain($Certificate, [string]$Purpose) {
    $chain = [Security.Cryptography.X509Certificates.X509Chain]::new()
    try {
        $policy = $chain.ChainPolicy
        $policy.RevocationMode = 'Online'
        $policy.RevocationFlag = 'ExcludeRoot'
        $policy.VerificationFlags = 'NoFlag'
        [void]$policy.ApplicationPolicy.Add([Security.Cryptography.Oid]::new($Purpose))
        if (!$chain.Build($Certificate) -or $chain.ChainElements.Count -lt 2) {
            throw "Untrusted or unverifiable certificate chain for EKU $Purpose."
        }
    } finally { $chain.Dispose() }
}

$file = Get-Item -LiteralPath $Path -Force
if ($file -isnot [IO.FileInfo] -or !$file.Length -or $file.FullName -notmatch '^[A-Za-z]:\\' -or
    $file.Name -cnotmatch '\ALumaPair(?:\.exe|-[0-9]+\.[0-9]+\.[0-9]+(?:-(?:preview|rc)\.[1-9][0-9]*)?-x64\.msi)\z' -or
    ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Expected a regular local LumaPair executable or x64 installer.'
}
for ($dir=$file.Directory; $null -ne $dir; $dir=$dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked artifact directory.' }
}

$stream = [IO.File]::Open($file.FullName,'Open','Read','Read')
try {
    $signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
    if ($signature.Status -ne 'Valid') { throw "Authenticode rejected $($file.Name) ($($signature.Status))." }
    if ($signature.SignatureType -ne 'Authenticode' -or !$signature.SignerCertificate -or !$signature.TimeStamperCertificate) {
        throw 'Expected an embedded Authenticode signature and a timestamp.'
    }
    $signer = $signature.SignerCertificate
    Assert-LumaPublisher $signer.RawData $signer.Subject $CertificateSha256 $ExpectedSubject
    Assert-LumaReleaseChain $signer '1.3.6.1.5.5.7.3.3'
    Assert-LumaReleaseChain $signature.TimeStamperCertificate '1.3.6.1.5.5.7.3.8'
    $sdk = [Environment]::GetFolderPath('ProgramFilesX86')
    $tool = Join-Path $sdk "Windows Kits\10\bin\$SdkVersion\x64\signtool.exe"
    if (!(Test-Path -LiteralPath $tool -PathType Leaf)) { throw 'Selected x64 Windows SDK SignTool is missing.' }
    & $tool verify /pa /all /tw /v $file.FullName
    if ($LASTEXITCODE -ne 0) { throw "SignTool verification failed or warned ($LASTEXITCODE)." }
    $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
    Write-Host "Verified publisher and timestamp  $hash  $($file.Name)"
} finally { $stream.Dispose() }
