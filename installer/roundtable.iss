; Built by build.ps1, which passes AppVersion and Source.
#define Name "Roundtable"
#define Program "Roundtable.exe"
#define Id "{8B0C6F0E-5D0B-4E0A-9C58-6A1C7E3F2D41}"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
; Never change AppId: updates and src/Mesa.App/Updater.cs find the app by it.
AppId={{#Id}
AppName={#Name}
AppVersion={#AppVersion}
AppVerName={#Name} {#AppVersion}
AppPublisher=KndHvH
AppPublisherURL=https://github.com/KndHvH/roundtable
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#Name}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#Program}
SetupIconFile=..\assets\mesa.ico
OutputDir=..\dist
OutputBaseFilename={#Name}-Setup-{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
; Several parts at once: much faster, slightly larger.
LZMAUseSeparateProcess=yes
LZMANumBlockThreads=4
LZMABlockSize=65536
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; Asks "only for me" or "for all users". Only the second needs an administrator.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
en.SignIn=Start with Windows
pt.SignIn=Abrir junto com o Windows
en.StillOpen=Roundtable did not close. Quit it with the icon near the clock and try again.
pt.StillOpen=O Roundtable não fechou. Feche pelo ícone perto do relógio e tente de novo.
en.OtherUser=Roundtable is open for another Windows user. Quit it there, with the icon near the clock, and try again.
pt.OtherUser=O Roundtable está aberto em outro usuário do Windows. Feche lá, pelo ícone perto do relógio, e tente de novo.

en.Cable=Installing the sound cable: VB-CABLE, donationware by VB-Audio (www.vb-cable.com)
pt.Cable=Instalando o cabo de som: VB-CABLE, donationware da VB-Audio (www.vb-cable.com)

[Tasks]
; Asked once. Later the setting inside the app decides, and an update leaves it alone.
Name: "signin"; Description: "{cm:SignIn}"; Check: FirstTime
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
; First, because the installer needs it before anything else is unpacked.
Source: "close-others.ps1"; Flags: dontcopy
Source: "close-others.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\third_party\ffmpeg\README.md"; DestDir: "{app}\licenses"; DestName: "ffmpeg.md"; Flags: ignoreversion
Source: "..\third_party\vbcable\README.md"; DestDir: "{app}\licenses"; DestName: "vbcable.md"; Flags: ignoreversion
Source: "..\third_party\deepfilternet\LICENSE*"; DestDir: "{app}\licenses\deepfilternet"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Program}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Program}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#Name}"; ValueData: """{app}\{#Program}"" --engine"; Tasks: signin; Check: not IsAdminInstallMode
Root: HKLM; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#Name}"; ValueData: """{app}\{#Program}"" --signin"; Tasks: signin; Check: IsAdminInstallMode
; The app may have added it later, so uninstalling always takes it out.
Root: HKA; Subkey: "{#RunKey}"; ValueType: none; ValueName: "{#Name}"; Flags: uninsdeletevalue
; The entry from when the app was called Mesa. The choice above replaces it.
Root: HKCU; Subkey: "{#RunKey}"; ValueType: none; ValueName: "Mesa"; Flags: deletevalue; Check: OldEntry

[Run]
; Does nothing when the cable is already there. Uninstalling leaves it, because other programs may use it.
Filename: "{app}\{#Program}"; Parameters: "--cable"; StatusMsg: "{cm:Cable}"; Flags: waituntilterminated
Filename: "{app}\{#Program}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#Program}"; Flags: nowait runasoriginaluser; Check: Relaunch

[UninstallRun]
; Set up by the app the first time the sound of Windows got stuck. Anyone signed in may delete it.
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn ""Roundtable restarts the Windows sound"" /f"; Flags: runhidden; RunOnceId: "SoundTask"

[Code]
var
  Asked, WasThere: Boolean;

{ Remembered, because the answer changes while installing. }
function FirstTime: Boolean;
begin
  if not Asked then
  begin
    WasThere := RegKeyExists(HKA, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1');
    Asked := True;
  end;
  Result := not WasThere;
end;

function Relaunch: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:RELAUNCH|0}') = '1');
end;

function OldEntry: Boolean;
var
  Line: String;
begin
  Result := (not IsAdminInstallMode) and RegQueryStringValue(HKCU, '{#RunKey}', 'Mesa', Line) and (Pos('Mesa.exe" --engine', Line) > 0);
end;

{ An install for everyone shares its files with the other users who are signed in. }
function CloseOthers(Script, More: String): Boolean;
var
  Code: Integer;
begin
  Result := not IsAdminInstallMode;
  if not Result then
    Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + Script + '" -Folder "' + ExpandConstant('{app}') + '"' + More,
      '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

var
  Closed: Boolean;

function ClosedList: String;
begin
  Result := ' -List "' + ExpandConstant('{tmp}\closed.txt') + '"';
end;

{ Also after a cancelled install, as their app was closed already. }
procedure ReopenOthers;
begin
  if Closed then
  begin
    Closed := False;
    CloseOthers(ExpandConstant('{tmp}\close-others.ps1'), ClosedList + ' -Reopen');
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then ReopenOthers;
end;

procedure DeinitializeSetup;
begin
  ReopenOthers;
end;

{ The app closes itself, so the sound goes back to normal before its files change. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Exe: String;
begin
  Result := '';
  Exe := ExpandConstant('{app}\{#Program}');
  if FileExists(Exe) then
    if not ExecAsOriginalUser(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
      Result := CustomMessage('StillOpen');
  if (Result = '') and IsAdminInstallMode then
  begin
    ExtractTemporaryFile('close-others.ps1');
    Closed := True;
    if not CloseOthers(ExpandConstant('{tmp}\close-others.ps1'), ClosedList) then
      Result := CustomMessage('OtherUser');
  end;
end;

function InitializeUninstall: Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{app}\{#Program}'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
  if not Result then
    if FileExists(ExpandConstant('{app}\{#Program}')) then
      SuppressibleMsgBox(CustomMessage('StillOpen'), mbError, MB_OK, IDOK)
    else
      Result := True;
  if Result and FileExists(ExpandConstant('{app}\close-others.ps1')) then
  begin
    Result := CloseOthers(ExpandConstant('{app}\close-others.ps1'), '');
    if not Result then
      SuppressibleMsgBox(CustomMessage('OtherUser'), mbError, MB_OK, IDOK);
  end;
end;
