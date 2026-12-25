#define MyAppName "Unbinder"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "UnbinderOperation"
#define MyAppExeName "Unbinder.exe"

[Setup]
AppId={{A8B5C39E-8D7D-4C5B-A0B9-7F2A5D1C9E61}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Unbinder
DefaultGroupName=Unbinder
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\artifacts\release
OutputBaseFilename=Unbinder-Setup
SetupIconFile=..\src\Unbinder.App\Unbinder-Icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
VersionInfoVersion=0.1.0.0
VersionInfoProductName=Unbinder
VersionInfoCompany=UnbinderOperation
VersionInfoDescription=Unreal Engine archive and package explorer

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "launchafterinstall"; Description: "Launch Unbinder after installation"; GroupDescription: "Additional options:"; Flags: unchecked

[Files]
Source: "..\artifacts\Unbinder-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Unbinder"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Unbinder"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Unbinder"; Flags: nowait postinstall skipifsilent; Tasks: launchafterinstall

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Unbinder\Temp"
