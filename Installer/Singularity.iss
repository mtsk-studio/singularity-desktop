#define AppName "Singularity Interactive Desktop"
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
WizardImageBackColor=#000000
WizardSmallImageBackColor=#000000
DisableWelcomePage=no
RestartApplications=no
CloseApplications=no
[Files]
Source: "{#Bootstrapper}"; DestName: "MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy
Source: "..\StartupLauncher\SingularityStartup.exe"; Flags: dontcopy nocompression
Source: "..\StartupLauncher\SingularityStartupSetup.exe"; Flags: dontcopy nocompression
Source: "wizard-mark.png"; Flags: dontcopy nocompression
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs solidbreak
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
  StartupApplied, StartupServiceReady, UpdatePreview: Boolean;
  ProgressWindow: TSetupForm;
  ProgressStage, ProgressDetail, ProgressPercent: TNewStaticText;
  ProgressTrack, ProgressFill: TPanel;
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
procedure ShowUpdateProgress();
var logo: TBitmapImage; title, subtitle, footer: TNewStaticText;
begin
  if ProgressWindow <> nil then exit;
  ProgressWindow := CreateCustomForm(540, 270, False, False);
  ProgressWindow.Caption := 'Singularity Interactive Desktop | Update';
  ProgressWindow.BorderStyle := bsDialog;
  ProgressWindow.BorderIcons := [];
  ProgressWindow.Position := poScreenCenter;
  ExtractTemporaryFile('wizard-mark.png');
  logo := TBitmapImage.Create(ProgressWindow);
  logo.Parent := ProgressWindow; logo.SetBounds(ScaleX(24), ScaleY(22), ScaleX(64), ScaleY(64));
  logo.PngImage.LoadFromFile(ExpandConstant('{tmp}\wizard-mark.png'));
  logo.Stretch := True;
  title := TNewStaticText.Create(ProgressWindow); title.Parent := ProgressWindow;
  title.SetBounds(ScaleX(104), ScaleY(23), ScaleX(410), ScaleY(30)); title.Font.Size := 15;
  title.Font.Style := [fsBold]; title.Caption := 'Singularity Interactive Desktop';
  subtitle := TNewStaticText.Create(ProgressWindow); subtitle.Parent := ProgressWindow;
  subtitle.SetBounds(ScaleX(106), ScaleY(52), ScaleX(410), ScaleY(22));
  subtitle.Caption := 'Version {#AppVersion}  |  MTSK Studio';
  ProgressStage := TNewStaticText.Create(ProgressWindow); ProgressStage.Parent := ProgressWindow;
  ProgressStage.SetBounds(ScaleX(26), ScaleY(96), ScaleX(485), ScaleY(24));
  ProgressStage.Font.Style := [fsBold]; ProgressStage.Caption := 'Preparing update';
  ProgressDetail := TNewStaticText.Create(ProgressWindow); ProgressDetail.Parent := ProgressWindow;
  ProgressDetail.AutoSize := False; ProgressDetail.WordWrap := True;
  ProgressDetail.SetBounds(ScaleX(26), ScaleY(122), ScaleX(487), ScaleY(40));
  ProgressDetail.Caption := 'Your settings will be preserved.';
  ProgressTrack := TPanel.Create(ProgressWindow); ProgressTrack.Parent := ProgressWindow;
  ProgressTrack.StyleElements := []; ProgressTrack.BevelOuter := bvNone;
  ProgressTrack.Color := StrToColor('#3b3d42');
  ProgressTrack.SetBounds(ScaleX(26), ScaleY(174), ScaleX(488), ScaleY(8));
  ProgressFill := TPanel.Create(ProgressWindow); ProgressFill.Parent := ProgressTrack;
  ProgressFill.StyleElements := []; ProgressFill.BevelOuter := bvNone;
  ProgressFill.Color := StrToColor('#d4ac68');
  ProgressFill.SetBounds(0, 0, 0, ProgressTrack.Height);
  ProgressPercent := TNewStaticText.Create(ProgressWindow); ProgressPercent.Parent := ProgressWindow;
  ProgressPercent.SetBounds(ScaleX(26), ScaleY(192), ScaleX(485), ScaleY(19));
  ProgressPercent.Caption := 'Preparing';
  footer := TNewStaticText.Create(ProgressWindow); footer.Parent := ProgressWindow;
  footer.SetBounds(ScaleX(26), ScaleY(218), ScaleX(490), ScaleY(18));
  footer.Caption := 'Singularity will restart automatically.';
  ProgressWindow.Show;
  ProgressWindow.Update;
