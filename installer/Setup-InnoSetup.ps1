<#
.SYNOPSIS
    Installs the Inno Setup compiler (ISCC.exe), used to build the Windows
    installer wizard.

.DESCRIPTION
    Inno Setup is what actually produces dist\Steerium-Setup.exe: a compiled
    native wizard - the "Select Additional Tasks" / "Ready to Install" pages
    users already recognise from thousands of other installers - rather than a
    self-contained .NET app built to imitate one. That is also most of where the
    installer's own size comes from: the wizard shell here is a few hundred KB of
    native code, not another full WPF runtime layered on top of the product being
    installed.

    Installed silently to a per-user directory - Inno Setup's own installer is,
    fittingly, built with Inno Setup, so it takes the same /VERYSILENT family of
    flags used throughout this project's other driver installs.

    Safe to re-run: skipped if ISCC.exe is already where this expects it.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File installer\Setup-InnoSetup.ps1
#>
[CmdletBinding()]
param(
    [string]$ToolchainDir = (Join-Path $env:LOCALAPPDATA 'SteeriumToolchain\InnoSetup')
)

$ErrorActionPreference = 'Stop'

# Pinned to the 6.x line rather than the newer 7.x split x86/x64 release: 6.x is
# the long-established, widely-deployed version every WizardStyle=modern script
# (this one included) is written against.
$InnoVersion = '6.7.3'
$InnoUrl = "https://github.com/jrsoftware/issrc/releases/download/is-6_7_3/innosetup-$InnoVersion.exe"

# Write-Host's behaviour depends on how this script was invoked: dot-sourced or
# run directly in the same session, it bypasses the output stream as intended -
# but launched as a child process (`powershell -File ...`, which is how
# Build-Release.ps1 calls this) with no interactive host attached, it falls back
# to writing straight to stdout instead, landing in the same stream as the ISCC
# path this returns and corrupting it. Routing status text to stderr explicitly
# keeps stdout clean in every invocation style, not just the common one.
function Say($text) {
    [Console]::Error.WriteLine($text)
}

function Get-IsccPath {
    param([string]$Dir)
    $candidate = Join-Path $Dir 'ISCC.exe'
    if (Test-Path $candidate) { return $candidate }
    return $null
}

$existing = Get-IsccPath -Dir $ToolchainDir
if ($existing) {
    Say "Inno Setup already installed: $existing"
    return $existing
}

# Also check a system-wide install (e.g. someone already has Inno Setup for other
# projects) before downloading a second copy.
foreach ($candidate in @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
)) {
    if (Test-Path $candidate) {
        Say "Using existing system install: $candidate"
        return $candidate
    }
}

Say "Downloading Inno Setup $InnoVersion..."
$installer = Join-Path $env:TEMP "innosetup-$InnoVersion.exe"
[Net.ServicePointManager]::SecurityProtocol =
    [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$client = New-Object System.Net.WebClient
try {
    $client.Headers.Add('User-Agent', 'Steerium-Toolchain-Setup')
    $client.DownloadFile($InnoUrl, $installer)
}
finally {
    $client.Dispose()
}

$signature = Get-AuthenticodeSignature -FilePath $installer
if ($signature.Status -ne 'Valid') {
    throw "Inno Setup installer signature is '$($signature.Status)', not Valid - refusing to run it."
}

New-Item -ItemType Directory -Path $ToolchainDir -Force | Out-Null

Say "Installing to $ToolchainDir (silent, per-user, no admin rights needed)..."
$proc = Start-Process -FilePath $installer `
    -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/DIR=`"$ToolchainDir`"", '/CURRENTUSER' `
    -Wait -PassThru

Remove-Item $installer -Force -ErrorAction SilentlyContinue

$iscc = Get-IsccPath -Dir $ToolchainDir
if (-not $iscc) {
    throw "Inno Setup installed (exit code $($proc.ExitCode)) but ISCC.exe is not at $ToolchainDir"
}

Say "Inno Setup ready: $iscc"
return $iscc
