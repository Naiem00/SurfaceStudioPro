; Surface Studio Pro installer (Inno Setup 6). Build with:
;   ISCC.exe /DMyAppVersion=1.0.0 /DSourceDir=..\artifacts\publish installer\SurfaceStudioPro.iss
#define MyAppName "Surface Studio Pro"
#define MyAppExe "SurfaceStudioPro.exe"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish"
#endif

[Setup]
; Keep AppId stable across versions so upgrades replace the old install.
AppId={{B6C1E0A4-5D0F-4C0B-9E6A-6B1D7C2A9F31}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=Surface Studio Pro
AppComments=Lightweight performance, battery and storage utility for Windows 11
; Per-user install by default (no admin needed). The wizard lets the user choose "for all users".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\Surface Studio Pro
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=SurfaceStudioPro-Setup
SetupIconFile=..\src\SurfaceStudioPro.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
AppMutex=SurfaceStudioPro.SingleInstance
CloseApplications=yes
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany=Surface Studio Pro
VersionInfoDescription={#MyAppName} Setup
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
LicenseFile=..\LICENSE

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[CustomMessages]
english.RestoreAsk=Do you want to restore the original Windows power settings and undo the changes made by Surface Studio Pro before uninstalling?%n%nChoose Yes unless you want to keep the current settings.
japanese.RestoreAsk=アンインストールの前に、元の Windows 電源設定へ戻し、Surface Studio Pro が行った変更を元に戻しますか?%n%n現在の設定を維持したい場合以外は「はい」を選択してください。
english.RemoveDataAsk=Also delete Surface Studio Pro settings, backups and the change log?
japanese.RemoveDataAsk=Surface Studio Pro の設定、バックアップ、変更ログも削除しますか?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\{#MyAppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion isreadme
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    if (not UninstallSilent) and FileExists(ExpandConstant('{app}\{#MyAppExe}')) then
      if MsgBox(CustomMessage('RestoreAsk'), mbConfirmation, MB_YESNO) = IDYES then
        Exec(ExpandConstant('{app}\{#MyAppExe}'), '--restore-all', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
  if CurUninstallStep = usPostUninstall then
  begin
    if (not UninstallSilent) and DirExists(ExpandConstant('{localappdata}\SurfaceStudioPro')) then
      if MsgBox(CustomMessage('RemoveDataAsk'), mbConfirmation, MB_YESNO) = IDYES then
        DelTree(ExpandConstant('{localappdata}\SurfaceStudioPro'), True, True, True);
  end;
end;