end;
procedure UpdateStage(const title, detail: String; percent: Integer);
begin
  if ProgressWindow <> nil then begin
    ProgressStage.Caption := title; ProgressDetail.Caption := detail;
    if percent >= 0 then begin
      ProgressFill.Width := (ProgressTrack.Width * percent) div 100;
      ProgressPercent.Caption := IntToStr(percent) + '%';
    end else begin
      ProgressFill.Width := 0; ProgressPercent.Caption := 'Preparing';
    end;
    ProgressWindow.Update;
  end;
  Log('Update stage: ' + title);
end;
procedure CurInstallProgressChanged(CurProgress, MaxProgress: Integer);
var percent: Integer;
begin
  if (ProgressWindow <> nil) and (MaxProgress > 0) then begin
    percent := (CurProgress * 100) div MaxProgress;
    ProgressFill.Width := (ProgressTrack.Width * percent) div 100;
    ProgressPercent.Caption := IntToStr(percent) + '%';
    ProgressWindow.Update;
  end;
end;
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
#ifdef PreviewOnly
  UpdatePreview := True;
#else
  UpdatePreview := False;
#endif
end;
procedure CurPageChanged(CurPageID: Integer);
begin
  if UpdatePreview and (CurPageID = wpWelcome) then begin
    ShowUpdateProgress();
    UpdateStage('Installing update', 'Replacing application files. Your settings are preserved.', 58);
    ProgressWindow.Hide; ProgressWindow.BorderIcons := [biSystemMenu]; ProgressWindow.ShowModal;
    Abort;
  end;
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
  UpdateStage('Administrator approval', 'Approve the Windows prompt to update the startup service. Singularity is still running.', -1);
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
          if eventSent then sent := True else sent := PostMessage(h, closeMsg, 0, 0);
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
  if CurStep = ssInstall then UpdateStage('Installing update', 'Replacing application files. Your settings are preserved.', 0);
  if CurStep = ssPostInstall then begin
    UpdateStage('Finishing installation', 'Restoring your desktop and starting Singularity.', 100);
    if not StartupServiceReady then begin
      if not WizardSilent() then MsgBox('High-priority startup could not be installed. The existing logon fallback remains available.', mbError, MB_OK);
    end;
    ApplyStartupChoice(); ResumePrevious();
  end;
end;
procedure DeinitializeSetup();
begin
  ResumePrevious();
  if ProgressWindow <> nil then begin ProgressWindow.Free; ProgressWindow := nil; end;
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
  if UpdatePreview then begin Result := 'This installer preview cannot install files.'; exit; end;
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
  if WizardSilent() and FileExists(ExpandConstant('{app}\SingularityDesktop.exe')) then ShowUpdateProgress();
  if not HasWebView() then begin
    ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
    if not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, code) then begin
      Result := 'Unable to launch the Microsoft WebView2 Runtime installer.'; exit;
    end;
    if (code <> 0) or not HasWebView() then Result := 'Microsoft WebView2 Runtime could not be installed. Check your internet connection and retry.';
  end;
  if Result <> '' then exit;

  UpdateStage('Preparing update', 'Checking the startup service before closing Singularity.', -1);
  StartupServiceReady := EnsureStartupService();
  if not StartupServiceReady and FileExists(ExpandConstant('{app}\SingularityDesktop.exe')) then begin
    Result := 'The startup service could not be updated. Your current Singularity installation is unchanged. Approve the administrator prompt and retry.';
    if ProgressWindow <> nil then MsgBox(Result, mbError, MB_OK);
    exit;
  end;
  UpdateStage('Preparing desktop', 'Saving settings and safely closing the previous version.', -1);
  Result := StopRunningApp();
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




