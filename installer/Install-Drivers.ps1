<#
.SYNOPSIS
    Installs ViGEmBus (and optionally vJoy), and writes config.json. Called from
    the Inno Setup wizard's [Run] step - not meant to be double-clicked.

.DESCRIPTION
    Everything that used to be Install-Steerium.ps1's job EXCEPT this has moved
    to the .iss script itself: copying the app, creating shortcuts, and
    registering the Apps & features entry are all things Inno Setup does
    natively and tracks for its own uninstaller, so doing them here too would
    mean two systems fighting over the same files. What is left is the part
    Inno's declarative model genuinely cannot express - installing a kernel
    driver with a signature check and a fallback path, and writing structured
    JSON with upgrade rules for a config file that might already exist from a
    previous version.

    Runs with no console window (Inno's runhidden), so this must never prompt
    for input - there would be nothing to type into. Every choice comes in as a
    parameter instead.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Install-Drivers.ps1 -InstallDir "C:\Program Files\Steerium" -RedistDir "C:\Program Files\Steerium\Redist"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$InstallDir,
    [Parameter(Mandatory)] [string]$RedistDir,
    [switch]$WithVJoy
)

$ErrorActionPreference = 'Stop'

function Test-Elevated {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)
}

$script:Problems = New-Object System.Collections.ArrayList

# No colour, no Write-Host formatting flourishes: this runs with no console
# attached (Inno's runhidden), so the only audience for any of this is whoever
# later reads %TEMP%\Steerium-Install.log (see the bottom of this file) or the
# transcript Inno keeps of everything a [Run] step printed to stdout.
function Write-Step($text)  { Write-Output ''; Write-Output "== $text ==" }
function Write-Ok($text)    { Write-Output "  [ok]   $text" }
function Write-Info($text)  { Write-Output "  $text" }
function Write-Warn2($text) { Write-Output "  [warn] $text" }

function Add-Problem($text) {
    [void]$script:Problems.Add($text)
    Write-Output "  [problem] $text"
}

# A surviving service registry key is NOT proof the driver is installed - an
# uninstall (or a failed one) routinely leaves the key behind with the .sys file
# already deleted and Start set to 4 (disabled). Seen firsthand on the dev
# machine: ViGEmBus key present, ViGEmBus.sys absent, service disabled, and the
# old key-only check happily reported "already installed" and skipped the
# install, leaving nothing that could actually create a virtual pad.
#
# The driver binary on disk is the artifact that cannot be faked by a leftover,
# so that is what gets checked - plus the disabled flag, since a driver Windows
# has been told never to load is not installed in any sense that matters here.
function Test-ViGEmBus {
    $key = 'HKLM:\SYSTEM\CurrentControlSet\Services\ViGEmBus'
    if (-not (Test-Path $key)) { return $false }

    $props = Get-ItemProperty $key -ErrorAction SilentlyContinue
    if (-not $props) { return $false }

    # SERVICE_DISABLED. The driver will never load, whatever else is true.
    if ($props.Start -eq 4) { return $false }

    $imagePath = [string]$props.ImagePath
    if (-not $imagePath) { return $false }

    # ImagePath is kernel-style ("\SystemRoot\System32\drivers\x.sys") or a bare
    # relative path; both need expanding before they mean anything to Test-Path.
    $sys = $imagePath -replace '^\\SystemRoot\\', "$env:SystemRoot\"
    $sys = $sys -replace '^\\\?\?\\', ''
    if ($sys -notmatch '^[A-Za-z]:\\') { $sys = Join-Path $env:SystemRoot $sys }

    return Test-Path $sys
}

function Find-Adb {
    param([string]$PreferredDir)

    $bundled = Join-Path $PreferredDir 'platform-tools\adb.exe'
    if (Test-Path $bundled) { return $bundled }

    $onPath = Get-Command 'adb.exe' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    return $null
}

