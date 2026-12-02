; Steerium's Windows installer.
;
; A genuine Inno Setup script rather than a custom WPF wizard built to imitate
; one. Two things that bought: the wizard shell people already recognise
; ("Select Additional Tasks", "Ready to Install", the plain uninstall confirm),
; and a real size cut - the previous wizard was a self-contained .NET app whose
; own runtime existed purely to draw those pages, layered on top of the actual
; product being installed. Inno's compiled shell is a few hundred KB of native
; code; nothing here pays for a second copy of the .NET runtime just to show a
; progress bar.
;
; Driver installation and config.json's upgrade rules stay in PowerShell
; (Install-Drivers.ps1) rather than being reimplemented in Pascal Script -
; that logic already has a signature check, a silent-then-interactive fallback,
; and version-migration rules worth keeping tested and in one place, not
; rewritten in a language this project uses nowhere else. Everything Inno's own
; declarative sections DO express well - which files go where, the shortcuts,
; the Apps & features entry, the uninstaller itself - is left to them instead
; of being hand-rolled a second time.
;
; StageDir and OutputDir are supplied by Build-Release.ps1 via ISCC's /D flag
; (see the "Building the installer" step there); this script does not lay out
; the build itself.

#ifndef StageDir
  #define StageDir "..\dist\Steerium-Setup"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define MyAppName "Steerium"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Clandex Labs"
#define MyAppExeName "SteeriumUI.exe"
; PLACEHOLDER: replace with the real site before publishing. These strings are
; what Windows shows in Apps & features and on the UAC prompt, so a dead URL
; here is a support problem, not a cosmetic one.
#define MyAppURL "https://clandex.example"
#define MyAppSupportURL "https://clandex.example/support"

[Setup]
; Fixed for the life of the product - this is how Inno recognises "the same
; app, a newer version" across installs rather than treating every version as
; unrelated. Do not regenerate this.
AppId={{17A26614-7950-4A34-8ECF-10391CCBBE6D}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppSupportURL}
AppUpdatesURL={#MyAppURL}
AppCopyright=Copyright (C) 2026 {#MyAppPublisher}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoVersion={#MyAppVersion}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=Steerium-Setup
SetupIconFile=..\assets\Steerium.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
WizardStyle=modern
WizardSmallImageFile=wizard-images\WizardSmallImage.bmp,wizard-images\WizardSmallImage-150.bmp,wizard-images\WizardSmallImage-200.bmp
WizardImageFile=wizard-images\WizardImage.bmp,wizard-images\WizardImage-150.bmp,wizard-images\WizardImage-200.bmp
Compression=lzma2/ultra64
SolidCompression=yes
LicenseFile=EULA.txt
; Unsigned (no code-signing certificate), same as every build this project has
; shipped - SmartScreen still shows its own warning regardless of installer
; framework, and that is a separate, unrelated concern to fix later. Simply
; omitting SignTool is how Inno itself expresses "do not sign."

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
; The stock Welcome text plus one line the old wizard's Welcome page carried as
; a callout: the phone app is not part of this installer.
WelcomeLabel2=This will install [name/ver] on your computer, and set up the ViGEmBus driver so games see a real controller.%n%nThe phone app is a separate download - Steerium-Phone.apk installs on the phone, not from here.%n%nIt is recommended that you close all other applications before continuing.

[Tasks]
Name: "withvjoy"; Description: "Also install vJoy (wheel device instead of a gamepad) - most people should leave this off"; GroupDescription: "Options:"; Flags: unchecked
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"

[Files]
Source: "{#StageDir}\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#StageDir}\prereq\ViGEmBus_*.exe"; DestDir: "{app}\Redist"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#StageDir}\prereq\vjoy\*"; DestDir: "{app}\Redist"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#StageDir}\prereq\platform-tools\*"; DestDir: "{app}\platform-tools"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "Install-Drivers.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Selftest.bat"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
; Legal documents. Third-party licences in particular are a redistribution
; obligation, not a courtesy - BSD-3 and Apache-2.0 both require the notice to
; travel with the binaries, so these ship installed rather than only on a website.
Source: "EULA.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\legal\PRIVACY-POLICY.md"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\tools\fake-phone.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\tools\xinput-monitor.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\tools\selftest.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\tools\telemetry-tap.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\tools\Install-Phone-App.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; Piped through cmd.exe purely for ">" log redirection - Inno's own [Run] talks
; to CreateProcess directly with no shell involved, so this is the simplest way
; to leave a paper trail for driver installs that happen with runhidden and so
; have no console anyone could otherwise watch.
Filename: "{cmd}"; Parameters: "/C powershell.exe -NoProfile -ExecutionPolicy Bypass -File ""{app}\Install-Drivers.ps1"" -InstallDir ""{app}"" -RedistDir ""{app}\Redist""{code:GetVJoyArg} > ""%TEMP%\Steerium-Install.log"" 2>&1"; StatusMsg: "Installing drivers..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "Open Steerium now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "taskkill.exe"; Parameters: "/IM Steerium.exe /F"; Flags: runhidden; RunOnceId: "StopSteeriumConsole"
Filename: "taskkill.exe"; Parameters: "/IM SteeriumUI.exe /F"; Flags: runhidden; RunOnceId: "StopSteeriumUI"

[Code]
function GetVJoyArg(Param: String): String;
begin
  if WizardIsTaskSelected('withvjoy') then
    Result := ' -WithVJoy'
  else
    Result := '';
end;
