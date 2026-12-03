#define MyAppName "BitsFlash"
#define MyAppVersion "0.2.0-beta"
#define MyAppPublisher "BitsHost"
#define MyAppURL "https://github.com/BitsHost/BitsFlash"
#define MyAppExeName "BitsFlash.exe"
#define PublishDir "..\artifacts\release\BitsFlash-portable-win-x64"

[Setup]
AppId={{A8E4F0D2-6B91-4F2E-9C11-7D5E8A3B4C21}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts\release
OutputBaseFilename=BitsFlash-Setup-{#MyAppVersion}
SetupIconFile=..\assets\BitsFlash.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent
