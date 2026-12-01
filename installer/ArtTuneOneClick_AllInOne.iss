#define AppName "ArtTune One-Click"
#define AppVersion "0.2.3"
[Setup]
AppId={{E78907AE-036B-44C2-B672-81003A2C5961}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=leegro
AppSupportURL=https://github.com/ArtIsWar/ArtTuneDB
DefaultDirName={autopf}\ArtTuneOneClick
DefaultGroupName={#AppName}
OutputDir=..\dist
OutputBaseFilename=ArtTuneOneClick_AllInOne_Setup
Compression=lzma2
SolidCompression=yes
LZMANumBlockThreads=4
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
MinVersion=10.0.19041
WizardStyle=modern
UninstallDisplayIcon={app}\ArtTuneOneClick.exe
CloseApplications=yes
LicenseFile=..\LICENSE
SetupLogging=yes
SetupIconFile=..\src\ArtTuneOneClick\Resources\ArtTune.ico
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"
[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\payloads\*"; DestDir: "{app}\payloads"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.partial"
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\QA-REPORT.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\ArtTuneOneClick.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ArtTuneOneClick.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\ArtTuneOneClick.exe"; Description: "Launch ArtTune One-Click"; Flags: nowait postinstall skipifsilent runascurrentuser
Filename: "{app}\ArtTuneOneClick.exe"; Flags: nowait skipifnotsilent runascurrentuser; Check: IsAppUpdate
[Code]
function IsAppUpdate(): Boolean;
begin
  Result := ExpandConstant('{param:ARTTUNEUPDATE|0}') = '1';
end;

function InitializeUninstall(): Boolean;
begin
  Result := MsgBox('Please open ArtTune One-Click and use Settings > Uninstall audio components before removing this application. Removing the application alone does not restore audio drivers. Continue removing the application?', mbConfirmation, MB_YESNO) = IDYES;
end;
