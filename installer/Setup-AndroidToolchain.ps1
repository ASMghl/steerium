<#
.SYNOPSIS
    Installs the minimum command-line toolchain needed to compile the phone APK.

.DESCRIPTION
    An APK is compiled output - Kotlin becomes DEX bytecode, resources become binary
    tables, and the result is zipped and signed - so a compiler is unavoidable. This
    installs only the pieces that do that work, with no Android Studio:

      Temurin JDK 17          ~182 MB   AGP 8.7 requires Java 17
      Android cmdline-tools   ~136 MB   gives us sdkmanager
      platform-tools          ~ 12 MB   adb
      platforms;android-35    ~ 60 MB   the API stubs we compile against
      build-tools;35.0.0      ~ 60 MB   aapt2, d8, zipalign, apksigner
      Gradle 8.9              ~130 MB   the build itself

    Everything lands in per-user directories, so no administrator rights are needed.
    The Android SDK goes to the standard location, so a later Android Studio install
    will pick it up rather than downloading its own copy.

    Safe to re-run: each piece is skipped if it is already there.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File installer\Setup-AndroidToolchain.ps1
#>
[CmdletBinding()]
param(
    [string]$ToolchainDir = (Join-Path $env:LOCALAPPDATA 'SteeriumToolchain'),
    [string]$SdkDir = (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
    [switch]$SkipWrapper
)

$ErrorActionPreference = 'Stop'

$JdkUrl = 'https://api.adoptium.net/v3/binary/latest/17/ga/windows/x64/jdk/hotspot/normal/eclipse'
$CmdlineToolsUrl = 'https://dl.google.com/android/repository/commandlinetools-win-13114758_latest.zip'
$GradleVersion = '8.9'
$GradleUrl = "https://services.gradle.org/distributions/gradle-$GradleVersion-bin.zip"

# build-tools 34.0.0 rather than 35: that is the version AGP 8.7.3 asks for when the
# module does not pin buildToolsVersion, and the build fails without exactly that one.
$SdkPackages = @(
    'platform-tools',
    'platforms;android-35',
    'build-tools;34.0.0'
)

function Write-Step($text) { Write-Host ''; Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "    [ok]   $text" -ForegroundColor Green }
function Write-Info($text) { Write-Host "    $text" -ForegroundColor Gray }

function Get-RemoteFile {
    param([string]$Url, [string]$Destination)

    if (Test-Path $Destination) {
        Write-Info "already downloaded: $(Split-Path $Destination -Leaf)"
        return
    }

    Write-Info "downloading $(Split-Path $Destination -Leaf)"
    $client = New-Object System.Net.WebClient
    try {
        $client.Headers.Add('User-Agent', 'Steerium-Toolchain')
        $client.DownloadFile($Url, $Destination)
    }
    finally {
        $client.Dispose()
    }
    Write-Info "got $([math]::Round((Get-Item $Destination).Length / 1MB, 1)) MB"
}

function Expand-Zip {
    param([string]$Zip, [string]$Destination)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (-not (Test-Path $Destination)) { New-Item -ItemType Directory -Path $Destination -Force | Out-Null }
    [System.IO.Compression.ZipFile]::ExtractToDirectory($Zip, $Destination)
}

[Net.ServicePointManager]::SecurityProtocol =
    [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

Write-Host ''
Write-Host '  Steerium - Android build toolchain' -ForegroundColor White
Write-Host '  =====================================' -ForegroundColor DarkGray

$cache = Join-Path $ToolchainDir 'downloads'
New-Item -ItemType Directory -Path $cache -Force | Out-Null

# ------------------------------------------------------------------- JDK ----
Write-Step 'Java 17'

$jdkRoot = Join-Path $ToolchainDir 'jdk'
$javaHome = $null

if (Test-Path $jdkRoot) {
    $javaHome = Get-ChildItem $jdkRoot -Directory |
                Where-Object { Test-Path (Join-Path $_.FullName 'bin\javac.exe') } |
                Select-Object -First 1 -ExpandProperty FullName
}

if ($javaHome) {
    Write-Ok "already installed at $javaHome"
}
else {
    $zip = Join-Path $cache 'temurin-jdk17.zip'
    Get-RemoteFile -Url $JdkUrl -Destination $zip
    Write-Info 'extracting...'
    Expand-Zip -Zip $zip -Destination $jdkRoot

    $javaHome = Get-ChildItem $jdkRoot -Directory |
                Where-Object { Test-Path (Join-Path $_.FullName 'bin\javac.exe') } |
                Select-Object -First 1 -ExpandProperty FullName

    if (-not $javaHome) { throw "the JDK archive unpacked but no bin\javac.exe was found under $jdkRoot" }
    Write-Ok $javaHome
}

$env:JAVA_HOME = $javaHome
$env:PATH = "$javaHome\bin;$env:PATH"
# Note: "java -version" writes to stderr, which PowerShell 5.1 turns into a
# terminating NativeCommandError under $ErrorActionPreference='Stop'.
# "java --version" (JDK 9+) writes to stdout, so use that.
Write-Info (& "$javaHome\bin\java.exe" --version | Select-Object -First 1)

# --------------------------------------------------------- cmdline-tools ----
Write-Step 'Android command-line tools'

$latestTools = Join-Path $SdkDir 'cmdline-tools\latest'
$sdkManager = Join-Path $latestTools 'bin\sdkmanager.bat'

if (Test-Path $sdkManager) {
    Write-Ok "already installed at $latestTools"
}
else {
    $zip = Join-Path $cache 'commandlinetools.zip'
    Get-RemoteFile -Url $CmdlineToolsUrl -Destination $zip

    $staging = Join-Path $ToolchainDir 'cmdline-staging'
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    Write-Info 'extracting...'
    Expand-Zip -Zip $zip -Destination $staging

    # The archive unpacks as cmdline-tools\... but sdkmanager insists on living
    # under <sdk>\cmdline-tools\latest\, so move it into place.
    $unpacked = Join-Path $staging 'cmdline-tools'
    if (-not (Test-Path $unpacked)) { throw "unexpected archive layout under $staging" }

    New-Item -ItemType Directory -Path (Split-Path $latestTools -Parent) -Force | Out-Null
    Move-Item $unpacked $latestTools -Force
    Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue

    if (-not (Test-Path $sdkManager)) { throw "sdkmanager.bat is still missing at $sdkManager" }
    Write-Ok $latestTools
}

$env:ANDROID_HOME = $SdkDir
$env:ANDROID_SDK_ROOT = $SdkDir

# ------------------------------------------------------------ SDK bits -----
Write-Step 'Accepting SDK licences'

# sdkmanager prompts y/n per licence and reads them from stdin. Piping into it from
# PowerShell does not reach the underlying .bat, so redirect a file in through cmd.
# Without this every package below is silently declined and sdkmanager still exits 0.
$agreeFile = Join-Path $env:TEMP 'steerium-sdk-agree.txt'
Set-Content -Path $agreeFile -Value ((1..60 | ForEach-Object { 'y' }) -join "`r`n") -Encoding ASCII

$licenseLog = Join-Path $env:TEMP 'steerium-sdk-licenses.log'
cmd /c "`"$sdkManager`" --licenses --sdk_root=`"$SdkDir`" < `"$agreeFile`" > `"$licenseLog`" 2>&1"
Remove-Item $agreeFile -Force -ErrorAction SilentlyContinue

$licenseDir = Join-Path $SdkDir 'licenses'
if (-not (Test-Path (Join-Path $licenseDir 'android-sdk-license'))) {
    throw "SDK licences were not accepted - no android-sdk-license file under $licenseDir. See $licenseLog"
}
Write-Ok "$((Get-ChildItem $licenseDir).Count) licences accepted"

Write-Step 'SDK packages'

# sdkmanager exits 0 even when it installs nothing, so verify on disk afterwards.
$installLog = Join-Path $env:TEMP 'steerium-sdk-install.log'
$quoted = ($SdkPackages | ForEach-Object { "`"$_`"" }) -join ' '
Write-Info "installing $($SdkPackages -join ', ')"
cmd /c "`"$sdkManager`" --install $quoted --sdk_root=`"$SdkDir`" > `"$installLog`" 2>&1"

$expected = @{
    'platform-tools'       = Join-Path $SdkDir 'platform-tools\adb.exe'
    'platforms;android-35' = Join-Path $SdkDir 'platforms\android-35'
    'build-tools;34.0.0'   = Join-Path $SdkDir 'build-tools\34.0.0'
}
foreach ($entry in $expected.GetEnumerator()) {
    if (-not (Test-Path $entry.Value)) {
        throw "'$($entry.Key)' did not install - $($entry.Value) is missing. See $installLog"
    }
}
Write-Ok ($SdkPackages -join ', ')

# --------------------------------------------------------------- Gradle -----
Write-Step "Gradle $GradleVersion"

$gradleRoot = Join-Path $ToolchainDir 'gradle'
$gradleBin = Join-Path $gradleRoot "gradle-$GradleVersion\bin\gradle.bat"

if (Test-Path $gradleBin) {
    Write-Ok "already installed at $gradleBin"
}
else {
    $zip = Join-Path $cache "gradle-$GradleVersion-bin.zip"
    Get-RemoteFile -Url $GradleUrl -Destination $zip
    Write-Info 'extracting...'
    Expand-Zip -Zip $zip -Destination $gradleRoot

    if (-not (Test-Path $gradleBin)) { throw "gradle.bat is missing at $gradleBin" }
    Write-Ok $gradleBin
}

# -------------------------------------------------------------- wrapper -----
if (-not $SkipWrapper) {
    Write-Step 'Generating the Gradle wrapper'

    $androidDir = Resolve-Path (Join-Path $PSScriptRoot '..\android')
    $wrapperJar = Join-Path $androidDir 'gradle\wrapper\gradle-wrapper.jar'

    if (Test-Path $wrapperJar) {
        Write-Ok 'wrapper already present'
    }
    else {
        Push-Location $androidDir
        try {
            & $gradleBin wrapper --gradle-version $GradleVersion --console=plain
            if ($LASTEXITCODE -ne 0) { throw "gradle wrapper failed with exit code $LASTEXITCODE" }
        }
        finally {
            Pop-Location
        }
        Write-Ok $wrapperJar
    }
}

# ------------------------------------------------------------------ env -----
Write-Step 'Writing the environment helper'

$envScript = Join-Path $ToolchainDir 'env.ps1'
@"
# Dot-source this to put the Steerium build toolchain on PATH:
#     . "$envScript"
`$env:JAVA_HOME = '$javaHome'
`$env:ANDROID_HOME = '$SdkDir'
`$env:ANDROID_SDK_ROOT = '$SdkDir'
`$env:PATH = "`$env:JAVA_HOME\bin;$SdkDir\platform-tools;$(Split-Path $gradleBin -Parent);`$env:PATH"
"@ | Set-Content -Path $envScript -Encoding UTF8

Write-Ok $envScript

Write-Host ''
Write-Host '  Toolchain ready.' -ForegroundColor White
Write-Host "  JAVA_HOME     $javaHome"
Write-Host "  ANDROID_HOME  $SdkDir"
Write-Host "  gradle        $gradleBin"
Write-Host ''
Write-Host '  Build the APK with:' -ForegroundColor White
Write-Host '    powershell -ExecutionPolicy Bypass -File installer\Build-Release.ps1'
Write-Host ''
