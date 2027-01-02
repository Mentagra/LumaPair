function Read-MsiValue([string]$Query, [switch]$Cabinet) {
    $view = $database.OpenView($Query)
    try {
        [void]$view.Execute()
        $row = $view.Fetch()
        if (!$row) { throw 'Missing installer metadata.' }
        try {
            if (!$Cabinet) { return $row.StringData(1) }
            $size = $row.DataSize(1)
            if ($size -lt 81 -or $size -gt 16MB) { throw 'Unexpected installer cabinet size.' }
            # Windows Installer binary stream mode returns one byte per BSTR character.
            $bytes = [Text.Encoding]::GetEncoding(28591).GetBytes($row.ReadStream(1,$size,1))
            if ($bytes.Length -ne $size) { throw 'Truncated installer cabinet.' }
            return ,$bytes
        }
        finally { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($row) }
    } finally { [void]$view.Close(); [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view) }
}

function Assert-LumaPayload([byte[]]$Cabinet,[IO.FileInfo]$Exe,[string]$Expected) {
    # Accept only Build-Msi's single-file CAB layout. No reserved fields, adjacent
    # cabinets, continued files or paths. CFHEADER (36) + CFFOLDER (8) + CFFILE
    # (16) put the literal NUL-terminated name at byte 60 and the data at byte 73.
    if ([BitConverter]::ToUInt32($cabinet,0) -ne 0x4643534D -or
        [BitConverter]::ToUInt32($cabinet,8) -ne $cabinet.Length -or
        [BitConverter]::ToUInt32($cabinet,16) -ne 44 -or
        [BitConverter]::ToUInt16($cabinet,24) -ne 0x0103 -or
        [BitConverter]::ToUInt16($cabinet,26) -ne 1 -or
        [BitConverter]::ToUInt16($cabinet,28) -ne 1 -or
        [BitConverter]::ToUInt16($cabinet,30) -ne 0 -or
        [BitConverter]::ToUInt32($cabinet,36) -ne 73 -or
        [BitConverter]::ToUInt32($cabinet,44) -ne $exe.Length -or $exe.Length -gt 16MB -or
        [BitConverter]::ToUInt32($cabinet,48) -ne 0 -or
        [BitConverter]::ToUInt16($cabinet,52) -ne 0 -or
        ![Text.Encoding]::ASCII.GetString($cabinet,60,13).Equals("LumaPair.exe`0",[StringComparison]::Ordinal)) {
        throw 'Unexpected installer cabinet layout.'
    }

    # Never allow expand to choose an output name. Write only two fixed files
    # inside a fresh local directory, and remove only those files on exit.
    $parent = Get-Item -LiteralPath ([IO.Path]::GetTempPath()) -Force
    if ($parent.FullName -notmatch '^[A-Za-z]:\\') { throw 'Expected a local temporary directory.' }
    for ($dir = $parent; $null -ne $dir; $dir = $dir.Parent) {
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked temporary directory.' }
    }
    $name = 'lp-cab-' + [guid]::NewGuid().ToString('N')
    $scratch = New-Item -ItemType Directory -Path (Join-Path $parent.FullName $name)
    if ($scratch.Parent.FullName.TrimEnd('\') -ine $parent.FullName.TrimEnd('\') -or $scratch.Name -cne $name -or
        ($scratch.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected cabinet directory.' }
    $cab = Join-Path $scratch.FullName 'app.cab'
    $payload = Join-Path $scratch.FullName 'payload.bin'
    try {
        [IO.File]::WriteAllBytes($cab,$cabinet)
        & (Join-Path ([Environment]::GetFolderPath('System')) 'expand.exe') '-F:LumaPair.exe' $cab $payload | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot expand installer cabinet.' }
        $file = Get-Item -LiteralPath $payload -Force
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $file.Length -ne $exe.Length -or
            (Get-FileHash -LiteralPath $payload -Algorithm SHA256).Hash -cne $Expected.ToUpperInvariant()) {
            throw 'Installer payload differs from the portable executable.'
        }
    } finally {
        $scratch.Refresh()
        if ($scratch.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked cabinet directory.' }
        [IO.File]::Delete($payload)
        [IO.File]::Delete($cab)
        [IO.Directory]::Delete($scratch.FullName,$false)
    }
}
