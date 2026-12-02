<#
.SYNOPSIS
    Builds Steerium's two release artifacts.

.DESCRIPTION
    Produces two independent artifacts, because the two halves of Steerium install
    on different devices by completely different means.

      dist\Steerium-Setup.exe          the Windows side, a genuine Inno Setup
                                       installer (see Steerium.iss) rather than a
                                       custom wizard. Carries everything the
                                       target PC needs, so it installs with no
                                       internet connection and no toolchains:
                                       the receiver, self-contained (no .NET
                                       runtime needed on the target), the signed
                                       ViGEmBus and vJoy driver installers, and
                                       adb. One file, one UAC prompt, one uninstall
                                       entry Windows generates itself.

      dist\Steerium-Phone.apk          the phone side. Sideload it however suits -
                                       copy it over, email it, or use
                                       tools\Install-Phone-App.ps1 to push it over
                                       USB.

    The APK is deliberately not inside the Windows installer: it would make
    running Windows setup the only way to get the phone app, which is the wrong
    shape for a 1 MB file that often needs to reach a device that never touches
    this PC.

    The Inno Setup compiler is fetched automatically (installer\Setup-InnoSetup.ps1)
    the first time this runs, the same way the Android toolchain is - nothing to
    install by hand first.

    Run this on a machine with the toolchains; run dist\Steerium-Setup.exe on the
    target PC.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1

.EXAMPLE
    # stage app\ and prereq\ only, skip compiling the installer
    powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1 -SkipInstaller
#>
[CmdletBinding()]
param(
    [string]$OutputDir,
    [string]$ToolchainDir = (Join-Path $env:LOCALAPPDATA 'SteeriumToolchain'),
    [switch]$SingleFile,
    [switch]$SkipApk,
    [switch]$SkipPrereqs,
    [switch]$SkipVJoy,
    # Stages app\ and prereq\ without compiling the installer - useful for a
    # quick local check, or on a machine that cannot reach GitHub to fetch the
    # Inno Setup compiler.
    [switch]$SkipInstaller
)

$ErrorActionPreference = 'Stop'

# $PSScriptRoot is not bound while parameter defaults are evaluated, so resolve
# script-relative paths here in the body instead.
$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
if (-not $OutputDir) { $OutputDir = Join-Path $scriptDir '..\dist' }

$ViGEmVersion = '1.22.0'
$ViGEmUrl = "https://github.com/nefarius/ViGEmBus/releases/download/v$ViGEmVersion/ViGEmBus_${ViGEmVersion}_x64_x86_arm64.exe"
$PlatformToolsUrl = 'https://dl.google.com/android/repository/platform-tools-latest-windows.zip'

# vJoy, plus the registry files that make DirectInput advertise the virtual device
# as force-feedback capable - which is what makes a game treat it as a wheel.
#
# 2.1.9.1, not njz3's 2.2.1.1 this used to pin: that is the version actually
# vendored below, from the original vjoystick project rather than the fork. The
# VID_1234&PID_BEAD identity the FFB registry files target is the vJoy kernel
# driver's own USB device descriptor, which has stayed fixed across releases from
# both lineages for years, so the same two .reg files apply to either.
$VJoyVersion = '2.1.9.1'
$VJoyBase = "https://github.com/njz3/vJoy/releases/download/v2.2.1.1"
$VJoyFiles = @(
    @{ Name = 'vJoySetup.exe';    Url = "$VJoyBase/vJoySetup-2.2.1-signed.exe" },
    @{ Name = 'AddvJoyFFB.reg';   Url = "$VJoyBase/AddvJoyFFB.reg" },
    @{ Name = 'RemvJoyFFB.reg';   Url = "$VJoyBase/RemvJoyFFB.reg" }
)

# Offline-first sources for the two driver installers. Checked before any network
# request, so a build from a fresh clone with no internet access still produces a
# fully working installer - and so the exact tested copies ship every time, rather
# than whatever a re-download happens to return.
$vendorDir = Join-Path $scriptDir 'vendor'

function Write-Step($text) { Write-Host ''; Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "    [ok]   $text" -ForegroundColor Green }
function Write-Info($text) { Write-Host "    $text" -ForegroundColor Gray }
function Write-Warn2($text){ Write-Host "    [warn] $text" -ForegroundColor Yellow }

