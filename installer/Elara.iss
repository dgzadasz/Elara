; Inno Setup 6 script. Built by build.ps1 when Inno Setup is installed.
#define AppVersion "0.1.0"

[Setup]
AppId={{6B7F2C1E-4E1A-4C55-9D3E-2A8E7C0F5B11}
AppName=ELARA
AppVersion={#AppVersion}
AppPublisher=dgzadasz
AppCopyright=Copyright (c) 2026 dgzadasz. All rights reserved.
DefaultDirName={localappdata}\Programs\ELARA
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputBaseFilename=Elara-Setup-{#AppVersion}
SetupIconFile=..\src\Elara\Assets\elara.ico
UninstallDisplayIcon={app}\Elara.exe
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\dist\Elara.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\ELARA"; Filename: "{app}\Elara.exe"
Name: "{userdesktop}\ELARA"; Filename: "{app}\Elara.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Elara.exe"; Flags: nowait postinstall skipifsilent
