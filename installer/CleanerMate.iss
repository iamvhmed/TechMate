; Cleaner Mate Official Windows x64 Installer & Clean Uninstaller
; Author: Ahmed Farahat (https://ahmedayman.me | https://github.com/iamvhmed/CleanerMate)

#define MyAppName "Cleaner Mate"
#define MyAppExeName "CleanerMate.exe"
#define MyAppVersion "2.3.0"
#define MyAppPublisher "Ahmed Farahat"
#define MyAppURL "https://ahmedayman.me"
#define MyAppSupportURL "https://github.com/iamvhmed/CleanerMate/issues"
#define MyAppUpdatesURL "https://github.com/iamvhmed/CleanerMate/releases/latest"

#ifndef StageDir
  #define StageDir "..\dist-release\stage-standalone"
#endif

#ifndef OutputDirPath
  #define OutputDirPath "..\dist-release"
#endif

[Setup]
AppId={{8E4C7A92-5D31-4B1E-9C42-7A1F6E8B2301}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppSupportURL}
AppUpdatesURL={#MyAppUpdatesURL}
DefaultDirName={autopf}\CleanerMate
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDirPath}
OutputBaseFilename=CleanerMate-v{#MyAppVersion}-Setup
SetupIconFile=..\CleanerMate\Assets\cleanermate.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\CleanerMate\Assets\cleanermate.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\cleanermate.ico"; Comment: "Cleaner Mate — Windows 11 RAM & C: Cleaner"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\cleanermate.ico"; Tasks: desktopicon; Comment: "Cleaner Mate — Windows 11 RAM & C: Cleaner"

[Run]
; Register silent elevated logon task (\CleanerMate AutoStart) and retire any legacy tasks automatically
Filename: "{app}\{#MyAppExeName}"; Parameters: "--setup-autostart"; WorkingDir: "{app}"; Flags: runhidden waituntilterminated
; Optional finish checkbox to launch Cleaner Mate immediately
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent shellexec

[UninstallRun]
; 1. Stop running CleanerMate.exe and clean up scheduled task + shortcuts
Filename: "{app}\{#MyAppExeName}"; Parameters: "--uninstall-cleanup"; WorkingDir: "{app}"; RunOnceId: "CleanerMateCleanupCli"; Flags: runhidden waituntilterminated skipifdoesntexist
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#MyAppExeName} /F"; RunOnceId: "CleanerMateStopProc"; Flags: runhidden waituntilterminated
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""CleanerMate AutoStart"" /F"; RunOnceId: "CleanerMateRemoveTask"; Flags: runhidden waituntilterminated

[UninstallDelete]
Type: files; Name: "{app}\*.old_*"
Type: files; Name: "{autoprograms}\CleanerMate.lnk"
Type: files; Name: "{autoprograms}\Cleaner Mate.lnk"
Type: dirifempty; Name: "{app}"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  { Stop any running elevated CleanerMate instance cleanly before replacing CleanerMate.exe }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM CleanerMate.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(350);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\CleanerMate');
    if DirExists(DataDir) then
    begin
      if SuppressibleMsgBox(
           'Would you also like to remove your saved Cleaner Mate settings and logs in ' + DataDir + '?',
           mbConfirmation,
           MB_YESNO or MB_DEFBUTTON2,
           IDNO) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
