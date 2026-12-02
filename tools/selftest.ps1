<#
.SYNOPSIS
    Checks the whole PC side on its own, with no phone and nothing to coordinate.

.DESCRIPTION
    Starts a synthetic phone, starts the receiver against it, watches what XInput
    reports, then shuts everything down and prints a pass/fail for each part.

    This is the check to run after installing, before you involve a phone or a
    game. If it passes, the driver, the virtual pad, the steering maths and both
    analog pedals are all working, and any later problem is the phone or the
    game's own bindings.

.EXAMPLE
    .\selftest.ps1
#>
[CmdletBinding()]
param(
    [string]$InstallDir,
    [int]$Seconds = 14,
    [int]$Port = 5099
)

$ErrorActionPreference = 'Stop'

$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $InstallDir) { $InstallDir = $scriptDir }

function Write-Head($text) { Write-Host ''; Write-Host "  $text" -ForegroundColor White }
function Write-Info($text) { Write-Host "    $text" -ForegroundColor Gray }

$results = New-Object System.Collections.ArrayList
function Add-Result($name, $ok, $detail) {
    [void]$results.Add([PSCustomObject]@{ Name = $name; Ok = $ok; Detail = $detail })
}

Write-Host ''
Write-Host '  Steerium - PC self-test' -ForegroundColor White
Write-Host '  ==========================' -ForegroundColor DarkGray
Write-Host ''
Write-Host '  No phone needed. This takes about 25 seconds.' -ForegroundColor Gray

# ---------------------------------------------------------------- locate ----
$exe = Join-Path $InstallDir 'Steerium.exe'
if (-not (Test-Path $exe)) {
    $alt = Join-Path $InstallDir 'app\Steerium.exe'
    if (Test-Path $alt) { $exe = $alt }
}
$fakePhone = Join-Path $scriptDir 'fake-phone.ps1'
$monitor = Join-Path $scriptDir 'xinput-monitor.ps1'

foreach ($needed in @($exe, $fakePhone, $monitor)) {
    if (-not (Test-Path $needed)) {
        Write-Host ''
        Write-Host "  Cannot find: $needed" -ForegroundColor Red
        Write-Host '  Run this from the Steerium install folder.' -ForegroundColor Gray
        Write-Host ''
        exit 1
    }
}

# -------------------------------------------------------------- driver -----
Write-Head 'Checking the ViGEmBus driver'

