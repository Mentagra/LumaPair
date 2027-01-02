# Check public identity matching only. These strings and bytes are not certificates.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$instructions=Get-Content -LiteralPath (Join-Path $root 'docs/signing.md') -Encoding UTF8 -Raw
$sign=$instructions.IndexOf('& $tool sign ',[StringComparison]::Ordinal)
$pre=$instructions.IndexOf('Assert-LumaPublisher $selected.RawData',[StringComparison]::Ordinal)
if ($pre -lt 0 -or $sign -le $pre) { throw 'Publisher must be checked before SignTool signs.' }
. (Join-Path $root 'ci/Publisher.ps1')
$der=[byte[]](97,98,99)
$hash='BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD'
$subject='Example identity'
Assert-LumaPublisher $der $subject $hash $subject
foreach ($change in 'bytes','subject','hash','blank') {
    $a=$der.Clone()
    $b=$subject
    $c=$hash
    $d=$subject
    switch ($change) {
        'bytes' { $a[0]++ }
        'subject' { $b='example identity' }
        'hash' { $c='0'*64 }
        'blank' { $b=$d=' ' }
    }
    $rejected=$false
    try { Assert-LumaPublisher $a $b $c $d }
    catch { if ($_.Exception.Message -cne 'Unexpected publisher or signing certificate.') { throw }; $rejected=$true }
    if (!$rejected) { throw "Publisher mismatch accepted ($change)." }
}
Write-Host 'Publisher identity checks passed 4 rejection cases. No keys or signing.'

# The publishing path must validate both files before the first upload.
$flow=Get-Content -LiteralPath (Join-Path $root 'ci/Publish.ps1') -Raw
$guard=$flow.IndexOf('Assert-LumaSignedPair $exe.FullName $msi.FullName',[StringComparison]::Ordinal)
if ($guard -lt 0 -or $guard -ge $flow.IndexOf('Invoke-LumaPairApi',[StringComparison]::Ordinal)) {
    throw 'Missing release signature gate before GitLab publication.'
}
foreach ($test in 'configuration','exe','msi') {
    $actual=[Collections.Generic.List[string]]::new()
    $check={param($file,$argsForCheck)
        $actual.Add($file)
        if ($test -eq $file) { throw 'Signature rejected in fixture.' }
    }
    $pin=if ($test -eq 'configuration') { '' } else { $hash }
    try { Assert-LumaSignedPair 'exe' 'msi' $pin $subject '10.0.12345.0' $check; throw 'Missing rejection.' }
    catch {
        $expected=if ($test -eq 'configuration') { 'Publisher configuration unavailable.' } else { 'Signature rejected in fixture.' }
        if ($_.Exception.Message -cne $expected) { throw }
    }
    $calls=switch($test) { 'configuration' {0} 'exe' {1} 'msi' {2} }
    if ($actual.Count -ne $calls) { throw 'Unexpected signature verification order.' }
}
Write-Host 'Release path rejected missing identity, unverified EXE and unverified MSI.'
