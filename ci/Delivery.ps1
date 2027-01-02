# A second, read-only view of the installed product schema for MR downloads.
# Hash logical rows, not the MSI container, its package GUID or CAB timestamps.
function Get-LumaTableDigest([string]$Path) {
    $tables='AdminExecuteSequence AdminUISequence AppSearch Binary Component Control ControlEvent CustomAction Dialog Directory Feature FeatureComponents File Icon InstallExecuteSequence InstallUISequence LaunchCondition Media Property Registry RegLocator ServiceControl ServiceInstall Shortcut Signature TextStyle Upgrade'.Split(' ')
    $engine=$db=$sha=$null
    $rows=[Collections.Generic.List[string]]::new()
    $seen=[Collections.Generic.List[string]]::new()
    $utf8=[Text.UTF8Encoding]::new($false,$true)
    try {
        $sha=[Security.Cryptography.SHA256]::Create()
        $engine=New-Object -ComObject WindowsInstaller.Installer
        $db=$engine.OpenDatabase((Get-Item -LiteralPath $Path).FullName,0)
        foreach ($table in @('_Tables')+$tables) {
            $view=$names=$types=$null
            try {
                $view=$db.OpenView('SELECT * FROM `'+$table+'`')
                [void]$view.Execute()
                $names=$view.ColumnInfo(0)
                $types=$view.ColumnInfo(1)
                $width=$names.FieldCount()
                for ($i=1;$i -le $width;$i++) {
                    $rows.Add("$table/$i/$($names.StringData($i))/$($types.StringData($i))")
                }
                while ($null -ne ($row=$view.Fetch())) {
                    try {
                        if ($table -eq '_Tables') { $seen.Add($row.StringData(1)); continue }
                        $fields=[Collections.Generic.List[string]]::new()
                        for ($i=1;$i -le $width;$i++) {
                            if ($row.IsNull($i)) { $fields.Add('-'); continue }
                            if ($types.StringData($i) -match '^v') {
                                $size=$row.DataSize($i)
                                if ($size -lt 1 -or $size -gt 4MB) { throw 'Unexpected MSI binary size.' }
                                $bytes=[Text.Encoding]::GetEncoding(28591).GetBytes($row.ReadStream($i,$size,1))
                                if ($bytes.Length -ne $size) { throw 'Short MSI binary stream.' }
                                $fields.Add('b'+[Convert]::ToBase64String($sha.ComputeHash($bytes)))
                            } else {
                                $fields.Add('s'+[Convert]::ToBase64String($utf8.GetBytes($row.StringData($i))))
                            }
                        }
                        $rows.Add($table+':'+($fields -join '|'))
                    } finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($row) }
                }
            } finally {
                if ($null -ne $view) { [void]$view.Close() }
                foreach ($obj in @($types,$names,$view)) {
                    if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
                }
            }
        }
        if ($seen.Count -ne $tables.Count -or (Compare-Object $seen $tables -CaseSensitive)) {
            throw 'Unexpected Windows Installer table set.'
        }
        $rows.Sort([StringComparer]::Ordinal)
        return [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($rows -join "`n"))).Replace('-','')
    } finally {
        foreach ($obj in @($db,$engine)) {
            if ($null -ne $obj) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj) }
        }
        if ($null -ne $sha) { $sha.Dispose() }
    }
}

function Confirm-LumaSourceZip([string]$Root,[string]$Commit,[string]$Path) {
    if ($Commit -cnotmatch '\A[0-9a-f]{40}\z') { throw 'Invalid source revision.' }
    $scratch=Join-Path ([IO.Path]::GetTempPath()) ('lp-zip-'+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $scratch
    $copy=Join-Path $scratch 'reference.zip'
    try {
        git -C $Root archive --format=zip --prefix=LumaPair/ "--output=$copy" $Commit -- .
        if ($LASTEXITCODE) { throw 'Independent git archive failed.' }
        if ((Get-FileHash -LiteralPath $copy).Hash -cne (Get-FileHash -LiteralPath $Path).Hash) {
            throw 'Downloaded ZIP differs from fresh git archive.'
        }
    } finally {
        if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy }
        Remove-Item -LiteralPath $scratch
    }
}