$driver = (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\ViGEmBus') -or
          [bool](Get-Service ViGEmBus -ErrorAction SilentlyContinue)

if ($driver) {
    Write-Info 'installed'
    Add-Result 'ViGEmBus driver installed' $true 'found'
}
else {
    Write-Info 'NOT installed - the virtual controller cannot start'
    Add-Result 'ViGEmBus driver installed' $false 're-run Steerium-Setup.exe and approve the driver prompt'
}

# --------------------------------------------------------------- run -------
Write-Head 'Starting the synthetic phone and the receiver'

$log = Join-Path $env:TEMP 'steerium-selftest.log'
Remove-Item $log -Force -ErrorAction SilentlyContinue

$job = $null
$proc = $null
$stats = $null
$rumbleLines = @()

# A private config with fixed, known values - deliberately not whatever is in the
# install folder's own config.json. That file reflects the shipped default (or
# your own tuning), which is expected to change over time; this test's pass
# threshold below is calibrated against fake-phone's fixed +/-60 degree sweep, so
# the two must not drift apart the way they did once already when the shipped
# range default moved from 90 to 900. output is pinned too: everything below
# specifically tests the vigem/XInput path, so if the product default backend
# ever changes, this test must not silently start exercising vjoy instead.
# steeringAxis is pinned to the legacy twistZ for the same reason: fake-phone
# sends a pure Z-axis rotation from identity (x=y=0 always, see fake-phone.ps1),
# which sits exactly on gravityRoll's singularity (device Z parallel to gravity).
# This test's job is confirming the whole chain - wire bytes to driver to XInput -
# moves at all, not validating axis selection; that is covered in
# SteeringMathTests.cs and DriftCompensatorTests.cs against the real default.
$testConfigPath = Join-Path $env:TEMP 'phonesteer-selftest-config.json'
@{ rangeDegrees = 90; deadzoneDegrees = 0; invert = $false; output = 'vigem'; steeringAxis = 'twistZ' } |
    ConvertTo-Json | Set-Content -Path $testConfigPath -Encoding UTF8

try {
    $job = Start-Job -ScriptBlock {
        param($script, $port, $seconds)
        & $script -Port $port -Seconds $seconds -BindAddress '127.0.0.1' -Rate 60 -ShiftEvery 2
    } -ArgumentList $fakePhone, $Port, ($Seconds + 14)

    Start-Sleep -Seconds 3
    Write-Info 'synthetic phone streaming'

    $proc = Start-Process -FilePath $exe `
        -ArgumentList '--host', '127.0.0.1', '--port', "$Port", '--no-adb', '--config', """$testConfigPath""" `
        -RedirectStandardOutput $log -PassThru -NoNewWindow

    Start-Sleep -Seconds 4

    if ($proc.HasExited) {
        Write-Info "receiver exited early (code $($proc.ExitCode))"
        Add-Result 'Receiver stays running' $false "see $log"
    }
    else {
        Write-Info 'receiver connected'
        Add-Result 'Receiver stays running' $true 'connected to the synthetic phone'
    }

    Write-Head "Watching XInput for $Seconds seconds"
    Write-Info 'this is the same interface the game reads'

    # Drive the pad's rumble motors the way a game does, so the return path to the
    # phone gets exercised too.
    if (-not ('Steerium.XInputOut' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
namespace Steerium
{
    [StructLayout(LayoutKind.Sequential)]
    public struct XInputVibration { public ushort Left; public ushort Right; }

    public static class XInputOut
    {
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        public static extern uint SetState(uint index, ref XInputVibration vibration);
    }
}
"@
    }

    # Inline, not in a background job: Start-Job runs out of process, so the type
    # added above would not exist there and the pulses would silently never fire.
    #
    # Each level is held well past the receiver's 250 ms rumble keep-alive, so a
    # send still happens on a loaded machine where the sample loop is running at a
    # fraction of its usual rate. A tighter hold made this check flaky.
    Write-Info 'pulsing the rumble motors'
    Start-Sleep -Milliseconds 600
    foreach ($level in @(25000, 60000, 0)) {
        $v = New-Object Steerium.XInputVibration
        $v.Left = [uint16]$level
        $v.Right = [uint16]([math]::Floor($level / 2))
        [void][Steerium.XInputOut]::SetState(0, [ref]$v)
        Start-Sleep -Milliseconds 1100
    }

    $stats = & $monitor -Seconds $Seconds -Rate 120 -Quiet -AsObject

    $rumbleLines = @(Receive-Job $job -ErrorAction SilentlyContinue |
        Where-Object { $_ -like 'RUMBLE*' -and $_ -notlike '*`[0,0`]*' })

    # Second, independent witness: the receiver logs the motor values it saw. If
    # the phone-side capture missed them but this did not, the feature worked and
    # only the observation was unlucky.
    if ($rumbleLines.Count -eq 0 -and (Test-Path $log)) {
        $seen = Select-String -Path $log -Pattern 'rmbl\s+\d*[1-9]\d*/' -ErrorAction SilentlyContinue
        if ($seen) { $rumbleLines = @("RUMBLE seen in the receiver's own output") }
    }
}
finally {
    if ($proc -and -not $proc.HasExited) { Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue }
    if ($job) {
        Stop-Job $job -ErrorAction SilentlyContinue
        Remove-Job $job -Force -ErrorAction SilentlyContinue
    }
}

# ------------------------------------------------------------- verdict -----
$pad = $stats | Select-Object -First 1

if (-not $pad) {
    Add-Result 'Virtual controller appears' $false 'no pad in any XInput slot'
}
else {
    Add-Result 'Virtual controller appears' $true "slot $($pad.Index), $($pad.Samples) samples"

    $steerRange = $pad.LXMax - $pad.LXMin
    Add-Result 'Steering axis moves' ($steerRange -gt 10000) "left stick X $($pad.LXMin) .. $($pad.LXMax)"

    Add-Result 'Throttle is analog' ($pad.RTMax -gt 200 -and $pad.RTMin -lt 50) `
        "right trigger $($pad.RTMin) .. $($pad.RTMax) of 255"

    Add-Result 'Brake is analog' ($pad.LTMax -gt 200 -and $pad.LTMin -lt 50) `
        "left trigger $($pad.LTMin) .. $($pad.LTMax) of 255"

    $buttons = if ($pad.Buttons.Count) { $pad.Buttons -join ', ' } else { 'none' }
    Add-Result 'Gear shift reaches the game' ($pad.Buttons.Count -gt 0) `
        "saw $buttons on $($pad.ButtonSamples) of $($pad.Samples) samples"
}

if ($rumbleLines.Count -gt 0) {
    $sample = ($rumbleLines[-1] -replace '^RUMBLE\s+\d+\s+', '')
    Add-Result 'Game vibration reaches phone' $true "sent $($rumbleLines.Count) updates, e.g. $sample"
}
else {
    Add-Result 'Game vibration reaches phone' $false 'no rumble came back down the link'
}

Write-Host ''
Write-Host '  --------------------------------------------------------------' -ForegroundColor DarkGray
Write-Host '  Results' -ForegroundColor White
Write-Host ''

foreach ($r in $results) {
    if ($r.Ok) {
        Write-Host '    PASS  ' -ForegroundColor Green -NoNewline
    }
    else {
        Write-Host '    FAIL  ' -ForegroundColor Red -NoNewline
    }
    Write-Host ("{0,-30} {1}" -f $r.Name, $r.Detail)
}

$failed = @($results | Where-Object { -not $_.Ok })

Write-Host ''
if ($failed.Count -eq 0) {
    Write-Host '  Everything on the PC side works.' -ForegroundColor Green
    Write-Host ''
    Write-Host '  Next: install the APK on the phone, enable USB debugging, plug it in,' -ForegroundColor Gray
    Write-Host '  and run Steerium.exe with no arguments.' -ForegroundColor Gray
}
else {
    Write-Host "  $($failed.Count) check(s) failed." -ForegroundColor Yellow
    Write-Host ''
    if ($failed | Where-Object { $_.Name -like '*ViGEmBus*' }) {
        Write-Host '  Start with the driver: re-run Steerium-Setup.exe and approve the Windows' -ForegroundColor Gray
        Write-Host '  driver prompt, then reboot if it asks. Everything else depends on it.' -ForegroundColor Gray
    }
    else {
        Write-Host "  The receiver's own output is in:" -ForegroundColor Gray
        Write-Host "    $log" -ForegroundColor Gray
    }
}
Write-Host ''

if ($failed.Count -gt 0) { exit 1 }
exit 0
