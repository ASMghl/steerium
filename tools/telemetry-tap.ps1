<#
    Listens on Forza's Data Out UDP port directly, with nothing else in the way -
    no Steerium.exe, no parsing, just "did a packet arrive and how big was it".

    This exists to answer one question when cruise or speed compensation says "no
    telemetry": is the problem upstream (Forza not actually sending, wrong IP/port
    typed into Data Out, wrong device entirely) or downstream (packets are
    arriving fine, but Steerium.exe's own config has telemetry disabled or
    pointed at a different port)?

    Steerium.exe must be STOPPED first - only one process can bind the port.

    Usage:  .\telemetry-tap.ps1
            .\telemetry-tap.ps1 -Port 5300 -Seconds 20
#>
param(
    [int]$Port = 5300,
    [int]$Seconds = 15
)

$endpoint = New-Object System.Net.IPEndPoint([System.Net.IPAddress]::Any, 0)
try {
    $client = New-Object System.Net.Sockets.UdpClient($Port)
} catch {
    Write-Host ""
    Write-Host "  Could not bind UDP port $Port - $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "  Most likely Steerium.exe is still running and already holding this port." -ForegroundColor Gray
    Write-Host "  Stop it first, then run this again while Forza is out on the road." -ForegroundColor Gray
    Write-Host ""
    exit 1
}
$client.Client.ReceiveTimeout = 1000

Write-Host ""
Write-Host "  Listening on UDP 0.0.0.0:$Port for $Seconds seconds - go drive in Forza now" -ForegroundColor White
Write-Host "  (Data Out must be turned on, IP 127.0.0.1, port $Port, and you must be" -ForegroundColor Gray
Write-Host "   actually driving - most Forza titles go quiet in menus and the pause screen)" -ForegroundColor Gray
Write-Host ""

$clock = [System.Diagnostics.Stopwatch]::StartNew()
$packets = 0
$lastFrom = $null

try {
    while ($clock.Elapsed.TotalSeconds -lt $Seconds) {
        try {
            $bytes = $client.Receive([ref]$endpoint)
        } catch [System.Net.Sockets.SocketException] {
            continue   # just the 1s receive timeout ticking over; keep waiting
        }

        $packets++
        $lastFrom = $endpoint.Address.ToString()

        if ($bytes.Length -ge 44) {
            # Same offsets as ForzaTelemetry.cs: velocity at 32/36/40, m/s.
            $vx = [BitConverter]::ToSingle($bytes, 32)
            $vy = [BitConverter]::ToSingle($bytes, 36)
            $vz = [BitConverter]::ToSingle($bytes, 40)
            $kph = [Math]::Sqrt($vx * $vx + $vy * $vy + $vz * $vz) * 3.6
            Write-Host ("  packet {0,5}  {1,3} bytes  from {2}  speed {3,6:0.0} km/h" -f `
                $packets, $bytes.Length, $lastFrom, $kph)
        } else {
            Write-Host ("  packet {0,5}  {1,3} bytes  from {2}  (too short to be a Sled frame)" -f `
                $packets, $bytes.Length, $lastFrom) -ForegroundColor Yellow
        }
    }
} finally {
    $client.Close()
}

Write-Host ""
if ($packets -eq 0) {
    Write-Host "  Nothing arrived in $Seconds seconds." -ForegroundColor Red
    Write-Host "  That points upstream, not at Steerium.exe:" -ForegroundColor Gray
    Write-Host "    - Data Out off, or not applied, in Forza's HUD and Gameplay settings" -ForegroundColor Gray
    Write-Host "    - IP typed into Data Out is not 127.0.0.1 (must be, if Forza and" -ForegroundColor Gray
    Write-Host "      Steerium are on the same PC - a phone IP or any other address is wrong)" -ForegroundColor Gray
    Write-Host "    - Port typed into Data Out does not match $Port" -ForegroundColor Gray
    Write-Host "    - Sitting in a menu/garage/pause screen rather than actually driving" -ForegroundColor Gray
    Write-Host "    - Forza is running somewhere this UDP packet can't reach (a console," -ForegroundColor Gray
    Write-Host "      cloud gaming, or a different PC) - Steerium needs it on this same PC" -ForegroundColor Gray
} else {
    Write-Host "  $packets packets arrived from $lastFrom - Data Out is reaching this PC fine." -ForegroundColor Green
    Write-Host "  If Steerium.exe still says 'no telem', the mismatch is in its own config.json:" -ForegroundColor Gray
    Write-Host "    - telemetryEnabled must be true" -ForegroundColor Gray
    Write-Host "    - speedCompensation must be greater than 0 (0 turns the whole listener off)" -ForegroundColor Gray
    Write-Host "    - telemetryPort must be $Port to match what you just tested" -ForegroundColor Gray
}
Write-Host ""
