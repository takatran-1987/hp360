& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $origin = 'https://laptop.hoangphat360.vn'
    $folder = Join-Path $env:LOCALAPPDATA 'WinDesk'
    $null = New-Item -Path $folder -ItemType Directory -Force
    $temporary = Join-Path $folder ([Guid]::NewGuid().ToString('N') + '.tmp')
    $app = $null

    try {
        $hash = (Invoke-WebRequest -Uri "$origin/WinDesk.sha256" -UseBasicParsing -TimeoutSec 15).Content
        if ($hash -is [byte[]]) { $hash = [Text.Encoding]::ASCII.GetString($hash) }
        $hash = $hash.Trim().ToLowerInvariant()
        if ($hash -cnotmatch '\A[0-9a-f]{64}\z') { throw 'Invalid release checksum.' }

        $target = Join-Path $folder "WinDesk-$hash.exe"
        if (-not [IO.File]::Exists($target) -or (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $hash) {
            Write-Host 'Downloading WinDesk...'
            Invoke-WebRequest -Uri "$origin/WinDesk.exe" -UseBasicParsing -TimeoutSec 25 -OutFile $temporary
            if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $hash) {
                throw 'The WinDesk download does not match its checksum.'
            }
            if ([IO.File]::Exists($target)) {
                [IO.File]::Replace($temporary, $target, [NullString]::Value)
            }
            else {
                [IO.File]::Move($temporary, $target)
            }
        }
        $app = $target
    }
    catch {
        foreach ($cached in (Get-ChildItem -LiteralPath $folder -Filter 'WinDesk-*.exe' -File | Sort-Object LastWriteTimeUtc -Descending)) {
            if ($cached.Name -match '^WinDesk-([0-9a-f]{64})\.exe$' -and
                (Get-FileHash -LiteralPath $cached.FullName -Algorithm SHA256).Hash -eq $Matches[1]) {
                $app = $cached.FullName
                break
            }
        }
        if (-not $app) { throw }
        Write-Warning 'Update unavailable. Opening cached WinDesk.'
    }
    finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }

    Start-Process -FilePath $app -WorkingDirectory $folder
}
