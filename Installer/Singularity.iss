#define AppName "Singularity Desktop"
#ifndef AppVersion
#define AppVersion "1.0.0"
#endif
#ifndef PublishDir
#define PublishDir "..\publish"
#endif
#ifndef Bootstrapper
#define Bootstrapper "MicrosoftEdgeWebview2Setup.exe"
#endif
[Setup]
AppId={{A78224D5-254D-467A-9E7E-FD9971564A09}
AppName={#AppName}
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}
AppPublisher=Singularity Interactive Desktop
DefaultDirName={localappdata}\Programs\Singularity Interactive Desktop
DefaultGroupName=Singularity Interactive Desktop
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
SetupMutex=SingularityDesktop-Setup-v1
SetupLogging=yes
#ifdef PublicSigning
SignTool=release
SignedUninstaller=yes
#endif
UninstallDisplayIcon={app}\SingularityDesktop.exe
SetupIconFile=..\SingularityDesktop\WebWallpaper\app.ico
OutputBaseFilename=Singularity-Setup
OutputDir=..\dist
Compression=lzma2
SolidCompression=yes
WizardStyle=modern dark
WizardBackColor=#1a1d23
WizardImageFile=wizard-hero.png
WizardSmallImageFile=wizard-mark.png
WizardImageBackColor=#121418
WizardSmallImageBackColor=#1a1d23
DisableWelcomePage=no
RestartApplications=no
CloseApplications=no
[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#Bootstrapper}"; DestName: "MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy
Source: "..\StartupLauncher\SingularityStartup.exe"; Flags: dontcopy
Source: "..\StartupLauncher\SingularityStartupSetup.exe"; Flags: dontcopy
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Icons]
Name: "{group}\Singularity Interactive Desktop"; Filename: "{app}\SingularityDesktop.exe"
Name: "{group}\Uninstall Singularity"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Singularity Interactive Desktop"; Filename: "{app}\SingularityDesktop.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\SingularityDesktop.exe"; Description: "Launch Singularity Desktop"; Flags: nowait postinstall skipifsilent; Check: FreshLaunch; Parameters: "--after-update"
[Messages]
WelcomeLabel2=Install or update [name/ver].%n%nYour settings will be preserved. If Singularity is already running, Setup will close it safely and restart it automatically.
[Code]
const
  WebViewKey = 'SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';
  AppLock = 'SingularityInteractiveDesktop-v3';
var
  ResumeRunning, ResumeHidden, WasClosed, Resumed: Boolean;
  StartupPage: TInputOptionWizardPage;
  StartupOverride: String;
  StartupApplied: Boolean;
function IsWindowVisible(h: HWND): Boolean;
  external 'IsWindowVisible@user32.dll stdcall';
function FindWindowNative(cls: Integer; title: String): HWND;
  external 'FindWindowW@user32.dll stdcall';
function OpenEvent(access: Cardinal; inherit: Boolean; name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(h: THandle): Boolean;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(h: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';
function GetWindowThreadProcessId(h: HWND; var pid: Cardinal): Cardinal;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function OpenProcess(access: Cardinal; inherit: Boolean; pid: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(h: THandle; timeout: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function QueryFullProcessImageName(h: THandle; flags: Cardinal; buffer: String; var chars: Cardinal): Boolean;
  external 'QueryFullProcessImageNameW@kernel32.dll stdcall';
procedure InitializeWizard();
begin
  StartupPage := CreateInputOptionPage(wpSelectTasks, 'Start with Windows',
    'Choose whether Singularity should start automatically when you sign in.',
    'Startup uses the fastest supported Windows service launch. Windows may ask for administrator approval to install the startup launcher. You can turn startup off in Singularity or Windows Startup Apps.',
    True, False);
  StartupPage.Add('Allow Singularity to start automatically at sign-in');
  StartupPage.Add('Do not start automatically');
  if RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'SingularityInteractiveDesktop') then
    StartupPage.SelectedValueIndex := 0
  else if FileExists(ExpandConstant('{localappdata}\Programs\Singularity Interactive Desktop\SingularityDesktop.exe')) then StartupPage.SelectedValueIndex := 1
  else StartupPage.SelectedValueIndex := 0;
  StartupOverride := Lowercase(ExpandConstant('{param:STARTUP|}'));
end;
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = StartupPage.ID) and WizardSilent();
end;
function StartupServicePath(): String;
begin
  Result := ExpandConstant('{commonpf64}\Singularity Startup\SingularityStartup.exe');
end;
function EnsureStartupService(): Boolean;
var code: Integer; helper, installed: String;
begin
  Result := False;
  ExtractTemporaryFile('SingularityStartup.exe');
  helper := ExpandConstant('{tmp}\SingularityStartup.exe');
  installed := StartupServicePath();
  if FileExists(installed) and (CompareText(GetSHA256OfFile(helper), GetSHA256OfFile(installed)) = 0) then begin
    if Exec(helper, '--status', '', SW_HIDE, ewWaitUntilTerminated, code) and (code = 0) then begin
      Result := True; Log('Existing high-priority startup service verified.'); exit;
    end;
  end;
  ExtractTemporaryFile('SingularityStartupSetup.exe');
  if ShellExec('runas', ExpandConstant('{tmp}\SingularityStartupSetup.exe'), '--install', '', SW_HIDE, ewWaitUntilTerminated, code) and (code = 0) then begin
    Result := Exec(helper, '--status', '', SW_HIDE, ewWaitUntilTerminated, code) and (code = 0);
  end;
  if Result then Log('High-priority startup service installed and verified.')
  else Log('High-priority startup service installation declined or failed.');
end;
procedure ApplyStartupChoice();
var code: Integer; args: String;
begin
  if StartupApplied then exit;
  StartupApplied := True;
  if WizardSilent() then begin
    if StartupOverride = 'on' then args := '--configure-startup-on'
    else if StartupOverride = 'off' then args := '--configure-startup-off'
    else exit;
  end else if StartupPage.SelectedValueIndex = 0 then args := '--configure-startup-on'
  else args := '--configure-startup-off';
  if not Exec(ExpandConstant('{app}\SingularityDesktop.exe'), args, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, code) or (code <> 0) then begin
    Log('Startup preference could not be applied.');
    if not WizardSilent() then MsgBox('Startup preference could not be saved. You can set it in Singularity settings.', mbError, MB_OK);
  end else Log('Startup preference applied: ' + args);
end;
function FreshLaunch(): Boolean;
begin
  Result := not ResumeRunning;
end;
function RecoveryJournalExists(): Boolean;
begin
  Result := FileExists(ExpandConstant('{localappdata}\Singularity\Settings\parked-icon.json')) or
    FileExists(ExpandConstant('{localappdata}\Singularity\Settings\devour-mute-lease.json')) or
    FileExists(ExpandConstant('{localappdata}\Singularity\Settings\recycle-widget-lease.json'));
end;
procedure ResumePrevious();
var code: Integer; args, exe: String;
begin
  if not WasClosed or Resumed then exit;
  exe := ExpandConstant('{app}\SingularityDesktop.exe');
  if not FileExists(exe) or RecoveryJournalExists() or CheckForMutexes(AppLock) then exit;
  args := '--after-update';
  if ResumeHidden then args := '--after-update-hidden';
  if Exec(exe, args, ExpandConstant('{app}'), SW_SHOW, ewNoWait, code) then begin
    Resumed := True; Log('Singularity resumed after setup.');
  end else Log('Could not restart Singularity: ' + IntToStr(code));
end;
function StopRunningApp(): String;
var h: HWND; i: Integer; version, image: String; closeMsg, pid, chars: Cardinal;
    process, signal: THandle; sent, eventSent, fallbackSent: Boolean;
begin
  Result := '';
  if not CheckForMutexes(AppLock) then begin
    if RecoveryJournalExists() then Result := 'Recovery data remains. Launch the installed application to complete recovery before replacing it.';
    exit;
  end;
  ResumeRunning := True;
  process := 0; pid := 0; sent := False; eventSent := False; fallbackSent := False;
  Log('Beginning verified graceful shutdown; hidden windows are included.');
  try
    for i := 1 to 240 do begin
      if not CheckForMutexes(AppLock) then begin
        if (process = 0) or (WaitForSingleObject(process, 0) = 0) then begin
          WasClosed := True;
          if RecoveryJournalExists() then Result := 'Desktop or audio recovery is pending. Setup stopped to preserve the recovery data.';
          Log('Previous Singularity process exited normally.');
          exit;
        end;
      end;
      h := FindWindowNative(0, 'Singularity | Desktop Settings');
      if h <> 0 then begin
        if process = 0 then begin
          ResumeHidden := not IsWindowVisible(h);
          GetWindowThreadProcessId(h, pid);
          process := OpenProcess($101000, False, pid);
          if process <> 0 then begin
            chars := 32768; SetLength(image, chars);
            if not QueryFullProcessImageName(process, 0, image, chars) then begin
              Result := 'Unable to verify the running Singularity executable. No files were replaced.'; exit;
            end;
            SetLength(image, chars);
            if CompareText(ExpandFileName(image), ExpandFileName(ExpandConstant('{app}\SingularityDesktop.exe'))) <> 0 then begin
              Result := 'The window is not owned by Singularity. No files were replaced.'; exit;
            end;
            Log('Verified running executable: ' + image);
          end else begin
            Result := 'Windows denied access to the running Singularity process. Run Setup at the same permission level.'; exit;
          end;
        end;
        if not sent then begin
          signal := OpenEvent(2, False, 'SingularityDesktop.UpdateRequest.v2');
          if signal <> 0 then begin
            eventSent := SetEvent(signal); CloseHandle(signal);
            if eventSent then Log('Signaled the cooperative update event.');
          end;
          closeMsg := RegisterWindowMessage('SingularityDesktop.GracefulUpdate.v1');
          if not GetVersionNumbersString(ExpandConstant('{app}\SingularityDesktop.exe'), version) then version := '';
          if (version = '') or (Pos('1.0.0', version) = 1) then closeMsg := $0010;
          sent := PostMessage(h, closeMsg, 0, 0) or eventSent;
          Log('Shutdown message sent: ' + IntToStr(Ord(sent)));
        end;
        if (i > 60) and not fallbackSent and not eventSent and not RecoveryJournalExists() then begin
          fallbackSent := PostMessage(h, $0010, 0, 0);
          Log('Requested legacy graceful close after waiting for acknowledgement.');
        end;
      end;
      Sleep(250);
    end;
    Result := 'Singularity did not finish safe shutdown. No files were replaced. See the setup log for details.';
    Log('Shutdown timed out; no process was forcibly terminated.');
  finally
    if process <> 0 then CloseHandle(process);
  end;
end;
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then begin
    if not EnsureStartupService() then begin
      if not WizardSilent() then MsgBox('High-priority startup could not be installed. Windows administrator approval is required. The existing logon fallback remains available; reinstall to enable high-priority startup.', mbError, MB_OK);
    end;
    ApplyStartupChoice(); ResumePrevious();
  end;
end;
procedure DeinitializeSetup();
begin
  ResumePrevious();
end;
function HasWebView(): Boolean;
var version: String;
begin
  Result := (RegQueryStringValue(HKLM32, WebViewKey, 'pv', version) and (version <> '') and (version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU32, WebViewKey, 'pv', version) and (version <> '') and (version <> '0.0.0.0')) or
    (RegQueryStringValue(HKLM64, WebViewKey, 'pv', version) and (version <> '') and (version <> '0.0.0.0')) or
    (RegQueryStringValue(HKCU64, WebViewKey, 'pv', version) and (version <> '') and (version <> '0.0.0.0'));
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var code: Integer; oldMS, oldLS, newMS, newLS: Cardinal; v: String;
begin
  Result := '';
  if GetVersionNumbers(ExpandConstant('{app}\SingularityDesktop.exe'), oldMS, oldLS) then begin
    if not GetVersionNumbers(ExpandConstant('{srcexe}'), newMS, newLS) then begin Result := 'Setup version could not be verified.'; exit; end;
    if ((oldMS > newMS) or ((oldMS = newMS) and (oldLS > newLS))) and
       not ((newMS = $00010000) and (newLS = 0) and
            (oldMS = $00010004) and (oldLS = $00090000) and
            (ExpandConstant('{param:MIGRATEDEV|0}') = '1') and
            (CompareText(GetSHA256OfFile(ExpandConstant('{app}\SingularityDesktop.exe')), '8DC7250401F64A9DB8CBF92A1DFBF642E5B309383E05F5C2E48D31DA40F67FC3') = 0)) then begin
      GetVersionNumbersString(ExpandConstant('{app}\SingularityDesktop.exe'), v);
      Result := 'A newer Singularity version (' + v + ') is installed. Downgrades are blocked to protect your settings.'; exit;
    end;
  end;
  if not HasWebView() then begin
    ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, code) then begin
      Result := 'Unable to launch the Microsoft WebView2 Runtime installer.'; exit;
    end;
    if (code <> 0) or not HasWebView() then Result := 'Microsoft WebView2 Runtime could not be installed. Check your internet connection and retry.';
  end;
  if Result = '' then Result := StopRunningApp();
end;
function InitializeUninstall(): Boolean;
var code: Integer; exe: String;
begin
  Result := False;
  exe := ExpandConstant('{app}\SingularityDesktop.exe');
  if CheckForMutexes('SingularityInteractiveDesktop-v3') then begin
    MsgBox('Exit Singularity from its tray menu before uninstalling.', mbError, MB_OK); exit;
  end;
  if not FileExists(exe) then begin
    MsgBox('Recovery executable is missing. Repair the installation before uninstalling.', mbError, MB_OK); exit;
  end;
  if not Exec(exe, '--uninstall-cleanup', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, code) then begin
    MsgBox('Could not start Windows settings recovery. Uninstall cancelled.', mbError, MB_OK); exit;
  end;
  if code <> 0 then begin
    MsgBox('Windows settings recovery was incomplete. Uninstall cancelled; your recovery data is retained.', mbError, MB_OK); exit;
  end;
  if FileExists(StartupServicePath()) then begin
    if not ShellExec('runas', StartupServicePath(), '--remove', '', SW_HIDE, ewWaitUntilTerminated, code) or (code <> 0) then begin
      MsgBox('The high-priority startup service could not be removed. Approve the administrator prompt and retry uninstall.', mbError, MB_OK); exit;
    end;
  end;
  Result := True;
end;




