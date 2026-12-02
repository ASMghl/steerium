<#
.SYNOPSIS
    Shows what XInput reports for every controller slot - the exact view a game gets.

.DESCRIPTION
    joy.cpl shows a DirectInput view and hides the triggers behind a single combined
    axis. Forza reads XInput, so this reads XInput too: left stick X for steering,
    the two triggers separately for throttle and brake, and the raw button bits so
    you can confirm which button your gear taps actually produce.

    Run it while the receiver is running. On exit it prints the range each axis
    covered, which is what proves the virtual pad is really moving.

.EXAMPLE
    .\tools\xinput-monitor.ps1 -Seconds 15

.EXAMPLE
    # watch forever, Ctrl+C to stop
    .\tools\xinput-monitor.ps1
#>
param(
    [int]$Seconds = 0,
    [int]$Rate = 30,
    [switch]$Quiet,
    [switch]$AsObject
)

$ErrorActionPreference = 'Stop'

if (-not ('Steerium.XInput' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

namespace Steerium
{
    [StructLayout(LayoutKind.Sequential)]
    public struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    public static class XInput
    {
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState14(uint index, out XInputState state);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        private static extern uint GetState91(uint index, out XInputState state);

        private static bool _use91;

        public static uint GetState(uint index, out XInputState state)
        {
            if (!_use91)
            {
                try { return GetState14(index, out state); }
                catch (DllNotFoundException) { _use91 = true; }
            }
            return GetState91(index, out state);
        }
    }
}
"@
}

# An array of pairs, deliberately not [ordered]@{}: PowerShell treats an integer
# indexer on an OrderedDictionary as a positional index rather than a key lookup,
# so $table[0x0200] silently returns $null instead of 'RB'.
$buttonMasks = @(
    @{ Mask = 0x0001; Name = 'Up' },     @{ Mask = 0x0002; Name = 'Down' }
    @{ Mask = 0x0004; Name = 'Left' },   @{ Mask = 0x0008; Name = 'Right' }
    @{ Mask = 0x0010; Name = 'Start' },  @{ Mask = 0x0020; Name = 'Back' }
    @{ Mask = 0x0040; Name = 'LThumb' }, @{ Mask = 0x0080; Name = 'RThumb' }
    @{ Mask = 0x0100; Name = 'LB' },     @{ Mask = 0x0200; Name = 'RB' }
    @{ Mask = 0x1000; Name = 'A' },      @{ Mask = 0x2000; Name = 'B' }
    @{ Mask = 0x4000; Name = 'X' },      @{ Mask = 0x8000; Name = 'Y' }
)

function Get-ButtonList([int]$bits) {
    $found = @()
    foreach ($entry in $buttonMasks) {
        if ($bits -band $entry.Mask) { $found += $entry.Name }
    }
    if ($found.Count -eq 0) { return '-' }
    return ($found -join '+')
}

# Per-slot observed ranges.
$stats = @{}
foreach ($i in 0..3) {
    $stats[$i] = [PSCustomObject]@{
        Index = $i
        Seen = $false; Samples = 0
        LXMin = 32767; LXMax = -32768
        LTMin = 255;   LTMax = 0
        RTMin = 255;   RTMax = 0
        ButtonSamples = 0
        Buttons = New-Object System.Collections.Generic.List[string]
    }
}

if (-not $AsObject) {
    Write-Host ''
    Write-Host '  XInput monitor - what a game actually sees' -ForegroundColor White
    Write-Host '  ------------------------------------------' -ForegroundColor DarkGray
    if ($Seconds -gt 0) { Write-Host "  watching for $Seconds seconds" -ForegroundColor Gray }
    else { Write-Host '  Ctrl+C to stop' -ForegroundColor Gray }
    Write-Host ''
}

$clock = [System.Diagnostics.Stopwatch]::StartNew()
$delay = [math]::Max(1, [int](1000 / $Rate))

try {
    while ($true) {
        if ($Seconds -gt 0 -and $clock.Elapsed.TotalSeconds -ge $Seconds) { break }

        foreach ($i in 0..3) {
            $state = New-Object Steerium.XInputState
            $result = [Steerium.XInput]::GetState([uint32]$i, [ref]$state)
            if ($result -ne 0) { continue }   # 1167 = ERROR_DEVICE_NOT_CONNECTED

            $pad = $state.Gamepad
            $s = $stats[$i]
            $s.Seen = $true
            $s.Samples++
            if ($pad.ThumbLX -lt $s.LXMin) { $s.LXMin = $pad.ThumbLX }
            if ($pad.ThumbLX -gt $s.LXMax) { $s.LXMax = $pad.ThumbLX }
            if ($pad.LeftTrigger -lt $s.LTMin) { $s.LTMin = $pad.LeftTrigger }
            if ($pad.LeftTrigger -gt $s.LTMax) { $s.LTMax = $pad.LeftTrigger }
            if ($pad.RightTrigger -lt $s.RTMin) { $s.RTMin = $pad.RightTrigger }
            if ($pad.RightTrigger -gt $s.RTMax) { $s.RTMax = $pad.RightTrigger }

            if ($pad.Buttons -ne 0) {
                $s.ButtonSamples++
                $name = Get-ButtonList ([int]$pad.Buttons)
                if (-not $s.Buttons.Contains($name)) { [void]$s.Buttons.Add($name) }
            }

            if (-not $Quiet) {
                $line = "  slot {0}   LX {1,6}   LT {2,3}   RT {3,3}   buttons {4}" -f `
                    $i, $pad.ThumbLX, $pad.LeftTrigger, $pad.RightTrigger, (Get-ButtonList ([int]$pad.Buttons))
                Write-Host "`r$line".PadRight(78) -NoNewline
            }
        }

        Start-Sleep -Milliseconds $delay
    }
}
finally {
  if ($AsObject) {
    # Hand the raw per-slot stats back to the caller (selftest.ps1) instead of printing.
    foreach ($i in 0..3) { if ($stats[$i].Seen) { $stats[$i] } }
  }
  else {
    Write-Host ''
    Write-Host ''
    Write-Host '  Observed ranges' -ForegroundColor White

    $any = $false
    foreach ($i in 0..3) {
        $s = $stats[$i]
        if (-not $s.Seen) { continue }
        $any = $true
        Write-Host ''
        Write-Host "  slot $i  ($($s.Samples) samples)" -ForegroundColor Cyan
        Write-Host ("    left stick X   {0,7} .. {1,-7}  {2}" -f $s.LXMin, $s.LXMax,
            $(if ($s.LXMax -gt $s.LXMin) { 'moving' } else { 'STATIC' }))
        Write-Host ("    left trigger   {0,7} .. {1,-7}  {2}" -f $s.LTMin, $s.LTMax,
            $(if ($s.LTMax -gt $s.LTMin) { 'moving' } else { 'STATIC' }))
        Write-Host ("    right trigger  {0,7} .. {1,-7}  {2}" -f $s.RTMin, $s.RTMax,
            $(if ($s.RTMax -gt $s.RTMin) { 'moving' } else { 'STATIC' }))
        if ($s.Buttons.Count -gt 0) {
            Write-Host ("    buttons        {0}   ({1} of {2} samples had a button down)" -f `
                ($s.Buttons -join ', '), $s.ButtonSamples, $s.Samples)
        }
        else {
            Write-Host ("    buttons        NONE seen in {0} samples" -f $s.Samples)
        }
    }

    if (-not $any) {
        Write-Host ''
        Write-Host '  No controller found in any slot.' -ForegroundColor Yellow
        Write-Host '  Is the receiver running without --no-pad, and is ViGEmBus installed?' -ForegroundColor Gray
    }
    Write-Host ''
  }
}
