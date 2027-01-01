#ifndef AppVersion
  #define AppVersion "2.1.0"
#endif

#define AppName "ShortcutHook"
#define AppPublisher "Veera Bharath"

[Setup]
AppId={{6A7E9FD9-4BE6-4CB8-92F8-1F7855D1A8A3}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/veera-bharath/ShortcutHook
AppSupportURL=https://github.com/veera-bharath/ShortcutHook/issues
DefaultDirName={localappdata}\Programs\ShortcutHook
DefaultGroupName=ShortcutHook
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\ShortcutHookUI\Assets\ShortcutHook.ico
UninstallDisplayIcon={app}\ShortcutHook.exe
OutputDir=..\build
OutputBaseFilename=ShortcutHook-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
CloseApplicationsFilter=ShortcutHook.exe,ShortcutHookUI.exe,ShortcutHookDaemon.exe
RestartApplications=no
Uninstallable=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Dirs]
Name: "{localappdata}\ShortcutHook"; Flags: uninsneveruninstall

[Files]
Source: "..\ShortcutHookUI\bin\Release\net8.0-windows\win-x64\publish\ShortcutHook.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\ShortcutHook\ShortcutHook"; Filename: "{app}\ShortcutHook.exe"; WorkingDir: "{app}"
Name: "{userstartup}\ShortcutHook"; Filename: "{app}\ShortcutHookDaemon.exe"; WorkingDir: "{localappdata}\ShortcutHook"; Check: WasStartupEnabled

[InstallDelete]
Type: files; Name: "{userprograms}\ShortcutHook\ShortcutHook UI.lnk"
Type: files; Name: "{userdesktop}\ShortcutHook UI.lnk"
Type: files; Name: "{userstartup}\ShortcutHook.lnk.lnk"

[Registry]
Root: HKCU; Subkey: "Software\ShortcutHook"; ValueType: string; ValueName: "AppInstallPath"; ValueData: "{app}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ShortcutHook"; ValueType: dword; ValueName: "SetupComplete"; ValueData: "1"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\ShortcutHook"; ValueType: string; ValueName: "InstalledVersion"; ValueData: "{#AppVersion}"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\ShortcutHook.exe"; Description: "Launch ShortcutHook"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ShortcutHookDaemon.exe"; Flags: runhidden waituntilterminated; RunOnceId: "StopShortcutHookDaemon"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ShortcutHook.exe"; Flags: runhidden waituntilterminated; RunOnceId: "StopShortcutHook"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ShortcutHookUI.exe"; Flags: runhidden waituntilterminated; RunOnceId: "StopLegacyShortcutHookUI"

[UninstallDelete]
Type: files; Name: "{app}\ShortcutHookDaemon.exe"

[Code]
var
  PreviousAppRoot: String;
  RemovePreviousBinaries: Boolean;
  StartupWasEnabled: Boolean;

function DataRoot: String;
begin
  Result := ExpandConstant('{localappdata}\ShortcutHook');
end;

function LegacyRoot: String;
begin
  Result := 'C:\Tools\ShortcutHook';
end;

function SamePath(const LeftPath, RightPath: String): Boolean;
begin
  Result := CompareText(ExpandFileName(LeftPath), ExpandFileName(RightPath)) = 0;
end;

function HasPreviousBinaries: Boolean;
var
  CurrentProgramRoot: String;
begin
  CurrentProgramRoot := ExpandConstant('{localappdata}\Programs\ShortcutHook');
  Result :=
    ((PreviousAppRoot <> '') and
     (not SamePath(PreviousAppRoot, CurrentProgramRoot)) and
     (FileExists(AddBackslash(PreviousAppRoot) + 'ShortcutHookUI.exe') or
      FileExists(AddBackslash(PreviousAppRoot) + 'ShortcutHook.exe'))) or
    FileExists(AddBackslash(CurrentProgramRoot) + 'ShortcutHookUI.exe') or
    FileExists(AddBackslash(DataRoot) + 'ShortcutHookDaemon.exe') or
    FileExists(AddBackslash(DataRoot) + 'ShortcutHookUI.exe') or
    FileExists(AddBackslash(LegacyRoot) + 'ShortcutHookDaemon.exe') or
    FileExists(AddBackslash(LegacyRoot) + 'ShortcutHookUI.exe');
end;

function InitializeSetup: Boolean;
begin
  PreviousAppRoot := '';
  RegQueryStringValue(HKCU, 'Software\ShortcutHook', 'AppInstallPath', PreviousAppRoot);
  StartupWasEnabled := FileExists(ExpandConstant('{userstartup}\ShortcutHook.lnk'));
  RemovePreviousBinaries := False;

  if HasPreviousBinaries then
    RemovePreviousBinaries :=
      MsgBox(
        'An existing ShortcutHook installation was found. Your settings will be preserved. ' +
        'Remove only the recognized old ShortcutHook executable files after installing the update?',
        mbConfirmation, MB_YESNO) = IDYES;

  Result := True;
end;

function WasStartupEnabled: Boolean;
begin
  Result := StartupWasEnabled;
end;

function CopyVerified(const SourcePath, DestinationPath, BackupDir: String;
                      const ReplaceExisting: Boolean): Boolean;
var
  BackupPath: String;
  ExistingBackupPath: String;
  ExistingHash: String;
  SourceHash: String;
begin
  Result := True;
  if not FileExists(SourcePath) then
    Exit;
  if FileExists(DestinationPath) and not ReplaceExisting then
    Exit;

  if not ForceDirectories(BackupDir) then
  begin
    Result := False;
    Exit;
  end;

  if FileExists(DestinationPath) then
  begin
    ExistingBackupPath := AddBackslash(BackupDir) + 'existing-' + ExtractFileName(DestinationPath);
    if not CopyFile(DestinationPath, ExistingBackupPath, True) then
    begin
      Result := False;
      Exit;
    end;
    ExistingHash := GetSHA256OfFile(DestinationPath);
    if (ExistingHash = '') or (ExistingHash <> GetSHA256OfFile(ExistingBackupPath)) then
    begin
      Result := False;
      Exit;
    end;
  end;

  BackupPath := AddBackslash(BackupDir) + 'legacy-' + ExtractFileName(SourcePath);
  if not CopyFile(SourcePath, BackupPath, True) then
  begin
    Result := False;
    Exit;
  end;

  SourceHash := GetSHA256OfFile(SourcePath);
  if (SourceHash = '') or (SourceHash <> GetSHA256OfFile(BackupPath)) then
  begin
    Result := False;
    Exit;
  end;

  if not ForceDirectories(ExtractFileDir(DestinationPath)) then
  begin
    Result := False;
    Exit;
  end;
  if FileExists(DestinationPath) and not DeleteFile(DestinationPath) then
  begin
    Result := False;
    Exit;
  end;
  if not CopyFile(SourcePath, DestinationPath, True) then
  begin
    Result := False;
    Exit;
  end;

  if SourceHash <> GetSHA256OfFile(DestinationPath) then
  begin
    DeleteFile(DestinationPath);
    Result := False;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
  OldRoot: String;
  BackupDir: String;
begin
  Result := '';

  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ShortcutHookDaemon.exe',
       '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ShortcutHook.exe',
       '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ShortcutHookUI.exe',
       '', SW_HIDE, ewWaitUntilTerminated, ExitCode);

  if FileExists(AddBackslash(DataRoot) + 'shortcuts.json') then
    Exit;

  OldRoot := LegacyRoot;
  if not FileExists(AddBackslash(OldRoot) + 'shortcuts.json') then
    Exit;

  BackupDir := AddBackslash(DataRoot) + 'migration-backup\' +
               GetDateTimeString('yyyymmddhhnnss', '', '');

  if not CopyVerified(AddBackslash(OldRoot) + 'shortcuts.key',
                      AddBackslash(DataRoot) + 'shortcuts.key', BackupDir, True) or
     not CopyVerified(AddBackslash(OldRoot) + 'shortcuts.json',
                      AddBackslash(DataRoot) + 'shortcuts.json', BackupDir, False) or
     not CopyVerified(AddBackslash(OldRoot) + 'pause.state',
                      AddBackslash(DataRoot) + 'pause.state', BackupDir, False) or
     not CopyVerified(AddBackslash(OldRoot) + 'ShortcutHook.log',
                      AddBackslash(DataRoot) + 'ShortcutHook.log', BackupDir, False) then
    Result := 'ShortcutHook could not safely migrate the existing configuration. ' +
              'The previous files were left untouched. Resolve the file access issue and run setup again.';
