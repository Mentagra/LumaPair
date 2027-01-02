# A selector locates the certificate. The approved DER hash and exact subject
# determine whether the selected identity is allowed for this release.
function Assert-LumaPublisher([byte[]]$RawData,[string]$Subject,[string]$ApprovedHash,[string]$ApprovedSubject) {
    if (!$RawData -or [string]::IsNullOrWhiteSpace($ApprovedSubject) -or
        $ApprovedHash -cnotmatch '\A[0-9a-fA-F]{64}\z' -or
        ![string]::Equals($Subject,$ApprovedSubject,[StringComparison]::Ordinal)) {
        throw 'Unexpected publisher or signing certificate.'
    }
    $sha=[Security.Cryptography.SHA256]::Create()
    try { $fingerprint=[BitConverter]::ToString($sha.ComputeHash($RawData)).Replace('-','') }
    finally { $sha.Dispose() }
    if ($fingerprint -ine $ApprovedHash) { throw 'Unexpected publisher or signing certificate.' }
}

function Assert-LumaSignedPair([string]$Executable,[string]$Installer,[string]$Pin,[string]$Subject,[string]$Sdk,
    [scriptblock]$Verify={param($file,$options) & (Join-Path $PSScriptRoot 'VerifySignature.ps1') -Path $file @options}) {
    if ($Pin -cnotmatch '\A[0-9A-Fa-f]{64}\z' -or [string]::IsNullOrWhiteSpace($Subject) -or
        $Sdk -cnotmatch '\A10\.0\.[0-9]+\.[0-9]+\z') { throw 'Publisher configuration unavailable.' }
    $options=@{CertificateSha256=$Pin;ExpectedSubject=$Subject;SdkVersion=$Sdk}
    foreach ($path in $Executable,$Installer) {
        & $Verify $path $options
    }
}
