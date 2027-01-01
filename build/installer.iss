; The one-file installer. installer.ps1 builds it with Inno Setup, after publish.ps1 and driver.ps1.
#ifndef Version
  #error Run installer.ps1 instead of opening this directly.
#endif

[Setup]
; Windows tells an update from a new program by this ID, so never change it.
AppId={{F87DBF81-98A1-4B53-A5EA-429DBF8444C6}
AppName=OpenX56
AppVersion={#Version}
AppPublisher=OpenX56 contributors
AppPublisherURL=https://loredous.github.io/openx56/
AppSupportURL=https://loredous.github.io/openx56/troubleshooting/
AppMutex=OpenX56.App
DefaultDirName={autopf}\OpenX56
; Setup runs the driver's scripts as an administrator, so they have to be somewhere that only administrators can change.
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
UninstallDisplayIcon={app}\OpenX56.App.exe
VersionInfoVersion={#Version}
VersionInfoProductName=OpenX56
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir=..\artifacts\release
OutputBaseFilename=OpenX56-Setup-{#Version}
SignTool=openx56
SetupLogging=yes

[Tasks]
Name: driver; Description: "Install the OpenX56 &driver (new, and only tested on one X56)"; Flags: unchecked
Name: desktop; Description: "Add a desktop &shortcut"; Flags: unchecked

[Files]
Source: "..\artifacts\setup-files\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\artifacts\driver\package\*"; DestDir: "{app}\driver\package"; Flags: ignoreversion
Source: "..\artifacts\driver\install.ps1"; DestDir: "{app}\driver"; Flags: ignoreversion
; The last file, because the driver is installed right after it.
Source: "..\artifacts\driver\uninstall.ps1"; DestDir: "{app}\driver"; Flags: ignoreversion; AfterInstall: InstallDriver

[Icons]
Name: "{autoprograms}\OpenX56"; Filename: "{app}\OpenX56.App.exe"
Name: "{autodesktop}\OpenX56"; Filename: "{app}\OpenX56.App.exe"; Tasks: desktop

[Run]
Filename: "{app}\OpenX56.App.exe"; Description: "Open OpenX56"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  RestartNeeded = 3010;

var
  DriverNeedsRestart: Boolean;

{ Runs one of the driver's scripts. Returns its exit code, and what it said. }
function RunDriverScript(const Name: String; var Said: String): Integer;
var
  Output: TExecOutput;
  Command: String;
  I: Integer;
begin
  Said := '';
  { Without this, PowerShell adds the script's source code to an error. }
  Command := '-NoProfile -ExecutionPolicy Bypass -Command "try { & ''' + ExpandConstant('{app}\driver\') + Name +
    '''; exit $LASTEXITCODE } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }"';
  if not ExecAndCaptureOutput(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Command, '', SW_HIDE, ewWaitUntilTerminated, Result, Output) then
  begin
    Said := 'Windows couldn''t start PowerShell: ' + SysErrorMessage(Result);
    Result := 1;
    Exit;
  end;
  for I := 0 to GetArrayLength(Output.StdOut) - 1 do
    Log(Name + ': ' + Output.StdOut[I]);
  for I := 0 to GetArrayLength(Output.StdErr) - 1 do
  begin
    Log(Name + ': ' + Output.StdErr[I]);
    if Trim(Output.StdErr[I]) <> '' then
      Said := Said + Output.StdErr[I] + #13#10;
  end;
end;

{ This can't wait for ssPostInstall: Setup calls NeedRestart before that. }
procedure InstallDriver();
var
  Code: Integer;
  Said: String;
begin
  if not WizardIsTaskSelected('driver') then
    Exit;
  WizardForm.StatusLabel.Caption := 'Installing the driver. This can take a minute...';
  WizardForm.FilenameLabel.Caption := '';
  Code := RunDriverScript('install.ps1', Said);
  if Code = RestartNeeded then
  begin
    DriverNeedsRestart := True;
    { It says something only if restarting isn't enough. }
    if Said <> '' then
      SuppressibleMsgBox('OpenX56 is installed, but its driver isn''t yet.' + #13#10#13#10 + Said, mbError, MB_OK, IDOK);
  end
  else if Code <> 0 then
    SuppressibleMsgBox('OpenX56 is installed, but installing its driver didn''t work.' + #13#10#13#10 + Said + #13#10 +
      'You can use OpenX56 without the driver. To try again, run this installer again.', mbError, MB_OK, IDOK);
end;

function NeedRestart(): Boolean;
begin
  Result := DriverNeedsRestart;
end;

{ The driver goes first, while its script still exists. It does nothing if the driver was never installed. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Said: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  Code := RunDriverScript('uninstall.ps1', Said);
  if Code = RestartNeeded then
    DriverNeedsRestart := True
  else if Code <> 0 then
  begin
    SuppressibleMsgBox('The OpenX56 driver couldn''t be removed, so OpenX56 is still installed.' + #13#10#13#10 + Said + #13#10 +
      'If trying again doesn''t help, restart Windows first.', mbError, MB_OK, IDOK);
    Abort;
  end;
end;

function UninstallNeedRestart(): Boolean;
begin
  Result := DriverNeedsRestart;
end;
