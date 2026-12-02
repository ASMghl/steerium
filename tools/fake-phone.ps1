<#
.SYNOPSIS
    Pretends to be the phone app, so the PC receiver can be tested with no hardware.

.DESCRIPTION
    Serves the same protocol v2 frames the Android app sends, with the wheel sweeping
    left and right, the throttle breathing up and down, and an upshift every few
    seconds. Useful for checking the receiver, the virtual pad, and the game's own
    control bindings before a phone is ever involved.

.EXAMPLE
    # terminal 1
    .\tools\fake-phone.ps1

    # terminal 2
    .\Steerium.exe --host 127.0.0.1 --no-adb --no-pad
#>
param(
    [int]$Port = 5005,
    [int]$Rate = 60,
    [int]$Seconds = 0,
    [double]$SweepDegrees = 60,
    [double]$SweepPeriod = 6,
    [double]$ShiftEvery = 5,
    [string]$BindAddress = '0.0.0.0'
)

$ErrorActionPreference = 'Stop'

# PadButtons bit layout, matching PadButtons.cs on the PC and ControlState.kt on
# the phone: GearUp, GearDown, A, B, X, Y, Start, DpadLeft.
$ButtonCycle = @(4096, 8192, 1, 2, 4, 8, 256, 64)

$bind = [System.Net.IPAddress]::Parse($BindAddress)
$listener = New-Object System.Net.Sockets.TcpListener($bind, $Port)
$listener.Start()
Write-Host "fake phone listening on ${BindAddress}:$Port  (Ctrl+C to stop)" -ForegroundColor Cyan
Write-Host "sweep +/-$SweepDegrees deg over ${SweepPeriod}s, upshift every ${ShiftEvery}s" -ForegroundColor DarkGray

$frameMs = [math]::Max(1, [int](1000 / $Rate))
$total = [System.Diagnostics.Stopwatch]::StartNew()

try {
    while ($true) {
        if ($Seconds -gt 0 -and $total.Elapsed.TotalSeconds -ge $Seconds) { break }

        Write-Host "waiting for the receiver to connect..." -ForegroundColor DarkGray
        while (-not $listener.Pending()) {
            Start-Sleep -Milliseconds 50
            if ($Seconds -gt 0 -and $total.Elapsed.TotalSeconds -ge $Seconds) { return }
        }

        $client = $listener.AcceptTcpClient()
        $client.NoDelay = $true
        $stream = $client.GetStream()
        $writer = New-Object System.IO.StreamWriter($stream)
        $writer.AutoFlush = $true
        Write-Host "receiver connected from $($client.Client.RemoteEndPoint)" -ForegroundColor Green

        $clock = [System.Diagnostics.Stopwatch]::StartNew()
        $frames = 0
        $gearUp = 0

        # The link is bidirectional: drain whatever the PC sends back (rumble) so
        # the reverse channel can be observed without a real phone.
        $inBuffer = New-Object byte[] 4096
        $inbound = ''
        $rumbleCount = 0
        $lastRumble = ''

        try {
            while ($client.Connected) {
                if ($Seconds -gt 0 -and $total.Elapsed.TotalSeconds -ge $Seconds) { break }

                $t = $clock.Elapsed.TotalSeconds

                $degrees = $SweepDegrees * [math]::Sin(2 * [math]::PI * $t / $SweepPeriod)
                $half = $degrees * [math]::PI / 360.0
                $z = [math]::Sin($half)
                $w = [math]::Cos($half)

                $throttle = 0.5 + 0.5 * [math]::Sin(2 * [math]::PI * $t / 4.0)
                $brake = [math]::Max(0.0, -[math]::Sin(2 * [math]::PI * $t / 9.0))

                # Cycle through the button set, holding each briefly, so a monitor
                # can confirm every one of them reaches the game.
                $phase = [int][math]::Floor($t / $ShiftEvery)
                $pressing = ($t % $ShiftEvery) -lt 0.35
                $btn = if ($pressing) { $ButtonCycle[$phase % $ButtonCycle.Count] } else { 0 }

                $line = '{{"v":3,"t":{0},"x":0.000000,"y":0.000000,"z":{1:F6},"w":{2:F6},"th":{3:F3},"br":{4:F3},"btn":{5},"rc":0}}' -f `
                    [int64]($t * 1000), $z, $w, $throttle, $brake, $btn

                $writer.WriteLine($line)
                $frames++

                if ($stream.DataAvailable) {
                    $read = $stream.Read($inBuffer, 0, $inBuffer.Length)
                    if ($read -gt 0) {
                        $inbound += [System.Text.Encoding]::ASCII.GetString($inBuffer, 0, $read)
                        while ($inbound.Contains("`n")) {
                            $idx = $inbound.IndexOf("`n")
                            $received = $inbound.Substring(0, $idx).Trim()
                            $inbound = $inbound.Substring($idx + 1)
                            if ($received) {
                                $rumbleCount++
                                if ($received -ne $lastRumble) {
                                    $lastRumble = $received
                                    Write-Output "RUMBLE $rumbleCount $received"
                                }
                            }
                        }
                    }
                }

                if ($frames % 120 -eq 0) {
                    Write-Host ("  {0,6} frames  wheel {1,6:+0.0;-0.0} deg  throttle {2,4:P0}  btn {3}" -f $frames, $degrees, $throttle, $btn) -ForegroundColor DarkGray
                }

                Start-Sleep -Milliseconds $frameMs
            }
        }
        catch {
            Write-Host "receiver disconnected: $($_.Exception.Message)" -ForegroundColor Yellow
        }
        finally {
            try { $writer.Dispose() } catch {}
            try { $client.Close() } catch {}
        }
    }
}
finally {
    $listener.Stop()
    Write-Host "fake phone stopped" -ForegroundColor Cyan
}