function Find-VJoyConfig {
    Get-ChildItem "${env:ProgramFiles}\vJoy\x64\vJoyConfig.exe", "${env:ProgramFiles}\vJoy\x86\vJoyConfig.exe" `
        -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName
}

Write-Output ''
Write-Output 'Steerium - installing drivers'
Write-Output '=============================='

if (-not (Test-Elevated)) {
    # Should be unreachable: Inno's PrivilegesRequired=admin means Windows will
    # not even start the installer without elevation, and this [Run] step
    # inherits it. Checked anyway because a silent driver install that quietly
    # does nothing is a much worse failure mode than a clear, early one.
    Add-Problem 'not running elevated - drivers cannot be installed'
    exit 1
}

# ------------------------------------------------- 1. ViGEmBus (driver) -----
Write-Step 'ViGEmBus virtual controller driver'

if (Test-ViGEmBus) {
    Write-Ok 'already installed'
}
else {
    $bundled = Get-ChildItem (Join-Path $RedistDir 'ViGEmBus_*.exe') -ErrorAction SilentlyContinue |
               Select-Object -First 1

    if (-not $bundled) {
        Add-Problem 'ViGEmBus installer is not in this bundle - the virtual controller will not start'
    }
    else {
        $signature = Get-AuthenticodeSignature -FilePath $bundled.FullName

        if ($signature.Status -ne 'Valid') {
            Add-Problem "ViGEmBus installer signature is '$($signature.Status)', not Valid - skipped rather than run unattended"
        }
        else {
            $signer = $signature.SignerCertificate.Subject
            if ($signer -match 'CN=([^,]+)') { $signer = $matches[1] }
            Write-Info "signature valid, signed by $signer"
            Write-Info 'installing silently...'

            # An Advanced Installer bundle, hence /quiet /norestart. Falls back to
            # the interactive UI only if the silent run genuinely did not take -
            # there is no hidden window to show it in normally, so this one case
            # is allowed to surface a UI rather than silently fail forever.
            $process = Start-Process -FilePath $bundled.FullName -ArgumentList '/quiet', '/norestart' `
                -Wait -PassThru -ErrorAction SilentlyContinue

            if (Test-ViGEmBus) {
                Write-Ok "driver installed (exit code $($process.ExitCode))"
            }
            else {
                Write-Warn2 "silent install returned $($process.ExitCode) without registering the driver"
                Write-Info 'falling back to the installer UI - click through it'

                $process = Start-Process -FilePath $bundled.FullName -Wait -PassThru

                if (Test-ViGEmBus) {
                    Write-Ok 'driver installed'
                }
                else {
                    Add-Problem "ViGEmBus not detected after install (exit code $($process.ExitCode)) - reboot and reinstall"
                }
            }
        }
    }
}

# ------------------------------------------- 1b. vJoy wheel (optional) ------
Write-Step 'vJoy DirectInput wheel'

