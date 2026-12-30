; Compiled by build-installer.ps1, which defines AppVersion, SourceDir, OutputDir and VcRedist,
; and for a signed build also Sign and the sign tool "sayeth"

[Setup]
AppId={{25A73E67-A72E-447A-B697-377498914C97}
AppName=Sayeth
AppVersion={#AppVersion}
AppPublisher=Volodymyr Dvernytskyi
DefaultDirName={autopf}\Sayeth
DisableProgramGroupPage=yes
; Installs for the current user, so only the Visual C++ runtime ever asks for administrator rights
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
InfoBeforeFile=..\NOTICE.txt
SetupIconFile=..\src\Sayeth.App\Assets\Sayeth.ico
UninstallDisplayIcon={app}\Sayeth.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir={#OutputDir}
; Without the version, because the website links to releases/latest/download/Sayeth-Setup.exe
OutputBaseFilename=Sayeth-Setup
#ifdef Sign
SignTool=sayeth
#endif

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
; ggml loads every backend it finds here, and one left by an older version may not match the new qwen.dll
Type: files; Name: "{app}\ggml*.dll"

[Files]
Source: "{#VcRedist}"; DestName: "vc_redist.x64.exe"; Flags: dontcopy
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.lib"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Sayeth"; Filename: "{app}\Sayeth.exe"
Name: "{autodesktop}\Sayeth"; Filename: "{app}\Sayeth.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Sayeth.exe"; Description: "{cm:LaunchProgram,Sayeth}"; Flags: nowait postinstall skipifsilent

[Code]
const
  RestartRequired = 3010;

var
  RestartForRuntime: Boolean;

{ The version is the same as in VisualCppRuntime.cs }
function NeedsVcRuntime: Boolean;
var
  Version: Int64;
begin
  Result := True;
  if GetPackedVersion(ExpandConstant('{sys}\msvcp140.dll'), Version) then
    Result := ComparePackedVersion(Version, PackVersionComponents(14, 42, 0, 0)) < 0;
end;

procedure InstallVcRuntime;
var
  ExitCode: Integer;
  Started: Boolean;
begin
  WizardForm.StatusLabel.Caption := 'Installing the Microsoft Visual C++ runtime...';
  ExtractTemporaryFile('vc_redist.x64.exe');
  Started := ShellExec('runas', ExpandConstant('{tmp}\vc_redist.x64.exe'), '/install /passive /norestart', '',
    SW_SHOW, ewWaitUntilTerminated, ExitCode);
  RestartForRuntime := Started and (ExitCode = RestartRequired);
  if NeedsVcRuntime and not RestartForRuntime then
    SuppressibleMsgBox('The Microsoft Visual C++ runtime was not installed. Until it is, Sayeth can only use the voices ' +
      'built into Windows. Run this setup again to install it.', mbInformation, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and NeedsVcRuntime then InstallVcRuntime;
end;

function NeedRestart: Boolean;
begin
  Result := RestartForRuntime;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataFolder: String;
begin
  DataFolder := ExpandConstant('{userappdata}\Sayeth');
  if (CurUninstallStep = usPostUninstall) and DirExists(DataFolder)
    and (SuppressibleMsgBox('Also delete the downloaded voices and your settings?' + #13#10#13#10 + DataFolder,
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(DataFolder, True, True, True);
end;
