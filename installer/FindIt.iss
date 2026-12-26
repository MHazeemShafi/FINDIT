#define MyAppName "FindIt"
#ifndef FindItVersion
  #define FindItVersion "0.5.0-beta.1"
#endif

[Setup]
AppId={{C3F901E4-53D4-44AD-9054-87D3CFC1ACCB}
AppName={#MyAppName}
AppVersion={#FindItVersion}
AppPublisher=FindIt Contributors
DefaultDirName={localappdata}\Programs\FindIt
DefaultGroupName=FindIt
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
UninstallDisplayName=FindIt
UninstallDisplayIcon={app}\FindIt.exe
SetupIconFile=..\src\FindIt.Desktop\app.ico
OutputDir=..\release
OutputBaseFilename=FindIt-Setup
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\release\publish-win-x64\*"; DestDir: "{app}"; Excludes: "Uninstall.*"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\FindIt"; Filename: "{app}\FindIt.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\FindIt"; Filename: "{app}\FindIt.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{group}\Uninstall FindIt"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\FindIt.exe"; Description: "{cm:LaunchProgram,FindIt}"; Flags: nowait postinstall skipifsilent

[Code]
var
  DeleteUserData: Boolean;

function InitializeUninstall(): Boolean;
begin
  Result := True;
  DeleteUserData := False;
  if not UninstallSilent then
    DeleteUserData :=
      MsgBox(
        'Do you want to permanently delete FindIt settings and index data from ' +
        ExpandConstant('{localappdata}\FindItData') + '?',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(
      HKEY_CURRENT_USER,
      'Software\Microsoft\Windows\CurrentVersion\Run',
      'FindIt');

  if (CurUninstallStep = usPostUninstall) and DeleteUserData and
     not UninstallSilent then
    DelTree(
      ExpandConstant('{localappdata}\FindItData'),
      True, True, True);
end;