if (-not $WithVJoy) {
    Write-Info 'not requested - the default Xbox pad backend does not need it'
}
else {
    $vjoySetup = Join-Path $RedistDir 'vJoySetup.exe'
    $ffbReg = Join-Path $RedistDir 'AddvJoyFFB.reg'

    if (-not (Test-Path $vjoySetup)) {
        Add-Problem 'vJoy installer is not in this bundle - the wheel backend is unavailable'
    }
    # The driver service key alone is not a reliable "already installed" signal -
    # it can outlive a broken or partial vJoy install (seen firsthand: a leftover
    # Services\vjoy key with no vJoyConfig.exe anywhere on disk, which silently
    # skipped reinstalling and left device 1 impossible to enable). Requiring
    # vJoyConfig.exe too means a stale service key alone no longer short-circuits
    # a real (re)install.
    elseif ((Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\vjoy') -and (Find-VJoyConfig)) {
        Write-Ok 'already installed'
    }
    else {
        $sig = Get-AuthenticodeSignature -FilePath $vjoySetup
        $signer = $sig.SignerCertificate.Subject
        if ($signer -match 'CN=([^,]+)') { $signer = $matches[1] }
        Write-Info "signature $($sig.Status), signed by $signer"
        Write-Info 'installing silently...'

        # An Inno Setup installer itself, hence /VERYSILENT.
        $proc = Start-Process -FilePath $vjoySetup `
            -ArgumentList '/VERYSILENT', '/NORESTART', '/SUPPRESSMSGBOXES' -Wait -PassThru

        if ((Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\vjoy') -and (Find-VJoyConfig)) {
            Write-Ok "vJoy installed (exit code $($proc.ExitCode))"
        }
        else {
            Add-Problem "vJoy not detected after install (exit code $($proc.ExitCode)) - reboot and reinstall with the vJoy option checked"
        }
    }

    # DirectInput decides whether a device is force-feedback capable by reading
    # these OEMForceFeedback keys; games in turn treat an FFB device as a wheel
    # rather than a gamepad, which is what skips the speed-sensitive steering and
    # the soft-centre curve. HKEY_CURRENT_USER, so this needs no elevation of its
    # own - vJoy ships RemvJoyFFB.reg to undo it, kept for anyone reverting by hand.
    if (Test-Path $ffbReg) {
        $ffbKey = 'HKCU:\System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD\OEMForceFeedback'

        if (Test-Path $ffbKey) {
            Write-Ok 'force-feedback registration already present'
        }
        else {
            $regExit = (Start-Process -FilePath 'reg.exe' `
                -ArgumentList 'import', """$ffbReg""" -Wait -PassThru -WindowStyle Hidden).ExitCode

            if (Test-Path $ffbKey) {
                Write-Ok 'registered - DirectInput will now report a wheel, not a gamepad'
            }
            else {
                Add-Problem "vJoy FFB registration failed (reg exit $regExit) - the game may still see a gamepad"
            }
        }
    }
    else {
        Add-Problem 'AddvJoyFFB.reg is not in this bundle - the game may treat vJoy as a gamepad'
    }

    # Enabling the driver and creating device 1 both need vJoyConfig.exe, which
    # itself needs administrator rights - already guaranteed here, unlike when
    # this ran from the old standalone script.
    $vjoyConfigExe = Find-VJoyConfig

    if (-not $vjoyConfigExe) {
        Add-Problem 'vJoyConfig.exe not found - open "Configure vJoy" and enable device 1 by hand'
    }
    else {
        & $vjoyConfigExe 'enable' 'on' *> $null
        & $vjoyConfigExe '1' '-f' '-a' 'X' 'Y' 'Z' '-b' '16' '-e' 'all' *> $null

        $report = & $vjoyConfigExe '-t' '-c' '1' 2>&1 | Out-String
        $vjoyReady = $report -notmatch '(?i)not installed or disabled'

        if ($vjoyReady) {
            Write-Ok 'device 1 enabled and configured'
        }
        else {
            # vJoyConfig fails silently either way, so this is the one point where a
            # kernel-level load failure - most commonly Memory Integrity (HVCI)
            # blocking vJoy's driver signature - actually becomes visible.
            $hvciKey = 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity'
            $hvciOn = (Test-Path $hvciKey) -and ((Get-ItemProperty $hvciKey -Name Enabled -ErrorAction SilentlyContinue).Enabled -eq 1)

            if ($hvciOn) {
                Add-Problem 'vJoy device 1 not ready - Memory Integrity (Core Isolation) is ON and is very likely why; see README.md for the two ways forward'
            }
            else {
                Add-Problem 'vJoy device 1 not confirmed working - open "Configure vJoy" by hand, or check Event Viewer > Windows Logs > System for a Kernel-PnP warning (event 219) mentioning "vjoy"'
            }
        }
    }
}

# --------------------------------------------------------------- 2. adb -----
Write-Step 'adb (Android platform-tools)'

# Not installed here - Inno's [Files] already copied the bundled platform-tools
# into {app}\platform-tools unconditionally. This only decides which copy the
# config should point at: a newer one already on this PC, if there is one,
# rather than always preferring the bundled copy.
$adbPath = Find-Adb -PreferredDir $InstallDir
if ($adbPath) {
    Write-Ok "using $adbPath"
}
else {
    Add-Problem 'adb.exe not found even in the bundled platform-tools - the app cannot open the USB tunnel'
}

# ------------------------------------------------------------ 3. config -----
Write-Step 'Writing config.json'

$configPath = Join-Path $InstallDir 'config.json'

