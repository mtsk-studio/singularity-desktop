using Singularity.NativeGpuVideo;
namespace SingularityDesktop;

// Local opt-in trial. The compatibility renderer is used for features that
// still require the original rendering pipeline. The idle renderer is disposed
// on a successful handoff, not kept as a second resident browser.
internal sealed class TrialWallpaperHost:IWallpaperRenderer {
 readonly Func<StandaloneHost> browserFactory;
 readonly Func<NativeWallpaperHost> nativeFactory;
 readonly Action<string> report;
 readonly System.Windows.Forms.Timer timer=new(){Interval=100};
 IWallpaperRenderer? current,pending,devourOwner;
 string latest="{}";SceneSettings state=new();
 bool started,disposed,parked,nativeFailed;
 long compatibilityUntil,pendingSince;
 internal TrialWallpaperHost(Action<string> logger,Action<long> arrival,string device,Rectangle bounds,Action<string,bool> recover,string adapter,Func<bool>? allowFallback){
  report=logger;browserFactory=()=>new StandaloneHost(logger,arrival,device,bounds,recover,adapter,allowFallback);
  nativeFactory=()=>new NativeWallpaperHost(bounds,logger,why=>{nativeFailed=true;report("Native trial disabled for this activation: "+why);},allowFallback??(()=>true),arrival);
  timer.Tick+=(s,e)=>{try{Reconcile();}catch(Exception ex){report("Trial renderer handoff: "+ex.Message);nativeFailed=true;}};
 }
 internal static bool RequiresCompatibility(SceneSettings q)=>false;
 bool WantBrowser=>nativeFailed||RequiresCompatibility(state)||Environment.TickCount64<compatibilityUntil;
 public bool Ready=>current?.Ready==true;
 public string RenderStatus=>current?.RenderStatus??"Native trial initializing";
 public string ActiveAdapter=>current?.ActiveAdapter??"";
 public string GpuDetails=>current?.GpuDetails??"";
 public Task StartAsync(){if(disposed||started)return Task.CompletedTask;started=true;timer.Start();Reconcile();return Task.CompletedTask;}
 void Reconcile(){
  if(disposed||!started||parked||devourOwner!=null)return;
  bool browser=WantBrowser;
  if(pending!=null){
   if((pending is StandaloneHost)!=browser){pending.Dispose();pending=null;}
   else if(pending.Ready){
    var previous=current;current=pending;pending=null;
    previous?.Dispose();current.Publish(latest);
    report(current is NativeWallpaperHost?"Native trial wallpaper active.":"Compatibility wallpaper active.");
    return;
   }else if(pending is NativeWallpaperHost&&(nativeFailed||Environment.TickCount64-pendingSince>18000)){
    pending.Dispose();pending=null;nativeFailed=true;return;
   }else return;
  }
  if(current!=null&&(current is StandaloneHost)==browser)return;
  pending=browser?browserFactory():nativeFactory();pendingSince=Environment.TickCount64;
  pending.Publish(latest);_=pending.StartAsync();
 }
 public void Publish(string json){
  if(disposed)return;
  latest=json;state=SceneSettings.Parse(json);
  if(RequiresCompatibility(state))compatibilityUntil=Environment.TickCount64+15000;
  current?.Publish(json);pending?.Publish(json);
  if(started)Reconcile();
 }
 IWallpaperRenderer Owner()=>devourOwner??current??throw new InvalidOperationException("Wallpaper not ready.");
 public Task<string?> TakeDevourDisc(){devourOwner=Owner();return devourOwner.TakeDevourDisc();}
 public Task<string?> TakeDevourMatter()=>Owner().TakeDevourMatter();
 public Task<string?> TakeDevourRocks()=>Owner().TakeDevourRocks();
 public async Task ReturnDevourRocks(string? s){try{await Owner().ReturnDevourRocks(s);}finally{devourOwner=null;}}
 public Task UnpinDevourRocks()=>Owner().UnpinDevourRocks();
 public Task SetDevourHoleHidden(bool hidden)=>Owner().SetDevourHoleHidden(hidden);
 public void Park(){parked=true;pending?.Park();current?.Park();}
 public void Resume(){parked=false;current?.Resume();pending?.Resume();Reconcile();}
 public void Dispose(){if(disposed)return;disposed=true;timer.Dispose();pending?.Dispose();current?.Dispose();pending=current=devourOwner=null;}
}