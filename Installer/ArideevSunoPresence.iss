; ============================================================
; SunoSync by aarideev - versión en syncversion (fallback: 1.2.4)
; ============================================================

#define MyAppName "SunoSync by aarideev"
#ifndef MyAppVersion
  #define MyAppVersion "1.2.4"
#endif
#ifndef MyAppSourceDir
  #define MyAppSourceDir "..\publish"
#endif
#define MyAppPublisher "aarideev"
#define MyAppExeName "ArideevSunoPresence.exe"
#define MyAppURL "https://github.com/aariidev/DSsunoSync"
#define MyAppMutex "Local\aarideev.SunoSync.SingleInstance"

[Setup]
AppId={{A2E3149B-DB2A-4B5A-A30E-0A2D3E0E0200}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\Arideev\Suno Presence
DefaultGroupName=SunoSync by aarideev
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\dist
OutputBaseFilename=ArideevSunoPresence-Setup-x64-{#MyAppVersion}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
WizardSizePercent=120
SetupIconFile=..\Assets\Arideev.ico
CloseApplications=force
RestartApplications=no
WizardImageBackColor=$10111A
WizardSmallImageBackColor=$10111A
VersionInfoVersion={#MyAppVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription=Instalador de SunoSync by aarideev
VersionInfoProductName={#MyAppName}
VersionInfoCopyright=Copyright (C) 2026 {#MyAppPublisher}

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
spanish.WelcomeLabel1=¡Bienvenido a SunoSync!
spanish.WelcomeLabel2=Tu música de Suno, también en Discord.%n%nUna experiencia de escucha personalizada, lista en unos pasos.
spanish.FinishedLabel=¡Todo listo para escuchar!
spanish.ClickFinish=Haz clic en Finalizar para salir.
spanish.SelectDirLabel3=SunoSync se instalará en esta carpeta:
spanish.SelectDirBrowseLabel=Para continuar, haz clic en Siguiente. Si deseas elegir otra ubicación, haz clic en Examinar.
spanish.DesktopIcon=Crear un acceso directo en el escritorio
spanish.LaunchProgram=Abrir {#MyAppName}
spanish.InstallingLabel=Preparando tu experiencia SunoSync...
spanish.StatusLabel=Un momento, casi está listo...

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "Accesos directos:"; Flags: unchecked

[Files]
Source: "{#MyAppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Sincroniza tu estado de Suno con Discord"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; Comment: "Sincroniza tu estado de Suno con Discord"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: postinstall nowait skipifsilent

[Code]
function IsAppRunning: Boolean;
begin
  Result := CheckForMutexes('{#MyAppMutex}');
end;

function KillApp(const ExeName: string): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  if IsAppRunning then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM "' + ExeName + '"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Sleep(800);
    Result := not IsAppRunning;
  end;
end;

function GetInstalledVersion: string;
var
  UninstallKey: string;
  Value: string;
begin
  Result := '';
  UninstallKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting("AppId")}_is1';
  if RegQueryStringValue(HKCU, UninstallKey, 'DisplayVersion', Value) then
    Result := Value;
end;

function VersionToInt(const Version: string): Integer;
var
  Parts: TArrayOfString;
  i, Num: Integer;
begin
  Result := 0;
  Parts := StringSplit(Version, ['.'], stExcludeEmpty);
  for i := 0 to GetArrayLength(Parts) - 1 do
  begin
    Num := StrToIntDef(Parts[i], 0);
    Result := Result * 100 + Num;
  end;
end;

function InitializeSetup: Boolean;
var
  InstalledVersion: string;
begin
  Result := True;

  if GetWindowsVersion < $0A000000 then
  begin
    MsgBox('SunoSync requiere Windows 10 o superior.' + #13#10 +
           'Tu versión de Windows no es compatible.', mbError, MB_OK);
    Result := False;
    Exit;
  end;

  if IsAppRunning then
  begin
    if MsgBox('{#MyAppName} se está ejecutando.' + #13#10 + #13#10 +
              '¿Quieres cerrarlo para continuar con la instalación?',
              mbConfirmation, MB_YESNO) = IDYES then
    begin
      if not KillApp('{#MyAppExeName}') then
      begin
        MsgBox('No se pudo cerrar {#MyAppName}.' + #13#10 +
               'Ciérralo manualmente e intenta de nuevo.', mbError, MB_OK);
        Result := False;
        Exit;
      end;
    end
    else
    begin
      Result := False;
      Exit;
    end;
  end;

  InstalledVersion := GetInstalledVersion;
  if InstalledVersion <> '' then
  begin
    if VersionToInt(InstalledVersion) > VersionToInt('{#MyAppVersion}') then
    begin
      MsgBox('Ya hay una versión más reciente instalada (' + InstalledVersion + ').' + #13#10 +
             'La instalación se cancelará.', mbInformation, MB_OK);
      Result := False;
      Exit;
    end
    else if VersionToInt(InstalledVersion) = VersionToInt('{#MyAppVersion}') then
    begin
      if MsgBox('Ya tienes instalada la versión {#MyAppVersion}.' + #13#10 + #13#10 +
                '¿Quieres reinstalarla?', mbConfirmation, MB_YESNO) = IDNO then
      begin
        Result := False;
        Exit;
      end;
    end;
  end;
end;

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

function SunoColor(Red, Green, Blue: Byte): Longint;
begin
  Result := Red or (Green shl 8) or (Blue shl 16);
end;

procedure InitializeWizard;
begin
  WizardForm.Color := SunoColor(16, 17, 26);
  WizardForm.Font.Name := 'Segoe UI';
  WizardForm.Font.Color := SunoColor(244, 245, 251);
  WizardForm.MainPanel.Color := SunoColor(16, 17, 26);
  WizardForm.InnerPage.Color := SunoColor(16, 17, 26);
  WizardForm.WelcomeLabel1.Font.Color := SunoColor(183, 167, 255);
  WizardForm.WelcomeLabel2.Font.Color := SunoColor(181, 184, 200);
  WizardForm.PageNameLabel.Font.Color := SunoColor(183, 167, 255);
  WizardForm.PageDescriptionLabel.Font.Color := SunoColor(181, 184, 200);
  WizardForm.FinishedHeadingLabel.Font.Color := SunoColor(183, 167, 255);
  WizardForm.FinishedLabel.Font.Color := SunoColor(181, 184, 200);
  WizardForm.BeveledLabel.Font.Color := SunoColor(142, 147, 165);
  WizardForm.NextButton.Font.Color := SunoColor(255, 255, 255);
  WizardForm.BackButton.Font.Color := SunoColor(183, 167, 255);
  WizardForm.CancelButton.Font.Color := SunoColor(183, 167, 255);
  WizardForm.WelcomeLabel1.Font.Size := 18;
  WizardForm.WelcomeLabel1.Font.Style := [fsBold];
  WizardForm.WelcomeLabel2.Font.Size := 10;
end;
