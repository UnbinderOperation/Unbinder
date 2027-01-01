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
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
; Simplified Chinese is not bundled with every Inno Setup version.
#if FileExists(CompilerPath + "Languages\ChineseSimplified.isl")
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#else
  #pragma message "ChineseSimplified.isl not found; installer built without Simplified Chinese."
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "launchafterinstall"; Description: "{cm:LaunchProgram,Unbinder}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\artifacts\Unbinder-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Unbinder"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Unbinder"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,Unbinder}"; Flags: nowait postinstall skipifsilent; Tasks: launchafterinstall

[Code]
// Hands the installer language to the app. A language already chosen in the app is kept.
function AppLanguageCode(): String;
begin
  case ActiveLanguage() of
    'german': Result := 'de';
    'french': Result := 'fr';
    'spanish': Result := 'es';
    'brazilianportuguese': Result := 'pt-BR';
    'polish': Result := 'pl';
    'japanese': Result := 'ja';
    'chinesesimplified': Result := 'zh-CN';
  else
    Result := 'en';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Folder, Setting: String;
begin
  if CurStep <> ssPostInstall then
    Exit;
  Folder := ExpandConstant('{localappdata}\Unbinder');
  Setting := Folder + '\language.txt';
  if (not FileExists(Setting)) and ForceDirectories(Folder) then
    SaveStringToFile(Setting, AppLanguageCode(), False);
end;

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Unbinder\Temp"
