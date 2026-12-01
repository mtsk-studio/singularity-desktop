using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Singularity.NativeGpuVideo;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using static Vortice.Direct3D11.D3D11;
using static Vortice.MediaFoundation.MediaFactory;
namespace SingularityDesktop;

// Experimental native wallpaper only; compatibility host retains the existing
// effect and procedural paths. No power or desktop-icon mutations here.
internal sealed class NativeWallpaperHost:Form,IWallpaperRenderer {
 readonly Rectangle bounds;readonly Action<string> report;readonly Action<string> failed;readonly Action<long> arrival;readonly Func<bool> canWriteFallback;
 readonly System.Windows.Forms.Timer timer=new(){Interval=8};
 readonly Stopwatch clock=Stopwatch.StartNew();
 ID3D11Device? dev;ID3D11DeviceContext? ctx;IDXGISwapChain1? chain;ID3D11RenderTargetView? target;SceneCompositor? scene;NativeGravityLayer? gravity;
 IDXGISurface? surface;IMFDXGIDeviceManager? manager;IMFMediaEngine? player;MFByteStream? stream;
 SceneSettings state=new();string file="",latest="";double rate,frameAt,lastFrame,mediaStart;long layerAt,fallbackAt;string fallbackKey="",writtenKey="";int generation;
 volatile bool canPlay,mediaError;bool started,paused,dirty=true,disposed,parked,attached,mf,hidden,poster,failedOnce;
 IntPtr parent;
 public bool Ready=>attached&&!disposed&&!parked&&!failedOnce;
 public string RenderStatus=>Ready?"Native Direct3D 11 (trial)":"Native initializing";
 public string ActiveAdapter{get;private set;}="";
 public string GpuDetails{get;private set;}="";
 static string Assets=>Path.Combine(AppContext.BaseDirectory,"WebWallpaper");
 public NativeWallpaperHost(Rectangle bounds,Action<string> report,Action<string> failed,Func<bool> canWriteFallback,Action<long> arrival){
  this.bounds=bounds;this.report=report;this.failed=failed;this.arrival=arrival;this.canWriteFallback=canWriteFallback;
  Text="Singularity Direct3D wallpaper";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
  Bounds=new Rectangle(-10000,-10000,bounds.Width,bounds.Height);BackColor=Color.Black;
  timer.Tick+=(s,e)=>{try{TickFrame();}catch(Exception ex){Fail(ex);}};
 }
 protected override bool ShowWithoutActivation=>true;
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
 public Task StartAsync(){if(disposed)return Task.CompletedTask;timer.Start();return Task.CompletedTask;}
 void Initialize(){
  MFStartup().CheckError();mf=true;
    using var selectedFactory=Vortice.DXGI.DXGI.CreateDXGIFactory1<IDXGIFactory1>();
  var selection=GraphicsAdapters.Find(state.GpuAdapter);
  IDXGIAdapter1? selected=null;
  if(selection!=null)selectedFactory.EnumAdapters1((uint)selection.Index,out selected).CheckError();
  using(selected){
   D3D11CreateDevice(selected?.NativePointer??IntPtr.Zero,selected!=null?DriverType.Unknown:state.GpuAdapter=="cpu"?DriverType.Warp:DriverType.Hardware,DeviceCreationFlags.BgraSupport|(state.GpuAdapter=="cpu"?DeviceCreationFlags.None:DeviceCreationFlags.VideoSupport),new[]{FeatureLevel.Level_11_1,FeatureLevel.Level_11_0},out ID3D11Device created,out FeatureLevel level,out ID3D11DeviceContext context).CheckError();
   dev=created;ctx=context;GpuDetails=level.ToString();
  }
  var d=dev!;var c=ctx!;
  dev=d;ctx=c;using(var mt=d.QueryInterface<ID3D11Multithread>())mt.SetMultithreadProtected(true);
  using var dx=d.QueryInterface<IDXGIDevice>();using var adapter=dx.GetAdapter();using var factory=adapter.GetParent<IDXGIFactory2>();
  ActiveAdapter=adapter.Description.Description;
  Show();parent=DesktopWallpaperLayer.Attach(Handle,bounds).Parent;
  chain=factory.CreateSwapChainForHwnd(d,Handle,new SwapChainDescription1{Width=(uint)bounds.Width,Height=(uint)bounds.Height,Format=Format.B8G8R8A8_UNorm,SampleDescription=new SampleDescription(1,0),BufferUsage=Usage.RenderTargetOutput,BufferCount=2,Scaling=Scaling.Stretch,SwapEffect=SwapEffect.FlipDiscard,AlphaMode=AlphaMode.Ignore});
  using(var buffer=chain.GetBuffer<ID3D11Texture2D>(0))target=d.CreateRenderTargetView(buffer);
  scene=new SceneCompositor(d,c,Assets,Path.Combine(AppContext.BaseDirectory,"NativeShaders"),bounds.Width,bounds.Height,state,arrival,msg=>{try{if(!disposed&&IsHandleCreated)BeginInvoke((Action)(()=>report(msg)));}catch{}});
  surface=scene.MediaSurface();manager=MFCreateDXGIDeviceManager();manager.ResetDevice(d).CheckError();
  scene.ShowPoster();poster=true;dirty=true;UpdateMedia();
  Draw(clock.Elapsed.TotalSeconds);attached=true;report("Native Direct3D wallpaper attached: "+ActiveAdapter);
 }
 void UpdateMedia(){
  if(scene==null)return;
  bool procedural=state.Renderer is "procedural" or "auto"&&!state.Static&&state.HoleEnabled;
  if(procedural){StopMedia();gravity??=new NativeGravityLayer(dev!,ctx!,Path.Combine(AppContext.BaseDirectory,"NativeShaders"));return;}gravity?.Dispose();gravity=null;
  bool staticMode=state.Static||!state.HoleEnabled;
  if(staticMode){StopMedia();if(!poster){scene.ShowPoster();poster=true;}return;}
  var next=state.Video(Assets);
  if(player!=null&&file==next.File){if(rate!=next.Rate){rate=next.Rate;if(started)player.PlaybackRate=rate;}return;}
  StopMedia();file=next.File;rate=next.Rate;scene.ShowPoster();poster=true;
  int token=++generation;using var factory=new IMFMediaEngineClassFactory();using var a=MFCreateAttributes(2);a.VideoOutputFormat=Format.B8G8R8A8_UNorm;a.DxgiManager=manager!;
  player=factory.CreateInstance(MediaEngineCreateFlags.None,a,(e,p1,p2)=>{if(token!=generation)return;if(e==MediaEngineEvent.CanPlay)canPlay=true;else if(e is MediaEngineEvent.Error or MediaEngineEvent.Abort)mediaError=true;});
  player.Muted=true;player.Loop=true;stream=new MFByteStream(file);using var ex=player.QueryInterface<IMFMediaEngineEx>();ex.SetSourceFromByteStream(stream,file);mediaStart=clock.Elapsed.TotalSeconds;
 }
 void StopMedia(){++generation;try{player?.Shutdown();}catch{}player?.Dispose();player=null;stream?.Dispose();stream=null;file="";started=canPlay=mediaError=paused=false;}
 void TickFrame(){
  if(disposed||parked||failedOnce)return;
  if(dev==null){if(Native.ListView()==IntPtr.Zero||!DesktopIntegration.IsInteractiveDesktop())return;Initialize();return;}
  long now=Environment.TickCount64;
  if(now>=layerAt){layerAt=now+1500;if(!DesktopWallpaperLayer.Owns(Handle,parent,bounds)){parent=DesktopWallpaperLayer.Attach(Handle,bounds).Parent;dirty=true;}}
  if(mediaError)throw new InvalidOperationException("Native video decode failed.");
  double time=clock.Elapsed.TotalSeconds;
  if(player!=null){
   if(!started&&canPlay){player.PlaybackRate=rate;player.Play().CheckError();started=true;}
   if(!started&&time-mediaStart>12)throw new TimeoutException("Native video startup timed out.");
   if(started&&paused!=state.Paused){paused=state.Paused;if(paused)player.Pause().CheckError();else{player.Play().CheckError();lastFrame=time;}}
   if(started&&!paused&&player.OnVideoStreamTick(out long stamp)&&stamp!=long.MinValue){player.TransferVideoFrame(surface!,null,new RawRect(0,0,1440,1440),null);poster=false;dirty=true;lastFrame=time;}
   if(started&&!paused&&time-Math.Max(lastFrame,mediaStart)>12)throw new TimeoutException("Native video stopped presenting.");
  }
  scene?.TrimEffects(time);
  if(!state.Paused&&(gravity!=null||state.Motion||state.SpaceDebris&&!state.Static||state.Active||state.Hold||state.GravityStrength>0))dirty=true;
  if(dirty&&time>=frameAt){Draw(time);frameAt=time+1d/Math.Clamp(state.RenderFps,15,240);}
  if(!hidden&&!state.Active&&!state.Hold&&canWriteFallback()&&now>=fallbackAt&&fallbackKey!=writtenKey){
   fallbackAt=now+5000;
   try{var png=ReadFrame(false);DesktopIntegration.ApplyFallback(png,bounds);writtenKey=fallbackKey;report("Native static fallback synchronized.");}catch(Exception ex){report("Native fallback deferred: "+ex.Message);}
  }
 }
 int GravityDisplay=>(int)Math.Ceiling(state.Disk(bounds.Width,bounds.Height)*50/44*Math.Clamp(DeviceDpi/96d,1,2));
 void Draw(double time){scene!.Draw(target!,time,gravity?.Render(state,time,GravityDisplay));chain!.Present(1,PresentFlags.None).CheckError();dirty=false;}
 void Fail(Exception ex){if(failedOnce||disposed)return;failedOnce=true;timer.Stop();report("Native renderer compatibility fallback: "+ex.Message);failed(ex.Message);}
 public void Publish(string json){
  if(disposed||json==latest)return;latest=json;
  try{
   var next=SceneSettings.Parse(json);var old=state;state=next;
   var key=JsonSerializer.Serialize(next with{Events=JsonSerializer.SerializeToElement(Array.Empty<object>()),GravityStrength=0,GravityX=0,GravityY=0,RenderPaused=false,RenderFps=60});
   if(key!=fallbackKey){fallbackKey=key;fallbackAt=Environment.TickCount64+800;}
   if(scene==null)return;
   if(next.Top!=old.Top)poster=false;
   if(next with{Events=default} != old with{Events=default}){scene.Apply(state);UpdateMedia();dirty=true;}else if(next.Active||old.Active||next.Hold||old.Hold){scene.ApplyEffects(state);dirty=true;}
  }catch(Exception ex){Fail(ex);}
 }
 byte[] ReadFrame(bool clean){
  if(scene==null||ctx==null||dev==null||target==null)throw new InvalidOperationException("Native surface unavailable.");
  // Read an offscreen render target, not the current desktop; no visible flash.
  int w=bounds.Width,h=bounds.Height;
  using var render=dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,(uint)w,(uint)h,1,1,BindFlags.RenderTarget));
  using var rt=dev.CreateRenderTargetView(render);
  using var staging=dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,(uint)w,(uint)h,1,1,BindFlags.None,ResourceUsage.Staging,CpuAccessFlags.Read));
  try{if(clean)scene.SetHidden(true);scene.Draw(rt,clock.Elapsed.TotalSeconds,clean?null:gravity?.Render(state,clock.Elapsed.TotalSeconds,GravityDisplay));ctx.CopyResource(staging,render);}
  finally{if(clean)scene.SetHidden(hidden);}
  using var bitmap=new Bitmap(w,h,PixelFormat.Format32bppRgb);var bits=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
  try{ctx.Map(staging,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None,out var mapped).CheckError();try{var row=new byte[w*4];for(int y=0;y<h;y++){Marshal.Copy(IntPtr.Add(mapped.DataPointer,(int)(y*mapped.RowPitch)),row,0,row.Length);Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);}}finally{ctx.Unmap(staging,0);}}
  finally{bitmap.UnlockBits(bits);}
  using var ms=new MemoryStream();bitmap.Save(ms,ImageFormat.Png);return ms.ToArray();
 }
 public Task<string?> TakeDevourMatter()=>Task.FromResult<string?>("data:image/png;base64,"+Convert.ToBase64String(ReadFrame(true)));
 public Task<string?> TakeDevourDisc(){
  if(!state.HoleEnabled)return Task.FromResult<string?>(null);
  if(gravity!=null&&dev!=null&&ctx!=null){var png=scene!.ProceduralSnapshot(gravity.Render(state,clock.Elapsed.TotalSeconds,GravityDisplay));return Task.FromResult<string?>(JsonSerializer.Serialize(new{kind="gpu",image="data:image/png;base64,"+Convert.ToBase64String(png),extent=Math.Ceiling(state.Disk(bounds.Width,bounds.Height)*50/44),renderer=state.Renderer}));}
  if(player==null||poster)return Task.FromResult<string?>(JsonSerializer.Serialize(new{kind="static",renderer=state.Renderer}));
  var tag=Path.GetFileNameWithoutExtension(file).Split('-').Last();return Task.FromResult<string?>(JsonSerializer.Serialize(new{kind="video",renderer=state.Renderer,phase=player.CurrentTime/Math.Max(.001,player.Duration)%1,tag}));
 }
 public Task<string?> TakeDevourRocks(){if(scene==null||!state.SpaceDebris)return Task.FromResult<string?>(null);scene.UnpinRocks();var raw=scene.TakeRocks();if(raw==null)return Task.FromResult<string?>(null);using var doc=JsonDocument.Parse(raw);return Task.FromResult<string?>(JsonSerializer.Serialize(new{field=doc.RootElement,settings=new{stars=state.Stars,spaceDebris=state.SpaceDebris,debrisDensity=state.DebrisDensity,debrisSize=state.DebrisSize,debrisDrift=state.DebrisDrift,radiusRatio=state.RadiusRatio,batteryRestricted=state.BatteryRestricted,renderer=state.Renderer}}));}
 public Task ReturnDevourRocks(string? s){scene?.ReturnRocks(s);return Task.CompletedTask;}
 public Task UnpinDevourRocks(){scene?.UnpinRocks();return Task.CompletedTask;}
 public async Task SetDevourHoleHidden(bool v){hidden=v;scene?.SetHidden(v);dirty=true;if(attached)Draw(clock.Elapsed.TotalSeconds);await Task.Delay(90);}
 public void Park(){parked=true;timer.Stop();if(player!=null&&started)try{player.Pause();paused=true;}catch{}Hide();}
 public void Resume(){if(disposed||failedOnce)return;parked=false;dirty=true;if(dev!=null){Show();parent=DesktopWallpaperLayer.Attach(Handle,bounds).Parent;}timer.Start();}
 protected override void Dispose(bool disposing){if(disposing&&!disposed){disposed=true;timer.Stop();timer.Dispose();StopMedia();ctx?.ClearState();surface?.Dispose();gravity?.Dispose();scene?.Dispose();target?.Dispose();chain?.Dispose();manager?.Dispose();ctx?.Flush();ctx?.Dispose();dev?.Dispose();if(mf)MFShutdown();}base.Dispose(disposing);}
}