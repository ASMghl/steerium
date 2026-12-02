<#
.SYNOPSIS
    Pushes Steerium-Phone.apk onto a USB-connected Android phone.

.DESCRIPTION
    A convenience, not a requirement. The APK is an ordinary sideloadable file -
    copying it to the phone and tapping it works just as well, and is the only
    option if the phone never touches this PC. This exists for the common case
    where it is already plugged in.

    It deliberately lives outside the Windows installer: the phone app installs
    on a different device by a different mechanism, so making Windows setup
    responsible for it only means you cannot get the phone app without running
    Windows setup.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Install-Phone-App.ps1

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Install-Phone-App.ps1 -Apk D:\Steerium-Phone.apk
#>
[CmdletBinding()]
param(
    [string]$Apk,
    [string]$AdbPath
)

$ErrorActionPreference = 'Stop'

function Write-Info($m) { Write-Host "    $m" -ForegroundColor Gray }
function Write-Ok($m)   { Write-Host "    [ok]   $m" -ForegroundColor Green }
function Write-Bad($m)  { Write-Host "    $m" -ForegroundColor Red }

$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }

Write-Host ''
Write-Host '  Steerium - phone app installer' -ForegroundColor White
Write-Host '  --------------------------------' -ForegroundColor DarkGray
Write-Host ''

# ------------------------------------------------------------------- APK ----
if (-not $Apk) {
    # Beside this script, then the repo's dist folder, then the working directory -
    # covering "unzipped next to the download", "run from a clone", and "cd'd to
    # wherever the file is".
    $candidates = @(
        (Join-Path $scriptDir 'Steerium-Phone.apk'),
        (Join-Path $scriptDir '..\dist\Steerium-Phone.apk'),
        (Join-Path (Get-Location) 'Steerium-Phone.apk')
    )
    $Apk = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

if (-not $Apk -or -not (Test-Path $Apk)) {
    Write-Bad 'Steerium-Phone.apk not found.'
    Write-Info 'Pass one explicitly:  -Apk <path to Steerium-Phone.apk>'
    Write-Info 'It is a separate download from the Windows installer.'
    Write-Host ''
    exit 1
}

$Apk = (Resolve-Path $Apk).Path
Write-Info "apk    $Apk ($([math]::Round((Get-Item $Apk).Length / 1MB, 1)) MB)"

# ------------------------------------------------------------------- adb ----
if (-not $AdbPath) {
    $onPath = Get-Command adb -ErrorAction SilentlyContinue
    $candidates = @(
        $(if ($onPath) { $onPath.Source }),
        (Join-Path $env:LOCALAPPDATA 'Programs\Steerium\platform-tools\adb.exe'),
        (Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'),
        (Join-Path $scriptDir 'platform-tools\adb.exe')
    )
    $AdbPath = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

if (-not $AdbPath) {
    Write-Bad 'adb was not found, so the APK cannot be pushed from here.'
    Write-Info 'Copy the APK to the phone and tap it to install instead - that needs no adb.'
    Write-Info 'Or install the Windows app, which bundles adb, and rerun this.'
    Write-Host ''
    exit 1
}

Write-Info "adb    $AdbPath"
Write-Host ''

# ---------------------------------------------------------------- device ----
$devices = & $AdbPath devices
$connected = @($devices | Where-Object { $_ -match '^\S+\s+device\s*$' })
$unauthorized = @($devices | Where-Object { $_ -match '^\S+\s+unauthorized\s*$' })

if ($unauthorized.Count -gt 0) {
    Write-Bad 'the phone is connected but has not authorised this PC.'
    Write-Info 'Unlock it and accept the "Allow USB debugging?" prompt, then rerun.'
    Write-Host ''
    exit 1
}

if ($connected.Count -eq 0) {
    Write-Bad 'no phone detected over USB.'
    Write-Info '  1. plug the phone in'
    Write-Info '  2. Settings > About phone > tap Build number 7 times'
    Write-Info '  3. Developer options > enable USB debugging'
    Write-Info '  4. accept the "Allow USB debugging?" prompt on the phone'
    Write-Info '  5. rerun this script'
    Write-Host ''
    Write-Info 'Or skip adb entirely: copy the APK to the phone and tap it.'
    Write-Host ''
    exit 1
}

Write-Info "device $($connected[0])"
Write-Host ''

# -r so this doubles as the upgrade path, rather than failing on an existing install.
& $AdbPath install -r $Apk

if ($LASTEXITCODE -eq 0) {
    Write-Host ''
    Write-Ok 'phone app installed'
    Write-Info 'Open Steerium on the phone and press Start streaming.'
    Write-Host ''
}
else {
    Write-Host ''
    Write-Bad "adb install returned $LASTEXITCODE"
    Write-Info 'Common cause: the phone already has a build signed with a different key.'
    Write-Info 'Uninstall Steerium on the phone, then rerun.'
    Write-Host ''
    exit 1
}
