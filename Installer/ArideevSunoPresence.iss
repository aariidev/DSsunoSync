#define MyAppName "SunoSync by aarideev"
#ifndef MyAppVersion
#define MyAppVersion "0.4.1"
#endif
#ifndef MyAppSourceDir
#define MyAppSourceDir "..\publish"
#endif
#define MyAppPublisher "aarideev"
#define MyAppExeName "ArideevSunoPresence.exe"

[Setup]
AppId={{A2E3149B-DB2A-4B5A-A30E-0A2D3E0E0200}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\Arideev\Suno Presence
DefaultGroupName=SunoSync by aarideev
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\dist
OutputBaseFilename=ArideevSunoPresence-Setup-x64-{#MyAppVersion}
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\Assets\Arideev.ico

[Tasks]
Name: "desktopicon"; Description: "Crear acceso directo en el escritorio"; GroupDescription: "Accesos directos:"; Flags: unchecked

[Files]
Source: "{#MyAppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\SunoSync by aarideev"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\SunoSync by aarideev"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Abrir SunoSync by aarideev"; Flags: postinstall nowait skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if (CurStep = ssPostInstall) and WizardSilent then
  begin
    if ExpandConstant('{param:afterupdate|0}') = '1' then
      Exec(ExpandConstant('{app}\{#MyAppExeName}'), '', '', SW_SHOWNORMAL, ewNoWait, ResultCode)
    else
      Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--background', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  end;
end;
