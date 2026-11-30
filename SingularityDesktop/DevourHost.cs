using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
namespace SingularityDesktop;

internal sealed class DevourHost:Form {
 WebView2 web=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Black};
 readonly System.Windows.Forms.Timer guard=new(){Interval=200};
 DevourMuteLease? muteLease; Func<string?,Task>? returnRocks;string? returnedRocks,frontRocks;bool finishingRocks;RockDepthOverlay? rockDepth;RockWindowCoverage.Window[] rockWindows=[];Func<Task>? unpinRocks;bool suppressRocks;
 readonly Action<string> report;
 readonly Action changed;readonly bool testMode;readonly DevourAudio? nativeAudio;bool nativeAudioRun,currentSoundEnabled=true;int currentSoundVolume=65;
 DevourModeSession? practical;int transitionSeconds=3;bool sessionNotifications,windowsLocked;uint inputTick;long inputGrace;IntPtr displayNotification;int consoleDisplayState=1;readonly List<Form> shields=[];Rectangle[] topology=[];
 string phase="loading";bool ready,disposed,restorePending;long retryRendererAt;bool initializing,configured;int captureGeneration,sessionSpeed=100,sessionBlast=1;double deadline;IntPtr priorForeground;Rectangle originalScreen;readonly Stopwatch clock=Stopwatch.StartNew();
 public string Phase=>phase;
 public bool Busy=>phase is "preparing" or "absorb" or "void" or "restore" or "privacy";
 public DevourMode ActiveMode=>practical?.Mode??DevourMode.Classic;
 public bool Ready=>ready&&!disposed;public bool IdlePrivacyAvailable=>sessionNotifications&&!windowsLocked&&consoleDisplayState!=0;
 public bool OwnsForeground=>IsHandleCreated&&Native.GetForegroundWindow()==Handle;
 public void ConfigureAudio(Config cfg){currentSoundEnabled=cfg.SoundEnabled;currentSoundVolume=cfg.SoundVolume;nativeAudio?.Configure(cfg.SoundEnabled,cfg.SoundVolume);if(Busy)try{Send(new{type="audio-config",soundEnabled=cfg.SoundEnabled,soundVolume=cfg.SoundVolume});}catch{}}
 [StructLayout(LayoutKind.Sequential)]struct WinRect{public int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr hwnd,out WinRect rect);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
 static bool LargeForegroundWindow(IntPtr hwnd,Rectangle screen){
  GetWindowThreadProcessId(hwnd,out uint pid);if(hwnd==IntPtr.Zero||pid==Environment.ProcessId||Native.Class(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd")return false;
  if(!GetWindowRect(hwnd,out var r))return false;
  var overlap=Rectangle.Intersect(screen,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
  return (long)overlap.Width*overlap.Height>=(long)screen.Width*screen.Height*.12;
 }
 static bool CoversCenter(IntPtr hwnd,Rectangle screen){
  GetWindowThreadProcessId(hwnd,out uint pid);if(pid==Environment.ProcessId||Native.Class(hwnd) is "Progman" or "WorkerW" or "Shell_TrayWnd")return false;
  if(!GetWindowRect(hwnd,out var r))return false;
  return Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom).Contains(screen.X+screen.Width/2,screen.Y+screen.Height/2);
 }
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
 [DllImport("gdi32.dll",SetLastError=true)] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint rop);
 static void CaptureDesktop(Bitmap bmp,Rectangle b){
  using var g=Graphics.FromImage(bmp);var src=GetDC(IntPtr.Zero);if(src==IntPtr.Zero)throw new InvalidOperationException("Desktop capture unavailable.");
  try{var dst=g.GetHdc();try{if(!BitBlt(dst,0,0,b.Width,b.Height,src,b.X,b.Y,0x40CC0020))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}finally{g.ReleaseHdc(dst);}}
  finally{ReleaseDC(IntPtr.Zero,src);}
 }
 public DevourHost(Action<string> log,Action onChanged,bool isolatedTest=false){testMode=isolatedTest;
  report=log;changed=onChanged;
  Text="Singularity Devour";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  Bounds=new Rectangle(-10000,-10000,Screen.PrimaryScreen!.Bounds.Width,Screen.PrimaryScreen.Bounds.Height);
  BackColor=Color.Black;KeyPreview=true;Controls.Add(web);
  if(!testMode){_ = Handle;sessionNotifications=DevourModes.WTSRegisterSessionNotification(Handle,0);var guid=DevourModes.ConsoleDisplayState;displayNotification=DevourModes.RegisterPowerSettingNotification(Handle,ref guid,0);nativeAudio=new DevourAudio(message=>{try{if(!disposed&&IsHandleCreated)BeginInvoke((Action)(()=>report(message)));}catch{}});}
  guard.Tick+=(s,e)=>{if(!Busy){if(!Ready&&!initializing&&phase=="loading"&&Environment.TickCount64>=retryRendererAt){RecreateRenderer();}return;}if(practical!=null&&GuardPractical())return;if(muteLease!=null&&!muteLease.Healthy){End("Devour audio guard stopped; desktop restored.");return;}if(nativeAudioRun&&nativeAudio?.Ready!=true&&phase!="preparing"){nativeAudioRun=false;try{Send(new{type="audio-fallback",soundEnabled=currentSoundEnabled,soundVolume=currentSoundVolume});report("Devour switched to Web Audio fallback.");}catch{}}if(!Screen.AllScreens.Any(s=>s.Bounds==originalScreen)){End("Devour exited after display geometry changed.");return;}if(phase!="void"&&clock.Elapsed.TotalSeconds>deadline){End("Devour interrupted: renderer timeout; desktop restored.");return;}
   if(!testMode&&phase!="preparing"&&Native.GetForegroundWindow()!=Handle){End("Devour exited after focus changed.");}};
  guard.Start();
 }
 protected override bool ShowWithoutActivation=>testMode||phase=="loading";
 public async Task InitializeAsync(){
  if(initializing||configured||disposed)return;initializing=true;retryRendererAt=Environment.TickCount64+15000;
  try{
   Show();var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Singularity",testMode?"WebView2DevourTest":"WebView2Devour"),new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows"));
   if(disposed)return;await web.EnsureCoreWebView2Async(env);if(disposed)return;
   var core=web.CoreWebView2;core.IsMuted=false;core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.AreDevToolsEnabled=false;core.Settings.AreBrowserAcceleratorKeysEnabled=false;core.Settings.IsStatusBarEnabled=false;
   WebViewSecurity.Apply(core,env);
   core.SetVirtualHostNameToFolderMapping("singularity.local",Path.Combine(AppContext.BaseDirectory,"WebWallpaper"),CoreWebView2HostResourceAccessKind.DenyCors);
   core.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith("https://singularity.local/",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
   core.WebMessageReceived+=(s,e)=>{if(!e.Source.StartsWith("https://singularity.local/",StringComparison.OrdinalIgnoreCase))return;try{MessageReceived(e.TryGetWebMessageAsString());}catch(Exception ex){End("Devour message failure: "+ex.Message);}};
   core.ProcessFailed+=(s,e)=>{
    var kind=e.ProcessFailedKind;
    if(kind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive))return;
    try{BeginInvoke((Action)(()=>{if(disposed||web.CoreWebView2!=core)return;End("Devour renderer interrupted: "+kind);ready=false;phase="loading";retryRendererAt=Environment.TickCount64+8000;
     if(kind==CoreWebView2ProcessFailedKind.BrowserProcessExited)RecreateRenderer();else try{core.Reload();}catch{RecreateRenderer();}
    }));}catch{}
   };
   core.NavigationCompleted+=(s,e)=>{if(!e.IsSuccess){ready=false;End("Devour navigation failed: "+e.WebErrorStatus);phase="loading";retryRendererAt=Environment.TickCount64+3000;}};
   configured=true;core.Navigate("https://singularity.local/devour-cinematic.html");
  }catch(Exception ex){ready=false;phase="loading";retryRendererAt=Environment.TickCount64+3000;Hide();report("Devour startup failed: "+ex.Message);}
  finally{initializing=false;}
 }
 void RecreateRenderer(){
  if(disposed||initializing)return;ready=false;configured=false;phase="loading";retryRendererAt=Environment.TickCount64+3000;Hide();
  var previous=web;Controls.Remove(previous);previous.Dispose();web=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Black};Controls.Add(web);_=InitializeAsync();
 }
 internal void AuditRecreateRenderer(){if(!testMode)throw new InvalidOperationException();End("Isolated browser restart.");RecreateRenderer();}

 void Send(object q)=>web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(q));
 void MessageReceived(string msg){
  if(msg=="ready"){ready=true;phase="idle";Hide();report("Devour renderer ready.");return;}
  if(msg.StartsWith("error:")){End("Devour: "+msg);return;}
  if(msg.StartsWith("prepared:")&&phase=="preparing"){
   phase="absorb";deadline=clock.Elapsed.TotalSeconds+(practical!=null?transitionSeconds:12/(sessionSpeed/100.0))+5;if(!testMode){Bounds=originalScreen;TopMost=true;Show();Activate();BringToFront();web.Focus();if(!OwnsForeground){SetForegroundWindow(Handle);web.Focus();if(!OwnsForeground){End("Devour cancelled: Windows denied overlay activation.");return;}}}else Show();
   if(practical!=null)CoverOtherDisplays();Send(new{type="start"});if(nativeAudioRun){nativeAudio!.SetPhase("devour",sessionSpeed);report("Devour native absorption audio started.");}report("Devour absorbing: "+msg);changed();return;
  }
  if(msg=="void"&&phase=="absorb"){if(practical!=null){PracticalAbsorbed();return;}phase="void";report("Devour complete. Devour shortcut or Escape restores.");changed();if(restorePending)Restore();else if(nativeAudioRun){nativeAudio!.SetPhase("void");report("Devour native spatial void audio started.");}return;}
  if(msg=="joined"&&phase=="restore"){ReleaseMute();return;}
  if(msg=="restore-request"){RequestRestore();return;}
  if(msg.StartsWith("rocks-front:")&&phase=="restore"){if(msg.Length<=4100000)frontRocks=msg.Substring(12);return;}
  if(msg.StartsWith("rocks-return:")&&phase=="restore"){if(msg.Length<=65536)returnedRocks=msg.Substring(13);return;}
  if(msg=="restored"&&phase=="restore"){if(practical!=null){End("Devour practical transition restored.");return;}if(!finishingRocks)_=FinishRocksAsync();}
 }
 public bool Begin(Config cfg,Func<bool,Task>? setHoleHidden=null,Rectangle? display=null,int? animationSpeed=null,int? blast=null,Func<Task<string?>>? takeRocks=null,Func<string?,Task>? restoreRocks=null,Func<Task>? unpin=null,Func<Task<string?>>? takeDisc=null,Func<Task<string?>>? takeMatter=null,DevourMode mode=DevourMode.Classic,int duration=3,bool automatic=false){
  if(!Ready||Busy||!Enum.IsDefined(mode)||!testMode&&windowsLocked)return false;practical=mode==DevourMode.Classic?null:new DevourModeSession(mode,automatic);transitionSeconds=DevourModes.Duration(duration);topology=Screen.AllScreens.Select(s=>s.Bounds).OrderBy(b=>b.X).ThenBy(b=>b.Y).ToArray();inputTick=DevourModes.InputTick;DismissRockDepth();frontRocks=null;unpinRocks=unpin;rockWindows=[];suppressRocks=false;sessionSpeed=Config.NormalizeDevourSpeed(animationSpeed??cfg.DevourSpeed);sessionBlast=(blast??cfg.DevourBlast)==2?2:1;restorePending=false;returnedRocks=null;returnRocks=restoreRocks;finishingRocks=false;priorForeground=Native.GetForegroundWindow();
  var style=cfg.Style;var speed=cfg.PlaybackSpeed;var size=cfg.Size;var rotation=cfg.Rotation;var vibration=cfg.Vibration;var soundEnabled=cfg.SoundEnabled;var soundVolume=cfg.SoundVolume;currentSoundEnabled=soundEnabled;currentSoundVolume=soundVolume;nativeAudio?.Configure(soundEnabled,soundVolume);nativeAudioRun=nativeAudio?.Ready==true;
  originalScreen=display??Screen.PrimaryScreen!.Bounds;phase="preparing";deadline=clock.Elapsed.TotalSeconds+12;int generation=++captureGeneration;
  if(!testMode&&practical==null){try{muteLease=new DevourMuteLease();}catch(Exception ex){End("Devour could not safely mute background audio: "+ex.Message);return false;}}
  report("Devour preparing.");changed();_=PrepareAsync(generation,style,size,rotation,vibration,soundEnabled,soundVolume,speed,setHoleHidden,cfg.Palette,cfg.Temperature,cfg.Brightness,cfg.Glow,cfg.Contrast,cfg.Saturation,cfg.HueShift,cfg.DiscSpan,takeRocks,takeDisc,takeMatter);return true;
 }
 [DllImport("dwmapi.dll")]static extern int DwmFlush();
 async Task PrepareAsync(int generation,string style,double size,int rotation,bool vibration,bool soundEnabled,int soundVolume,int speed,Func<bool,Task>? setHoleHidden,string palette,int temperature,int brightness,int glow,int contrast,int saturation,int hueShift,int discSpan,Func<Task<string?>>? takeRocks,Func<Task<string?>>? takeDisc,Func<Task<string?>>? takeMatter){
  try{
   if(generation!=captureGeneration||phase!="preparing")return;
   JsonElement? rockState=null,discState=null;var b=originalScreen;using var bmp=new Bitmap(b.Width,b.Height,PixelFormat.Format32bppRgb);
   if(testMode){using var g=Graphics.FromImage(bmp);g.Clear(Color.Black);using var brush=new SolidBrush(Color.SteelBlue);g.FillRectangle(brush,40,40,300,420);g.FillRectangle(brush,0,b.Height-45,b.Width,45);}
   else{
    if(setHoleHidden==null)throw new InvalidOperationException("Clean wallpaper capture is unavailable.");
    if(takeDisc!=null){var raw=await takeDisc();if(generation!=captureGeneration)return;if(raw!=null){using var doc=JsonDocument.Parse(raw);discState=doc.RootElement.Clone();}}

    rockWindows=RockWindowCoverage.Snapshot(b);suppressRocks=RockWindowCoverage.Full(b,rockWindows)||PerformancePolicy.IsFullscreen(b);
    if(takeRocks!=null&&!suppressRocks){var raw=await takeRocks();if(generation!=captureGeneration)return;if(raw!=null){using var doc=JsonDocument.Parse(raw);rockState=doc.RootElement.Clone();}}
    // Never hide the live black hole to capture. Compose the clean wallpaper offscreen,
    // preserving real application windows, desktop icons and the taskbar from the screenshot.
    var clean=suppressRocks?null:takeMatter!=null?await takeMatter():null;
    if(generation!=captureGeneration)return;
    if(!suppressRocks&&string.IsNullOrEmpty(clean))throw new InvalidOperationException("Clean offscreen wallpaper capture is unavailable.");
    CaptureDesktop(bmp,b);
    if(clean!=null){using var input=new MemoryStream(Convert.FromBase64String(clean[22..]));using var background=Image.FromStream(input);using var g=Graphics.FromImage(bmp);
     var work=Screen.AllScreens.FirstOrDefault(s=>s.Bounds==b)?.WorkingArea??b;work.Offset(-b.X,-b.Y);
     using var visible=new Region(work);
     foreach(var w in rockWindows){var bounds=w.Bounds;bounds.Inflate(8,8);bounds.Offset(-b.X,-b.Y);visible.Exclude(bounds);}
     foreach(var icon in Native.Items(includeBounds:true)){var bounds=icon.Bounds;if(bounds.IsEmpty)bounds=new Rectangle(icon.Position,new Size(90,90));bounds.Inflate(6,6);bounds.Offset(-b.X,-b.Y);visible.Exclude(bounds);}
     g.SetClip(visible,System.Drawing.Drawing2D.CombineMode.Replace);g.DrawImage(background,new Rectangle(Point.Empty,b.Size));
    }

   }
   if(generation!=captureGeneration||phase!="preparing")return;
   using var ms=new MemoryStream();bmp.Save(ms,ImageFormat.Png);
   Send(new{type="prepare",practical=practical!=null,transitionMs=transitionSeconds*1000,width=b.Width,height=b.Height,style,size,rotation,vibration,palette,temperature,brightness,glow,contrast,saturation,hueShift,discSpan,playbackSpeed=speed,devourSpeed=sessionSpeed,devourBlast=sessionBlast,soundEnabled=soundEnabled&&!testMode,nativeAudio=nativeAudioRun,soundVolume,foregroundCoversCenter=!testMode&&CoversCenter(priorForeground,b),foregroundHasLargeWindow=!testMode&&LargeForegroundWindow(priorForeground,b),cleanMatter=true,disc=discState,rocks=rockState,suppressRocks,rockWindows=RockWindowCoverage.Local(b,rockWindows),image="data:image/png;base64,"+Convert.ToBase64String(ms.ToArray())});
   report("Devour offscreen clean matter captured (live black-hole visibility unchanged). Audio backend: "+(nativeAudioRun?"native stereo":"Web Audio fallback"));
  }catch(Exception ex){if(generation==captureGeneration)End("Devour capture failed: "+ex.Message);}
 }
 sealed class Shield:Form {
  internal Shield(Rectangle bounds){Bounds=bounds;StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;BackColor=Color.Black;}
  protected override bool ShowWithoutActivation=>true;
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
 }
 void CoverOtherDisplays(){if(testMode)return;CloseShields();foreach(var screen in Screen.AllScreens)if(screen.Bounds!=originalScreen){var shield=new Shield(screen.Bounds);shields.Add(shield);shield.Show();}}
 void CloseShields(){foreach(var shield in shields)shield.Dispose();shields.Clear();}
 void PracticalAbsorbed(){
  if(practical==null)return;phase=practical.OnAbsorbed();nativeAudio?.SetPhase("idle");nativeAudioRun=false;
  inputTick=DevourModes.InputTick;inputGrace=Environment.TickCount64+650;deadline=clock.Elapsed.TotalSeconds+12;
  report("Devour practical absorption complete: "+phase);changed();
 }
 bool GuardPractical(){
  if(practical==null)return false;
  if(practical.Automatic&&(phase is "preparing" or "absorb")&&DevourModes.InputTick!=inputTick){End("Automatic Privacy cancelled by activity.");return true;}
  if(phase=="privacy"){
   if(phase=="privacy"&&!topology.SequenceEqual(Screen.AllScreens.Select(s=>s.Bounds).OrderBy(b=>b.X).ThenBy(b=>b.Y))){End("Devour cancelled after display topology changed.");return true;}
   if(phase=="privacy"&&practical.Automatic&&Environment.TickCount64>=inputGrace&&DevourModes.InputTick!=inputTick){PracticalInput();return true;}
   if(phase=="privacy"&&!testMode&&!OwnsForeground){End("Privacy ended after focus changed.");return true;}
   return true;
  }
  return false;
 }
 void PracticalInput(){if(practical==null)return;HandlePracticalDecision(practical.OnInput());}
 void HandlePracticalDecision(string decision){
  if(practical==null||string.IsNullOrEmpty(decision))return;
  if(decision=="cancel"){End("Devour cancelled by an external Windows session transition.");return;}
  if(decision=="return"){phase="restore";deadline=clock.Elapsed.TotalSeconds+transitionSeconds+5;Send(new{type="quick-return"});changed();}
 }
 internal void AuditPowerSignal(string signal){
  if(!testMode)throw new InvalidOperationException("Only isolated test host may inject events.");
  if(signal=="lock"){windowsLocked=true;if(practical!=null)HandlePracticalDecision(practical.OnLock());else if(Busy)End("Devour ended when Windows locked.");}
  else if(signal=="unlock")windowsLocked=false;
  else if(signal=="suspend"&&Busy)End("Devour ended for Windows suspend.");
  else if(signal=="input")PracticalInput();
 }
 protected override void WndProc(ref Message m){
  if(testMode){base.WndProc(ref m);return;}
  if(m.Msg==0x02B1){
   int evt=m.WParam.ToInt32();
   if(evt==7){windowsLocked=true;if(practical!=null)HandlePracticalDecision(practical.OnLock());else if(Busy)End("Devour ended when Windows locked.");}
   else if(evt==8)windowsLocked=false;
  }else if(m.Msg==0x0218){
   int evt=m.WParam.ToInt32();
   if(evt==4&&Busy)End("Devour ended for Windows suspend.");
   else if(evt==0x8013&&m.LParam!=IntPtr.Zero&&Marshal.PtrToStructure<Guid>(m.LParam)==DevourModes.ConsoleDisplayState&&Marshal.ReadInt32(m.LParam,16)>=4){
    consoleDisplayState=Marshal.ReadInt32(m.LParam,20);
    if(consoleDisplayState==0&&Busy)End("Devour ended when Windows turned the display off.");
   }
  }
  base.WndProc(ref m);
 }
 public void RequestRestore(){if(practical!=null){if(phase=="privacy"){PracticalInput();return;}if(phase is "preparing" or "absorb" or "restore"){End("Devour practical transition cancelled.");}return;}if(phase=="void")Restore();else if((phase=="absorb"||phase=="preparing")&&!restorePending){restorePending=true;report("Devour restoration queued.");}}
 void ReleaseMute(){var lease=muteLease;muteLease=null;try{lease?.Dispose();}catch(Exception ex){report("Devour audio restore: "+ex.Message);}}
 public void Restore(){if(phase!="void")return;restorePending=false;phase="restore";double fixedTime=sessionBlast==1?8.2:7.4;deadline=clock.Elapsed.TotalSeconds+fixedTime+(20-fixedTime)/(sessionSpeed/100.0)+8;try{Send(new{type="restore"});if(nativeAudioRun){nativeAudio!.SetPhase("rebirth",sessionSpeed,sessionBlast);report("Devour native restoration audio started.");}report("Devour restoring.");changed();}catch(Exception ex){End("Devour restore failed: "+ex.Message);}}
 public void Toggle(Config cfg){if(phase=="void")Restore();else if(!Busy)Begin(cfg);}
 public void DismissRockDepth(){rockDepth?.Dismiss();rockDepth=null;}
 public void RockDepthClick(Point p)=>rockDepth?.OnPointerSelection(p);
 async Task UnpinSafe(Func<Task>? unpin){try{if(unpin!=null)await unpin();}catch(Exception ex){report("Rock depth release: "+ex.Message);}}
 RockDepthOverlay? PrepareRockDepth(){
  if(testMode||suppressRocks||frontRocks==null||returnedRocks==null||rockWindows.Length==0)return null;
  RockDepthOverlay? layer=null;
  try{
   var current=RockWindowCoverage.Snapshot(originalScreen,Handle);
   if(RockWindowCoverage.Full(originalScreen,current)||!rockWindows.SequenceEqual(current))return null;
   var payload=JsonNode.Parse(frontRocks)!.AsObject();var ids=payload["ids"]!.AsArray().Select(n=>n!.GetValue<int>()).ToHashSet();
   if(ids.Count==0||ids.Count>32)return null;
   var state=JsonNode.Parse(returnedRocks)!.AsObject();foreach(var item in state["items"]!.AsArray())if(ids.Contains(item!["id"]!.GetValue<int>()))item["pinned"]=true;
   var unpin=unpinRocks;layer=new RockDepthOverlay(originalScreen,rockWindows,()=>{rockDepth=null;_=UnpinSafe(unpin);});
   if(!layer.Present(payload["png"]!.GetValue<string>())){layer.Dispose();return null;}
   returnedRocks=state.ToJsonString();return layer;
  }catch(Exception ex){layer?.Dispose();report("Rock depth preparation: "+ex.Message);return null;}
 }
 async Task FinishRocksAsync(){
  finishingRocks=true;var generation=captureGeneration;var release=returnRocks;returnRocks=null;var layer=PrepareRockDepth();
  try{if(release!=null)await release(returnedRocks).WaitAsync(TimeSpan.FromMilliseconds(900));}catch(Exception ex){layer?.Dispose();layer=null;_=UnpinSafe(unpinRocks);report("Rock handoff: "+ex.Message);}
  if(generation==captureGeneration){End("Devour restored.");if(layer!=null){try{rockDepth=layer;layer.ActivateLayer();}catch{layer.Dismiss();}}}else{layer?.Dispose();_=UnpinSafe(unpinRocks);}
 }
 public void End(string reason="Devour closed."){
  var release=returnRocks;returnRocks=null;returnedRocks=null;frontRocks=null;finishingRocks=false;practical?.Cancel();practical=null;CloseShields();if(release!=null)_=ReleaseRocksAsync(release);bool wasBusy=Busy;bool hadFocus=Native.GetForegroundWindow()==Handle;captureGeneration++;phase="idle";restorePending=false;nativeAudio?.SetPhase("idle");nativeAudioRun=false;
  if(wasBusy&&!testMode&&hadFocus&&priorForeground!=IntPtr.Zero&&Native.IsWindow(priorForeground))SetForegroundWindow(priorForeground);try{if(web.CoreWebView2!=null)Send(new{type="clear"});}catch{}Hide();TopMost=false;Bounds=new Rectangle(-10000,-10000,Screen.PrimaryScreen!.Bounds.Width,Screen.PrimaryScreen.Bounds.Height);ReleaseMute();
  if(wasBusy){if(!testMode&&hadFocus&&priorForeground!=IntPtr.Zero&&Native.IsWindow(priorForeground)&&Native.GetForegroundWindow()!=priorForeground)SetForegroundWindow(priorForeground);priorForeground=IntPtr.Zero;report(reason);changed();}
 }
 async Task ReleaseRocksAsync(Func<string?,Task> release){try{await release(null);}catch(Exception ex){report("Rock release: "+ex.Message);}}
 protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(Busy){if((keyData==Keys.Escape)&&(msg.LParam.ToInt64()&(1L<<30))==0)RequestRestore();if(keyData==(Keys.Alt|Keys.F4)){End("Devour emergency exit.");return true;}return true;}return base.ProcessCmdKey(ref msg,keyData);}
 protected override void OnFormClosing(FormClosingEventArgs e){if(!disposed&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;End("Devour emergency exit.");return;}base.OnFormClosing(e);}
 protected override void Dispose(bool disposing){if(disposing&&!disposed){DismissRockDepth();End();disposed=true;ready=false;if(sessionNotifications){DevourModes.WTSUnRegisterSessionNotification(Handle);sessionNotifications=false;}if(displayNotification!=IntPtr.Zero){DevourModes.UnregisterPowerSettingNotification(displayNotification);displayNotification=IntPtr.Zero;}guard.Stop();guard.Dispose();nativeAudio?.Dispose();web.Dispose();}base.Dispose(disposing);}
}










