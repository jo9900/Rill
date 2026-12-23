; Installs for the current user only, so it never asks for an administrator.
#ifndef AppVersion
  #error Pass /DAppVersion=x.y.z
#endif

[Setup]
AppId={{6E0B0C57-6C0B-4C5C-9E57-0B8E7F0A1D42}
AppName=Rill
AppVersion={#AppVersion}
AppPublisher=Jetstream Labs
AppCopyright=Copyright 2026 Jetstream Labs
DefaultDirName={localappdata}\Programs\Rill
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
CloseApplications=no
SetupIconFile=..\src\Rill.App\Assets\rill.ico
UninstallDisplayIcon={app}\Rill.exe
OutputDir=..\artifacts
OutputBaseFilename=Rill-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "autostart"; Description: "Start Rill when I sign in, so the virtual microphone always works"

[Files]
Source: "..\artifacts\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[InstallDelete]
Type: filesandordirs; Name: "{app}\*"

[Icons]
Name: "{autoprograms}\Rill"; Filename: "{app}\Rill.exe"

[Registry]
; The same value Rill writes from its settings.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Rill"; ValueData: """{app}\Rill.exe"" --background"; Tasks: autostart
; Rill writes this itself when asked to start at sign-in; take it away again.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Rill"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\Rill.exe"; Description: "{cm:LaunchProgram,Rill}"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Rill.exe /F"; Flags: runhidden; RunOnceId: "StopRill"

[Code]
// Rill keeps running in the notification area without a window, so stop it
// before its files are replaced.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM Rill.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;