function Get-Cached {
    param([string]$Url, [string]$Destination, [string]$VendorName = '')

    if (Test-Path $Destination) {
        Write-Info "cached: $(Split-Path $Destination -Leaf)"
        return
    }

    # The offline path. installer\vendor holds the exact installer files this
    # project ships with; a name passed here means "prefer that over the network."
    if ($VendorName) {
        $vendored = Join-Path $vendorDir $VendorName
        if (Test-Path $vendored) {
            Copy-Item $vendored $Destination -Force
            Write-Info "bundled offline: $(Split-Path $Destination -Leaf)"
            return
        }
    }

    Write-Info "downloading $(Split-Path $Destination -Leaf)"
    $client = New-Object System.Net.WebClient
    try {
        $client.Headers.Add('User-Agent', 'Steerium-Bundler')
        $client.DownloadFile($Url, $Destination)
    }
    finally {
        $client.Dispose()
    }
}

[Net.ServicePointManager]::SecurityProtocol =
    [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$repoRoot = Resolve-Path (Join-Path $scriptDir '..')
$project  = Join-Path $repoRoot 'pc\Steerium\Steerium.csproj'
$stage    = Join-Path $OutputDir 'Steerium-Setup'
$phoneApk = Join-Path $OutputDir 'Steerium-Phone.apk'
$appDir   = Join-Path $stage 'app'
$prereq   = Join-Path $stage 'prereq'
$cache    = Join-Path $OutputDir 'cache'

Write-Host ''
Write-Host '  Steerium - release bundler' -ForegroundColor White
Write-Host '  -----------------------------' -ForegroundColor DarkGray

New-Item -ItemType Directory -Path $cache -Force | Out-Null

# ---------------------------------------------------------------- PC app ----
Write-Step 'Publishing the PC app (self-contained win-x64)'

# Finding "a dotnet on PATH" is not the same as finding one that can build: a
# machine can have a runtime-only install (C:\Program Files\dotnet, shipped with
# other software or left by an installer) shadowing a real SDK in the user
# profile. Publishing against that fails with "No .NET SDKs were found" rather
# than anything that points here, so test for an actual SDK, not for the exe.
function Test-HasSdk($exe) {
    if (-not $exe) { return $false }
    $sdks = & $exe --list-sdks 2>$null
    return $LASTEXITCODE -eq 0 -and $sdks
}

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not (Test-HasSdk $dotnet)) {
    $userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
    if (Test-HasSdk $userDotnet) {
        $env:DOTNET_ROOT = Split-Path $userDotnet -Parent
        $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
        Write-Info "using $userDotnet"
    }
    else {
        throw "no .NET SDK found (a runtime-only dotnet does not count). Install it from https://dotnet.microsoft.com/download/dotnet/8.0"
    }
}

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $appDir -Force | Out-Null

