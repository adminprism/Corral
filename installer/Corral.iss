#define MyAppName "Corral"
#define MyAppVersion "1.1.0"
#define MyAppExeName "Corral.exe"

[Setup]
AppId={{B7E2C4A1-9D0F-4E6B-8C31-5A2F7D6E4B10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductVersion={#MyAppVersion}.0
VersionInfoTextVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppVersion}
DefaultDirName={localappdata}\Programs\Corral
DefaultGroupName=Corral
DisableProgramGroupPage=yes
AlwaysShowDirOnReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=output
OutputBaseFilename=Corral-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=no

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
Name: starticon; Description: "Create a Start menu shortcut"; Flags: unchecked

[Files]
Source: "..\src\Corral\bin\x64\Release\net8.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autodesktop}\Corral"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{autoprograms}\Corral"; Filename: "{app}\{#MyAppExeName}"; Tasks: starticon
