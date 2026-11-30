using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
namespace SingularityDesktop;

internal sealed class StandaloneHost:Form {
 WebView2 web=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Black};
 readonly System.Windows.Forms.Timer watchdog=new(){Interval=100};readonly System.Windows.Forms.Timer fallbackTimer=new(){Interval=500};
 string desiredFallback="",appliedFallback="";long fallbackChanged;bool fallbackBusy,devourHidden,coreConfigured;long fallbackVerified,fallbackRetryAt;int fallbackFailures;bool fallbackDeferred;string appliedFallbackPath="";Rectangle attachedBounds;
 readonly Func<bool> canWriteFallback;readonly Action<string> report;readonly Action<long> arrival;readonly Action<string,bool> recoverGraphics;long healthAt,progressAt,completed;bool expectingGpu,intentionalPause,gpuReportedActive;string healthKey="";readonly string device;readonly string adapterKey;readonly GraphicsAdapter? selectedAdapter;readonly Rectangle targetBounds;string latest="{}";bool disposed,initializing,attached,ready,presentable,parked;long retryAt,rendererRecoveryAt;IntPtr desktopParent;
 public bool Ready=>ready&&attached&&!disposed;public string RenderStatus {get;private set;}="Initializing";public string ActiveAdapter {get;private set;}="";public string GpuDetails {get;private set;}="";
 static string AssetRoot=>Path.Combine(AppContext.BaseDirectory,"WebWallpaper");
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
 public StandaloneHost(Action<string> logger,Action<long> onArrival,string device,Rectangle bounds,Action<string,bool> recover,string adapter="auto",Func<bool>? allowFallback=null){canWriteFallback=allowFallback??(()=>true);adapterKey=adapter;selectedAdapter=GraphicsAdapters.Find(adapter);report=logger;arrival=onArrival;recoverGraphics=recover;this.device=device;targetBounds=bounds;Text="Singularity Native Wallpaper";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(-10000,-10000,bounds.Width,bounds.Height);BackColor=Color.Black;Controls.Add(web);watchdog.Tick+=(s,e)=>{if(disposed)return;try{if(coreConfigured&&!ready&&!initializing&&rendererRecoveryAt!=0&&Environment.TickCount64>=rendererRecoveryAt){RecreateRenderer();return;}CheckGraphicsHealth();if(!coreConfigured&&!initializing&&Environment.TickCount64>=retryAt){RecreateRenderer();return;}if(presentable&&(!attached||!Native.IsWindow(desktopParent)||Native.GetParent(Handle)!=desktopParent||attachedBounds!=targetBounds))TryAttachReady();}catch(Exception ex){report("Host attach: "+ex.Message);}};fallbackTimer.Tick+=async(s,e)=>await RefreshFallbackAsync();}
 protected override bool ShowWithoutActivation=>true;
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
 void Attach(){
  if(disposed)return;var prog=Native.FindWindow("Progman",null);if(prog==IntPtr.Zero)throw new InvalidOperationException("Windows desktop unavailable.");
  var list=Native.ListView();if(list==IntPtr.Zero)throw new InvalidOperationException("Explorer icon view unavailable.");var def=Native.GetParent(list);var owner=Native.GetParent(def);
  // Raised desktop: place our own layered child immediately behind the icon view, independently of other wallpaper apps.
  bool raised=owner==prog&&(Native.GetWindowLong(prog,-20)&0x00200000)!=0;
  IntPtr parent,after;
  if(raised){parent=prog;after=def;}
  else{parent=Native.WallpaperHost();if(parent==IntPtr.Zero){SendMessageTimeout(prog,0x052c,(IntPtr)0xD,(IntPtr)1,2,1000,out _);parent=Native.WallpaperHost();}if(parent==IntPtr.Zero)throw new InvalidOperationException("No safe wallpaper layer found.");after=IntPtr.Zero;}
  var h=Handle;var style=Native.GetWindowLong(h,-16);Native.SetWindowLong(h,-16,(style|0x40000000)&unchecked((int)~0x80000000));
  Native.SetParent(h,parent);if(Native.GetParent(h)!=parent)throw new InvalidOperationException("Desktop parenting failed.");
  int ex=Native.GetWindowLong(h,-20)|0x08000000|0x80|0x20;if(raised)ex|=0x80000;Native.SetWindowLong(h,-20,ex);if(raised)Native.SetLayeredWindowAttributes(h,0,255,2);
  var screen=targetBounds;var pt=new Native.Pt(screen.X,screen.Y);Native.ScreenToClient(parent,ref pt);
  if(!Native.SetWindowPos(h,after,pt.X,pt.Y,screen.Width,screen.Height,0x0010|0x0020|0x0040))throw new InvalidOperationException("Desktop window positioning failed.");
  desktopParent=parent;attachedBounds=screen;attached=true;report("Standalone attached: "+Native.Class(parent)+"; behind icons; raised="+raised);
 }
 void TryAttachReady(){
  if(disposed||parked||!ready||!presentable||Native.ListView()==IntPtr.Zero||Environment.TickCount64<retryAt)return;
  try{Attach();if(!Visible)Show();watchdog.Interval=1500;fallbackTimer.Start();Publish(latest);report("Standalone renderer ready (WebView2).");_=ProbeAsync();}
  catch(Exception ex){attached=false;Hide();retryAt=Environment.TickCount64+500;report("Host attach pending: "+ex.Message);}
 }
 public async Task StartAsync(){
  if(initializing||disposed||coreConfigured)return;initializing=true;watchdog.Start();
  try{
   if(!File.Exists(Path.Combine(AssetRoot,"index-v18-devour.html")))throw new FileNotFoundException("Bundled wallpaper assets are missing.");
   Show(); // Offscreen until the selected media is ready and Explorer exists.
   var data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Singularity","WebView2-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(device+":"+adapterKey)))[..16]);
   var options=new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows "+GraphicsAdapters.Arguments(adapterKey));
   var env=await CoreWebView2Environment.CreateAsync(null,data,options);if(disposed)return;await web.EnsureCoreWebView2Async(env);if(disposed)return;
   var core=web.CoreWebView2;core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.AreDevToolsEnabled=false;core.Settings.IsStatusBarEnabled=false;core.Settings.AreBrowserAcceleratorKeysEnabled=false;
   WebViewSecurity.Apply(core,env);
   core.SetVirtualHostNameToFolderMapping("singularity.local",AssetRoot,CoreWebView2HostResourceAccessKind.DenyCors);
   core.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith("https://singularity.local/",StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
   core.WebMessageReceived+=(s,e)=>{if(!e.Source.StartsWith("https://singularity.local/",StringComparison.OrdinalIgnoreCase))return;try{var msg=e.TryGetWebMessageAsString();if(msg.StartsWith("motion-ready:")){report(device+" Smooth media "+msg[13..]);return;}if(msg.StartsWith("render-health:")){OnGraphicsHealth(msg[14..]);return;}if(msg.StartsWith("render-failed:")){if(expectingGpu&&!intentionalPause&&!devourHidden)RecoverGraphics(msg[14..],false);return;}if(msg=="render-degraded:1080p"){if(expectingGpu&&!intentionalPause&&!devourHidden)RecoverGraphics("Sustained GPU overload; selected 1080p",true);return;}if(msg.StartsWith("render-status:")){RenderStatus=msg[14..];report(device+" "+RenderStatus);appliedFallback="";return;}if(msg.StartsWith("arrival:")&&long.TryParse(msg.AsSpan(8),out long id)){arrival(id);return;}if(msg=="ready"){ready=true;rendererRecoveryAt=0;presentable=false;healthAt=progressAt=Environment.TickCount64;completed=0;gpuReportedActive=false;Publish(latest);return;}if(msg=="startup-presentable"){presentable=true;TryAttachReady();return;}}catch(Exception ex){report("Renderer message: "+ex.Message);}};
   core.NavigationCompleted+=(s,e)=>{if(!e.IsSuccess){ready=false;presentable=false;Hide();report("Standalone navigation failed: "+e.WebErrorStatus);}};
   core.ProcessFailed+=(s,e)=>{
    var kind=e.ProcessFailedKind;if(kind is not (CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive))return;
    try{BeginInvoke((Action)(()=>{if(disposed||web.CoreWebView2!=core)return;ready=false;presentable=false;attached=false;watchdog.Interval=100;Hide();rendererRecoveryAt=Environment.TickCount64+8000;healthAt=progressAt=Environment.TickCount64;gpuReportedActive=false;report("Standalone renderer interrupted: "+kind);
     if(kind==CoreWebView2ProcessFailedKind.BrowserProcessExited)RecreateRenderer();else try{core.Reload();}catch{RecreateRenderer();}
    }));}catch{}
   };
   coreConfigured=true;rendererRecoveryAt=Environment.TickCount64+15000;core.Navigate("https://singularity.local/index-v18-devour.html");
  }catch(Exception ex){ready=false;presentable=false;retryAt=Environment.TickCount64+1500;report("Standalone startup failed: "+ex.Message);Hide();}
  finally{initializing=false;}
 }
 void RecreateRenderer(){
  if(disposed||initializing)return;ready=false;presentable=false;attached=false;coreConfigured=false;rendererRecoveryAt=0;watchdog.Interval=100;fallbackTimer.Stop();Hide();
  var previous=web;Controls.Remove(previous);previous.Dispose();web=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Black};Controls.Add(web);healthAt=progressAt=Environment.TickCount64;gpuReportedActive=false;_=StartAsync();
 }
 async Task ProbeAsync(){try{await Task.Delay(1300);if(disposed||!Ready)return;var result=await web.ExecuteScriptAsync("JSON.stringify({edge:V.edge.readyState,top:V.top.readyState,renderer:\"canvas2d\",worker:!!starWorker,width:innerWidth,height:innerHeight,style:s.style})");report("Standalone media: "+result);}catch(Exception ex){report("Standalone probe: "+ex.Message);}}
 public async Task<string?> TakeDevourRocks(){
  if(!Ready)throw new InvalidOperationException("Wallpaper renderer is not ready.");
  var value=await web.ExecuteScriptAsync("window.takeDevourRocks()");
  return value=="null"?null:value;
 }
 public async Task UnpinDevourRocks(){if(!disposed&&Ready)await web.ExecuteScriptAsync("window.unpinDevourRocks()");}
 public async Task ReturnDevourRocks(string? state){
  if(disposed||!Ready)return;
  // The argument is JSON, not a script supplied by the user.
  string data="null";
  if(state!=null){using var json=JsonDocument.Parse(state);data=json.RootElement.GetRawText();}
  await web.ExecuteScriptAsync("window.returnDevourRocks("+data+")");
 }
 public async Task<string?> TakeDevourDisc(){
  if(!Ready)return null;
  try{var result=await web.ExecuteScriptAsync("window.takeDevourDisc()");return result=="null"?null:result;}
  catch(Exception ex){report("Devour disc snapshot unavailable: "+ex.Message);return null;}
 }
 public void Park(){parked=true;fallbackTimer.Stop();Hide();}
 public void Resume(){parked=false;appliedFallback="";desiredFallback="";fallbackRetryAt=0;TryAttachReady();}
 public async Task<string?> TakeDevourMatter(){
  if(!Ready)return null;
  try{var value=await web.ExecuteScriptAsync("window.takeDevourMatter()");return JsonSerializer.Deserialize<string>(value);}
  catch(Exception ex){report("Offscreen Devour matter unavailable: "+ex.Message);return null;}
 }
 public async Task SetDevourHoleHidden(bool hidden){
  if(!Ready)throw new InvalidOperationException("Wallpaper renderer is not ready.");devourHidden=hidden;
  var result=await web.ExecuteScriptAsync("(()=>{document.documentElement.classList.toggle('devour-clean-capture',"+(hidden?"true":"false")+");return true})()");
  if(result!="true")throw new InvalidOperationException("Wallpaper layer visibility failed.");
  // Give the compositor a presentation interval before the GDI snapshot.
  await Task.Delay(90);
 }
 string FallbackSpec(){
  try{using var doc=JsonDocument.Parse(latest);var q=doc.RootElement;if(!q.TryGetProperty("style",out var st)||(q.GetProperty("active").GetBoolean()||q.GetProperty("hold").GetBoolean()))return "";
   var b=targetBounds;return JsonSerializer.Serialize(new{holeEnabled=q.TryGetProperty("holeEnabled",out var he)?he.GetBoolean():true,style=st.GetString(),size=q.GetProperty("size").GetDouble(),rotation=q.GetProperty("rotation").GetInt32(),stars=q.GetProperty("stars").GetInt32(),realisticSpace=q.GetProperty("realisticSpace").GetBoolean(),spaceDebris=q.GetProperty("spaceDebris").GetBoolean(),debrisDensity=q.GetProperty("debrisDensity").GetInt32(),debrisSize=q.GetProperty("debrisSize").GetInt32(),debrisDrift=q.GetProperty("debrisDrift").GetInt32(),spaceDust=q.GetProperty("spaceDust").GetInt32(),palette=q.GetProperty("palette").GetString(),temperature=q.GetProperty("temperature").GetInt32(),brightness=q.GetProperty("brightness").GetInt32(),glow=q.GetProperty("glow").GetInt32(),discSpan=q.GetProperty("discSpan").GetInt32(),contrast=q.GetProperty("contrast").GetInt32(),saturation=q.GetProperty("saturation").GetInt32(),hueShift=q.GetProperty("hueShift").GetInt32(),starBrightness=q.GetProperty("starBrightness").GetInt32(),renderer=q.GetProperty("renderer").GetString(),discStyle=q.GetProperty("discStyle").GetString(),quality=q.GetProperty("gpuQuality").GetString(),battery=q.GetProperty("batteryRestricted").GetBoolean(),width=b.Width,height=b.Height});
  }catch{return "";}
 }
 async Task RefreshFallbackAsync(){
  if(disposed||parked||!Ready||fallbackBusy||devourHidden||intentionalPause||!canWriteFallback())return;
  if(!DesktopIntegration.IsInteractiveDesktop()){if(!fallbackDeferred){fallbackDeferred=true;report("Static fallback deferred until the interactive desktop is available.");}return;}
  if(fallbackDeferred){fallbackDeferred=false;fallbackRetryAt=0;fallbackFailures=0;fallbackChanged=Environment.TickCount64;report("Interactive desktop available; resuming static fallback.");}
  if(Environment.TickCount64<fallbackRetryAt)return;var spec=FallbackSpec();if(spec=="")return;
  if(spec!=desiredFallback){desiredFallback=spec;fallbackChanged=Environment.TickCount64;return;}
  if(spec==appliedFallback){
   if(Environment.TickCount64-fallbackVerified<10000)return;fallbackVerified=Environment.TickCount64;
   try{if(DesktopIntegration.IsFallbackCurrent(appliedFallbackPath,targetBounds))return;appliedFallback="";}catch(Exception ex){report("Static fallback verification: "+ex.Message);return;}
  }
  if(Environment.TickCount64-fallbackChanged<550)return;
  fallbackBusy=true;try{
   var json=await web.ExecuteScriptAsync("window.createStaticFallback("+spec+")");
   if(disposed||parked||intentionalPause||devourHidden||!canWriteFallback()||!DesktopIntegration.IsInteractiveDesktop()||spec!=FallbackSpec())return;
   var image=JsonSerializer.Deserialize<string>(json);if(image==null||!image.StartsWith("data:image/png;base64,"))return;
   string path=DesktopIntegration.ApplyFallback(Convert.FromBase64String(image[22..]),targetBounds);
   appliedFallback=spec;appliedFallbackPath=path;fallbackVerified=Environment.TickCount64;fallbackFailures=0;fallbackRetryAt=0;report("Static fallback synchronized: "+spec+" | "+Path.GetFileName(path));
  }catch(Exception ex){fallbackFailures=Math.Min(6,fallbackFailures+1);fallbackRetryAt=Environment.TickCount64+Math.Min(120000,5000L*(1L<<fallbackFailures));report("Static fallback retry deferred ("+ex.HResult.ToString("X8")+"): "+ex.Message);}
  finally{fallbackBusy=false;}
 }
 void RecoverGraphics(string why,bool balanced){
  if(disposed)return;expectingGpu=false;healthKey="";healthAt=progressAt=Environment.TickCount64;
  report(device+" graphics recovery: "+why);recoverGraphics(why,balanced);
 }
 void OnGraphicsHealth(string raw){
  try{using var doc=JsonDocument.Parse(raw);var q=doc.RootElement;var key=q.GetProperty("requested").GetString()+":"+q.GetProperty("quality").GetString();if(key!=healthKey)return;long now=Environment.TickCount64;healthAt=now;bool paused=q.GetProperty("paused").GetBoolean(),active=q.GetProperty("active").GetBoolean();long frames=q.GetProperty("completed").GetInt64();
   if(paused||!active||frames!=completed||!gpuReportedActive)progressAt=now;
   completed=frames;gpuReportedActive=active;
   var adapter=q.TryGetProperty("adapter",out var a)?a.GetString()??"":"";
   ActiveAdapter=expectingGpu&&!paused?adapter:"";
   int pixels=q.TryGetProperty("actual",out var px)?px.GetInt32():0;double fps=q.TryGetProperty("fps",out var fr)?fr.GetDouble():0;string tier=q.TryGetProperty("tier",out var tq)?tq.GetString()??"":"";
   GpuDetails=paused?"Paused":pixels>0?$"Effective quality: {tier.ToUpperInvariant()} | {pixels} x {pixels} | {fps:0.0} FPS":expectingGpu&&!string.IsNullOrEmpty(adapter)?"Testing sustainable GPU resolution...":"";
   if(active&&!paused&&expectingGpu&&q.TryGetProperty("settled",out var settled)&&settled.GetBoolean()&&WallpaperProfile.Qualities.Contains(tier)&&Array.IndexOf(WallpaperProfile.Qualities,tier)<Array.IndexOf(WallpaperProfile.Qualities,q.GetProperty("quality").GetString())){recoverGraphics("adaptive-quality:"+tier,true);return;}
   if(!string.IsNullOrEmpty(adapter)&&expectingGpu&&adapterKey!="auto"&&adapterKey!="cpu"&&(selectedAdapter==null||!selectedAdapter.Matches(adapter))){RecoverGraphics("Selected GPU could not be verified; actual adapter: "+adapter,false);}

  }catch{}
 }
 void CheckGraphicsHealth(){
  if(!ready||!expectingGpu||intentionalPause||devourHidden||disposed)return;long now=Environment.TickCount64;
  if(now-healthAt>9000||gpuReportedActive&&now-progressAt>6500){
   RecoverGraphics("Renderer stopped responding or GPU made no completed-frame progress",false);
   if(coreConfigured&&!disposed)try{web.CoreWebView2.Reload();}catch{}
  }
 }
 public void Publish(string json){latest=json;
  try{using var doc=JsonDocument.Parse(json);var q=doc.RootElement;string requested=q.GetProperty("renderer").GetString()??"video";var key=requested+":"+q.GetProperty("gpuQuality").GetString();bool paused=q.GetProperty("renderPaused").GetBoolean()||q.GetProperty("batteryRestricted").GetBoolean();
   if(healthKey!=key||intentionalPause!=paused){healthKey=key;healthAt=progressAt=Environment.TickCount64;completed=0;gpuReportedActive=false;}
   expectingGpu=(requested=="auto"||requested=="procedural")&&(!q.TryGetProperty("holeEnabled",out var hole)||hole.GetBoolean());intentionalPause=paused;if(!expectingGpu||paused){ActiveAdapter="";GpuDetails="";}
  }catch{}
  if(!ready||!coreConfigured||disposed)return;try{web.CoreWebView2.PostWebMessageAsJson(json);}catch{ready=false;rendererRecoveryAt=Environment.TickCount64+3000;}}
 protected override void Dispose(bool disposing){if(disposing&&!disposed){disposed=true;ready=false;watchdog.Stop();watchdog.Dispose();fallbackTimer.Stop();fallbackTimer.Dispose();web.Dispose();}base.Dispose(disposing);}
}





