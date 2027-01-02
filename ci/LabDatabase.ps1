function Get-LumaLabRow($Database,[string]$Sql,[int]$Columns=1) {
    $view=$record=$extra=$null
    try {
        $view=$Database.OpenView($Sql)
        [void]$view.Execute()
        $record=$view.Fetch()
        $extra=$view.Fetch()
        if (!$record -or $extra) { throw 'Missing or ambiguous MSI row.' }
        for ($i=1; $i -le $Columns; $i++) { [string]$record.StringData($i) }
    } finally {
        if ($null -ne $view) { [void]$view.Close() }
        foreach ($obj in @($extra,$record,$view)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
}

function Get-LumaLabProduct([string]$Path,[string]$FileVersion) {
    $engine=$db=$null
    try {
        $engine=New-Object -ComObject WindowsInstaller.Installer
        $db=$engine.OpenDatabase($Path,0)
        $code=Get-LumaLabRow $db "SELECT ``Value`` FROM ``Property`` WHERE ``Property`` = 'ProductCode'"
        if ($code -cnotmatch '^\{[0-9A-F-]{36}\}$' -or ![guid]::Parse($code)) { throw 'Invalid ProductCode.' }
        $file,$version=Get-LumaLabRow $db 'SELECT `File`,`Version` FROM `File`' 2
        if ($file -cne 'LumaPair.exe' -or !$FileVersion -or $version -cne $FileVersion) {
            throw 'MSI and portable executable versions differ.'
        }
        $folder,$name,$target,$arguments=Get-LumaLabRow $db 'SELECT `Directory_`,`Name`,`Target`,`Arguments` FROM `Shortcut`' 4
        if ($folder -cne 'ProgramMenuFolder' -or $name -cne 'LumaPair' -or $target -cne '[#LumaPair.exe]' -or $arguments) {
            throw 'Unexpected MSI shortcut.'
        }
        return $code
    } finally {
        foreach ($obj in @($db,$engine)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
    }
}

# Use the English verbose trace. Scheduled actions alone do not prove that
# the candidate's file was copied before the type 19 error.
function Test-LumaRollbackTrace([string[]]$Events,[string]$Product) {
    if ($Product -notmatch '^\{[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\}$') { return $false }
    $depth=0
    $target=$copy=$message=$false
    $phase='remove'
    foreach ($line in $Events) {
        if ($line -match '^Action start .+: RemoveExistingProducts\.\s*$') {
            if ($phase -ne 'remove') { return $false }
            $depth++
        } elseif ($line -match '^\s*(?:RemoveExistingProducts:\s*)?LUMAPAIR_REMOVE=(.*)$') {
            if ($depth -ne 1 -or $target -or $Matches[1].Trim() -ine $Product) { return $false }
            $target=$true
        } elseif ($line -match '^Action ended .+: RemoveExistingProducts\. Return value (\d+)\.\s*$') {
            # The baseline uninstall can enter its own execute sequence.
            # Only the outer action can attest to the requested removal.
            $depth--
            if ($depth -gt 0 -and $Matches[1] -in '0','1') { continue }
            if ($depth -lt 0 -or !$target -or $Matches[1] -ne '1') { return $false }
            $phase='removed'
        } elseif ($depth -gt 0) {
            # Ignore other actions in the baseline's nested uninstall.
            if ($line.Contains('LUMAPAIR_EXPECTED_ROLLBACK')) { return $false }
        } elseif ($line -match '^Action start .+: InstallExecute\.\s*$') {
            if ($phase -ne 'removed') { return $false }
            $phase='execute'
        } elseif ($phase -eq 'execute' -and
            $line -match '\bFile:\s*(?:[^;\r\n]*\\)?LumaPair\.exe\s*;\s*(?:Won''t|Will not)\s+(?:Overwrite|Copy)\b') {
            # FileCopy is the attempted operation. A subsequent skip for
            # this product contradicts the evidence of a replacement.
            return $false
        } elseif ($line -match '^\s*(?:InstallFiles:\s*)?LUMAPAIR_FILE=LumaPair\.exe\s*$' -or
            $line -match '^MSI \(s\) \([^)]+\) \[[^]]+\]: Executing op: FileCopy\([^)]*,DestName=LumaPair\.exe[,)]') {
            if ($phase -ne 'execute') { return $false }
            $copy=$true
        } elseif ($line -match '^Action ended .+: InstallExecute\. Return value (\d+)\.\s*$') {
            if ($phase -ne 'execute' -or !$copy -or $Matches[1] -ne '1') { return $false }
            $phase='executed'
        } elseif ($line -match '^Action start .+: LabRollback\.\s*$') {
            if ($phase -ne 'executed') { return $false }
            $phase='error'
        } elseif ($line -match '^Action ended .+: LabRollback\. Return value (\d+)\.\s*$') {
            return ($phase -eq 'error' -and $message -and $Matches[1] -eq '3')
        } elseif ($line -match '^(?:MSI \([sc]\) \([^)]+\) \[[^]]+\]:\s*)?(?:Product: LumaPair --\s*|LabRollback:\s*)?LUMAPAIR_EXPECTED_ROLLBACK\s*$') {
            if ($phase -ne 'error') { return $false }
            $message=$true
        }
    }
    return $false
}
