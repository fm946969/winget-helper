#ifndef MyAppVersion
  #define MyAppVersion "0.1.0"
#endif

#define MyAppName "WingetHelper"
#define MyAppPublisher "fm946969"
#define MyAppExeName "WingetHelper.App.exe"

[Setup]
AppId={{8F9F4DB4-2A37-4CF1-9510-7DB6D94F0B17}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\artifacts
OutputBaseFilename=WingetHelper-Setup
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\WingetHelper"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\WingetHelper"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