$publishArgs = @(
    'publish', $project,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', 'true',
    '-o', $appDir,
    '--nologo'
)
if ($SingleFile) {
    $publishArgs += '-p:PublishSingleFile=true'
    Write-Info 'single-file mode: if the virtual pad fails to start, rebuild without -SingleFile'
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

if (-not (Test-Path (Join-Path $appDir 'Steerium.exe'))) {
    throw "publish finished but Steerium.exe is missing"
}

# The WPF front end publishes into the same folder. It references the console
# project, so the two share Steerium.dll and the whole runtime - publishing them
# separately would double the bundle for no reason. Order matters only in that
# the second publish must not be single-file, which would hide the shared files
# the first one needs.
if (-not $SingleFile) {
    $uiProject = Join-Path $repoRoot 'pc\SteeriumUI\SteeriumUI.csproj'

    if (Test-Path $uiProject) {
        & dotnet publish $uiProject `
            -c Release -r win-x64 --self-contained true `
            -o $appDir --nologo
        if ($LASTEXITCODE -ne 0) { throw "publishing the front end failed with exit code $LASTEXITCODE" }

        if (-not (Test-Path (Join-Path $appDir 'SteeriumUI.exe'))) {
            throw 'the front end published but SteeriumUI.exe is missing'
        }
        Write-Ok 'SteeriumUI.exe published (the window; Steerium.exe stays as the console build)'
    }
    else {
        Write-Warn2 'pc\SteeriumUI not found, so the bundle has only the console build'
    }
}
else {
    Write-Info 'single-file mode: skipping the front end, which needs its loose files'
}

$sizeMb = [math]::Round(((Get-ChildItem $appDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1MB), 1)
Write-Ok "app folder is $sizeMb MB (no .NET runtime needed on the target)"

# ------------------------------------------------------------- phone APK ----
Write-Step 'Building the phone app'

if ($SkipApk) {
    Write-Info 'skipped (-SkipApk)'
}
else {
    $toolchainEnv = Join-Path $ToolchainDir 'env.ps1'
    if (Test-Path $toolchainEnv) {
        . $toolchainEnv
        Write-Info 'using the toolchain from Setup-AndroidToolchain.ps1'
    }

    $androidDir = Join-Path $repoRoot 'android'
    $gradleCmd = $null

    $wrapper = Join-Path $androidDir 'gradlew.bat'
    $toolchainGradle = Join-Path $ToolchainDir 'gradle\gradle-8.9\bin\gradle.bat'

    if (Test-Path $wrapper) { $gradleCmd = $wrapper }
    elseif (Test-Path $toolchainGradle) { $gradleCmd = $toolchainGradle }
    else {
        $systemGradle = Get-Command gradle -ErrorAction SilentlyContinue
        if ($systemGradle) { $gradleCmd = $systemGradle.Source }
    }

    if (-not $gradleCmd) {
        Write-Warn2 'no Gradle found - skipping the APK.'
        Write-Info  'Run installer\Setup-AndroidToolchain.ps1 first, or build the APK in'
        Write-Info  "Android Studio and copy it to: $phoneApk"
    }
    elseif (-not $env:JAVA_HOME) {
        Write-Warn2 'JAVA_HOME is not set - skipping the APK.'
        Write-Info  'Run installer\Setup-AndroidToolchain.ps1 first.'
    }
    else {
        Write-Info "gradle: $gradleCmd"
        $gradleLog = Join-Path $OutputDir 'gradle-build.log'

        Push-Location $androidDir
        try {
            # Redirected through cmd, and with the daemon disabled. A surviving
            # Gradle daemon can inherit this script's stdout handle and hold the
            # pipeline open long after the build itself finished, which is
            # indistinguishable from a hang - the bundle is complete but the
            # command never returns.
            cmd /c "`"$gradleCmd`" assembleDebug --console=plain --no-daemon > `"$gradleLog`" 2>&1"

            if ($LASTEXITCODE -ne 0) {
                Write-Warn2 "gradle failed - tail of $gradleLog"
                Get-Content $gradleLog -Tail 20 -ErrorAction SilentlyContinue |
                    ForEach-Object { Write-Info $_ }
                throw "gradle assembleDebug failed with exit code $LASTEXITCODE"
            }
            Write-Info "gradle log: $gradleLog"
        }
        finally {
            Pop-Location
        }

        $apk = Get-ChildItem (Join-Path $androidDir 'app\build\outputs\apk\debug') -Filter '*.apk' -ErrorAction SilentlyContinue |
               Select-Object -First 1

        if ($apk) {
            # Beside the Windows bundle, not inside it. The two halves install on
            # different devices by completely different means, and burying a 1 MB
            # APK inside a 120 MB Windows installer means the only way to get the
            # phone app is to run Windows setup - no emailing it to the phone, no
            # copying it to a device that never touches this PC.
            Copy-Item $apk.FullName $phoneApk -Force
            Write-Ok "Steerium-Phone.apk ($([math]::Round($apk.Length / 1MB, 1)) MB, debug-signed) - separate download"
        }
        else {
            Write-Warn2 'gradle reported success but no APK was found'
        }
    }
}

# ------------------------------------------------------------ prereqs -------
Write-Step 'Bundling the prerequisites'

if ($SkipPrereqs) {
    Write-Info 'skipped (-SkipPrereqs) - setup will download these on the target PC'
}
else {
    New-Item -ItemType Directory -Path $prereq -Force | Out-Null

    $vigemName = "ViGEmBus_${ViGEmVersion}_x64_x86_arm64.exe"
    $vigemCache = Join-Path $cache $vigemName
    try {
        Get-Cached -Url $ViGEmUrl -Destination $vigemCache -VendorName $vigemName
        Copy-Item $vigemCache (Join-Path $prereq $vigemName) -Force

        $signature = Get-AuthenticodeSignature -FilePath $vigemCache
        if ($signature.Status -eq 'Valid') {
            Write-Ok "$vigemName (signature valid)"
        }
        else {
            Write-Warn2 "$vigemName signature status is '$($signature.Status)'"
        }
    }
    catch {
        Write-Warn2 "could not fetch ViGEmBus: $($_.Exception.Message)"
        Write-Info  'setup will fall back to downloading it on the target PC'
    }

    $ptCache = Join-Path $cache 'platform-tools-latest-windows.zip'
    try {
        Get-Cached -Url $PlatformToolsUrl -Destination $ptCache
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [System.IO.Compression.ZipFile]::ExtractToDirectory($ptCache, $prereq)
        Write-Ok 'platform-tools (adb)'
    }
    catch {
        Write-Warn2 "could not stage platform-tools: $($_.Exception.Message)"
        Write-Info  'setup will fall back to downloading it on the target PC'
    }

    # vJoy is optional - only needed for the DirectInput wheel backend - but
    # bundling it means trying that path costs no extra download.
    if ($SkipVJoy) {
        Write-Info 'vJoy skipped (-SkipVJoy)'
    }
    else {
        $vjoyDir = Join-Path $prereq 'vjoy'
        New-Item -ItemType Directory -Path $vjoyDir -Force | Out-Null

        foreach ($file in $VJoyFiles) {
            $cached = Join-Path $cache $file.Name
            try {
                Get-Cached -Url $file.Url -Destination $cached -VendorName $file.Name
                Copy-Item $cached (Join-Path $vjoyDir $file.Name) -Force
            }
            catch {
                Write-Warn2 "could not fetch $($file.Name): $($_.Exception.Message)"
            }
        }

        $vjoySetup = Join-Path $vjoyDir 'vJoySetup.exe'
        if (Test-Path $vjoySetup) {
            $sig = Get-AuthenticodeSignature -FilePath $vjoySetup
            $signer = $sig.SignerCertificate.Subject
            if ($signer -match 'CN=([^,]+)') { $signer = $matches[1] }
            Write-Ok "vJoy $VJoyVersion + FFB registry (signature $($sig.Status), signed by $signer)"

            # The signer on this fork's build is not an obvious match for the
            # project, so say so rather than letting it pass unremarked.
            if ($signer -notmatch '(?i)vjoy|njz3|shaul') {
                Write-Warn2 "note: that signer name does not obviously match the vJoy project"
            }
        }
        else {
            Write-Warn2 'vJoy was not staged; the wheel backend will need a manual install'
        }
    }
}

# --------------------------------------------------------------- bundle -----
Write-Step 'Assembling the bundle'
Write-Ok "staged at $stage"

# ---------------------------------------------------------- the installer ----
#
# A genuine Inno Setup compile, not a self-contained .NET wizard built to
# imitate one - see Steerium.iss for why. app\ and prereq\, just staged above,
# are its [Files] source; everything else (Install-Drivers.ps1, README.md, the
# diagnostic tools) the .iss reads directly from the repo, so nothing further
# needs copying here.
if (-not $SkipInstaller) {
    Write-Step 'Building the installer'

    $issScript = Join-Path $scriptDir 'Steerium.iss'
    if (-not (Test-Path $issScript)) {
        Write-Warn2 'installer\Steerium.iss not found - no installer was built'
    }
    else {
        $isccSetup = Join-Path $scriptDir 'Setup-InnoSetup.ps1'

        # Setup-InnoSetup.ps1 writes its status lines to stderr specifically so
        # stdout carries nothing but the ISCC.exe path - but Windows PowerShell
        # 5.1 wraps a native child's stderr output in a NativeCommandError
        # regardless of the 2>$null redirect, and with $ErrorActionPreference
        # already 'Stop' up top, that record becomes terminating rather than
        # merely noisy. Dropping to SilentlyContinue for just this one call is
        # what actually keeps it from aborting the whole build.
        $previousErrorAction = $ErrorActionPreference
        $ErrorActionPreference = 'SilentlyContinue'
        $iscc = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $isccSetup 2>$null
        $ErrorActionPreference = $previousErrorAction

        if (-not $iscc -or -not (Test-Path $iscc)) {
            Write-Warn2 'could not obtain the Inno Setup compiler - no installer was built'
        }
        else {
            Write-Info "compiler: $iscc"

            $wizardImages = Join-Path $scriptDir 'wizard-images'
            if (-not (Test-Path (Join-Path $wizardImages 'WizardImage.bmp'))) {
                & powershell.exe -NoProfile -ExecutionPolicy Bypass `
                    -File (Join-Path $scriptDir 'Generate-WizardImages.ps1') -OutputDir $wizardImages | Out-Null
            }

            & $iscc "/DStageDir=$stage" "/DOutputDir=$OutputDir" $issScript
            if ($LASTEXITCODE -ne 0) {
                Write-Warn2 "Inno Setup compile failed with exit code $LASTEXITCODE"
            }
            else {
                $finalExe = Join-Path $OutputDir 'Steerium-Setup.exe'
                Write-Ok "$finalExe ($([math]::Round((Get-Item $finalExe).Length / 1MB, 1)) MB)"
            }
        }
    }
}

Write-Host ''
Write-Host '  Done.' -ForegroundColor White

if (Test-Path (Join-Path $OutputDir 'Steerium-Setup.exe')) {
    Write-Host '    installer : dist\Steerium-Setup.exe  - just run it' -ForegroundColor Gray
}
else {
    Write-Host '    installer : not built - pass no flags, or check the Inno Setup step above' -ForegroundColor DarkGray
}

if (Test-Path $phoneApk) {
    Write-Host '    phone     : dist\Steerium-Phone.apk   - sideload it, separate from the above' -ForegroundColor Gray
}
Write-Host ''