end;

function ExtractInstalledDaemon(): Boolean;
var
  ExitCode: Integer;
begin
  Result :=
    Exec(ExpandConstant('{app}\ShortcutHook.exe'),
         '--extract-daemon "' + ExpandConstant('{app}\ShortcutHookDaemon.exe') + '"',
         '', SW_HIDE, ewWaitUntilTerminated, ExitCode) and
    (ExitCode = 0) and
    FileExists(ExpandConstant('{app}\ShortcutHookDaemon.exe'));
end;

function DeleteKnownBinary(const FilePath, CurrentProgramRoot: String): Boolean;
begin
  Result := True;
  if not FileExists(FilePath) then
    Exit;
  if SamePath(FilePath, AddBackslash(CurrentProgramRoot) + 'ShortcutHook.exe') then
    Exit;
  Result := DeleteFile(FilePath);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  FailedCleanup: Boolean;
  CurrentProgramRoot: String;
begin
  if CurStep = ssPostInstall then
  begin
    if not ExtractInstalledDaemon then
    begin
      MsgBox('ShortcutHook was installed, but the daemon could not be extracted. ' +
             'Check the log under %LOCALAPPDATA%\ShortcutHook and run setup again.',
             mbError, MB_OK);
      Exit;
    end;

    if not RemovePreviousBinaries then
      Exit;

    CurrentProgramRoot := ExpandConstant('{app}');
    FailedCleanup :=
      ((PreviousAppRoot <> '') and
       (not DeleteKnownBinary(AddBackslash(PreviousAppRoot) + 'ShortcutHookUI.exe', CurrentProgramRoot) or
        not DeleteKnownBinary(AddBackslash(PreviousAppRoot) + 'ShortcutHook.exe', CurrentProgramRoot))) or
      (not DeleteKnownBinary(AddBackslash(CurrentProgramRoot) + 'ShortcutHookUI.exe', CurrentProgramRoot)) or
      (not DeleteKnownBinary(AddBackslash(DataRoot) + 'ShortcutHookDaemon.exe', CurrentProgramRoot)) or
      (not DeleteKnownBinary(AddBackslash(DataRoot) + 'ShortcutHookUI.exe', CurrentProgramRoot)) or
      (not DeleteKnownBinary(AddBackslash(LegacyRoot) + 'ShortcutHookDaemon.exe', CurrentProgramRoot)) or
      (not DeleteKnownBinary(AddBackslash(LegacyRoot) + 'ShortcutHookUI.exe', CurrentProgramRoot));

    if FailedCleanup then
      MsgBox('ShortcutHook was installed, but one or more old executable files could not be removed. ' +
             'Your settings and other files were not deleted.', mbError, MB_OK);
  end;
end;