if (Test-Path $configPath) {
    Write-Info 'existing config found - keeping your tuning, only refreshing adbPath'
    $config = Get-Content $configPath -Raw | ConvertFrom-Json
}
else {
    # Written out in full rather than minimally, so every tunable is discoverable
    # in the file. Field names and defaults must match SteeringConfig.cs; camelCase
    # names come from that class's own JsonNamingPolicy.CamelCase.
    $config = [PSCustomObject]@{
        port                               = 5005
        phonePort                          = 5005
        autoAdbForward                     = $true
        adbPath                            = ''
        steeringAxis                       = 'gravityRoll'
        invert                             = $true
        rangeDegrees                       = 900
        useRemoteRange                     = $true
        sendRumbleToPhone                  = $true
        telemetryEnabled                   = $false
        telemetryPort                      = 5300
        speedCompensation                  = 1.0
        maxSpeedGain                       = 4.0
        autoRecenter                       = $true
        autoRecenterAngleThresholdDegrees  = 10.0
        autoRecenterPedalThreshold         = 0.05
        driftStillnessDegreesPerSecond     = 8.0
        driftCorrectionFastMs              = 1200
        driftCorrectionSlowMs              = 75000
        driftDwellMs                       = 4000
        driftMaxDegrees                    = 45.0
        speedGainSmoothingMs               = 400
        hornButton                         = 'LeftThumb'
        handbrakeButton                    = 'A'
        cruiseBrakeCutoff                  = 0.5
        cruiseMinEngageThrottle            = 0.05
        output                             = 'vigem'
        vJoyDevice                         = 1
        hapticsFromTelemetry               = $true
        engineHaptics                      = 0.40
        engineHapticsThreshold             = 0.75
        slipHaptics                        = 0.85
        surfaceHaptics                     = 0.70
        hapticsScale                       = 1.0
        vJoySteeringAxis                   = 'X'
        vJoyThrottleAxis                   = 'Y'
        vJoyBrakeAxis                      = 'Z'
        deadzoneDegrees                    = 0.0
        smoothing                          = 0.35
        steeringCurve                      = 1.0
        buttonMinHoldMs                    = 60
        pedalDeadzone                      = 0.02
        throttleCurve                      = 1.0
        brakeCurve                         = 1.0
        pedalSmoothing                     = 0.6
        gearUpButton                       = 'RightShoulder'
        gearDownButton                     = 'LeftShoulder'
        acceptRemoteRecenter               = $true
        signalTimeoutMs                    = 400
        recenterHotkey                     = 'Ctrl+Alt+R'
    }
}

function Set-ConfigValue($object, [string]$name, $value) {
    if ($object.PSObject.Properties.Name -contains $name) { $object.$name = $value }
    else { $object | Add-Member -NotePropertyName $name -NotePropertyValue $value -Force }
}

# 'twistZ' was the only default this installer has ever written, so an existing
# config still carrying it hasn't been deliberately chosen - it is just the old
# default nobody had a reason to touch. gravityRoll fixes a real bug (steering
# could pick up a false reading from repositioning the phone in 3D). Anything
# other than 'twistZ' is a deliberate choice and is left alone.
if ($config.PSObject.Properties.Name -contains 'steeringAxis' -and $config.steeringAxis -eq 'twistZ') {
    Set-ConfigValue $config 'steeringAxis' 'gravityRoll'
    Write-Info 'steeringAxis upgraded from twistZ to gravityRoll (see the README)'
}

# The original while-driving correction was too fast: a sustained lean through a
# long corner sits still at a small angle, the same signature as a genuinely idle
# wheel, so at a 20-second time constant a corner held for 15 seconds had already
# eroded past half its angle - the car appearing to straighten itself mid-corner.
# As with steeringAxis, a config still holding the exact old default has not had it
# deliberately chosen; any other value is a real choice and is left alone.
if ($config.PSObject.Properties.Name -contains 'driftCorrectionSlowMs' -and
    $config.driftCorrectionSlowMs -eq 20000) {
    Set-ConfigValue $config 'driftCorrectionSlowMs' 75000
    Write-Info 'drift correction slowed so it stops eroding held cornering lines'
}

# Cruise control used to be a telemetry-driven speed-hold and is now a throttle
# lock, so these three tuned a controller that no longer exists.
foreach ($dead in @('cruiseMarginKph', 'cruiseMaxThrottle', 'cruiseMinEngageSpeedKph')) {
    if ($config.PSObject.Properties.Name -contains $dead) {
        $config.PSObject.Properties.Remove($dead)
        Write-Info "removed $dead (cruise control is a throttle lock now)"
    }
}

if ($config.PSObject.Properties.Name -notcontains 'handbrakeButton') {
    Set-ConfigValue $config 'handbrakeButton' 'A'
}
if ($config.PSObject.Properties.Name -notcontains 'cruiseMinEngageThrottle') {
    Set-ConfigValue $config 'cruiseMinEngageThrottle' 0.05
}

if ($adbPath) { Set-ConfigValue $config 'adbPath' $adbPath }

if ($WithVJoy) {
    Set-ConfigValue $config 'output' 'vjoy'
    Write-Info 'output set to the vjoy wheel backend'
}

$config | ConvertTo-Json -Depth 5 | Set-Content -Path $configPath -Encoding UTF8
Write-Ok $configPath

# --------------------------------------------------------------- summary ----
Write-Output ''
if ($script:Problems.Count -gt 0) {
    Write-Output 'Finished with problems:'
    foreach ($problem in $script:Problems) { Write-Output "  - $problem" }
    exit 1
}

Write-Output 'Drivers installed.'
exit 0
