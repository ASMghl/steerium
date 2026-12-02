<#
    Dumps the phone's raw sample stream. Useful before the .NET app exists.

    Over Wi-Fi:  .\tcp-tap.ps1 -TargetHost 192.168.1.42 -Count 20
    Over USB:    adb forward tcp:5005 tcp:5005
                 .\tcp-tap.ps1 -Count 20
#>
param(
    [string]$TargetHost = "127.0.0.1",
    [int]$Port = 5005,
    [int]$Count = 0
)

$client = New-Object System.Net.Sockets.TcpClient
try {
    $client.Connect($TargetHost, $Port)
} catch {
    Write-Error "Could not connect to ${TargetHost}:${Port} - $($_.Exception.Message)"
    exit 1
}

$reader = New-Object System.IO.StreamReader($client.GetStream())
Write-Host "connected to ${TargetHost}:${Port} - Ctrl+C to stop"

$n = 0
try {
    while ($null -ne ($line = $reader.ReadLine())) {
        Write-Output $line
        $n++
        if ($Count -gt 0 -and $n -ge $Count) { break }
    }
} finally {
    $reader.Dispose()
    $client.Close()
}
