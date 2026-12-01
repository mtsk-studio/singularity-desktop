using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;
namespace SingularityDesktop;

enum CaptureMode { VisualOnly, Eject, Recycle, Random }
sealed class Config : IViewAppearance {
 public const int BaseSize=28;
 public const int CurrentVersion=24;
 public int Version {get;set;}=CurrentVersion;
 public string PrimaryDevice {get;set;}="";
 public ViewAppearance? OtherViewAppearance {get;set;}=new();
 public string Palette {get;set;}="original"; public int Temperature {get;set;}=5500; public int Brightness {get;set;}=100; public int Glow {get;set;}=100;
 public string DiscStyle {get;set;}="standard"; public string Renderer {get;set;}="video"; public string Quality {get;set;}="1080p"; public string GpuAdapter {get;set;}="auto"; public int DiscSpan {get;set;}=100; public int LightSpeed {get;set;}=100; public int Contrast {get;set;}=100; public int Saturation {get;set;}=100; public int HueShift {get;set;}=0; public int StarBrightness {get;set;}=100; public bool DynamicGravity {get;set;}=true;
 public int Fps {get;set;}=0; public bool HoleEnabled {get;set;}=true; public bool PauseFullscreen {get;set;}=true; public bool BatterySaver {get;set;}=true;
 public Dictionary<string,WallpaperProfile> DisplayProfiles {get;set;}=new(StringComparer.OrdinalIgnoreCase);
 public int RecycleArtworkSize {get;set;}=101; public int RecycleArtworkOffset {get;set;}=13; public int RecycleArtworkRotation {get;set;}=348; public bool BlackHoleRecycleIcon {get;set;}=true; public bool StartAtSignIn {get;set;}=false;
 public int Zoom {get;set;}=100;
 public int Radius {get;set;}=78;
 public const double EdgeAlignX=.5, EdgeAlignY=.5; public const double TopAlignX=.5, TopAlignY=.5; public double CaptureX {get;set;}=EdgeAlignX;
 public double CaptureY {get;set;}=EdgeAlignY;
 public string Style {get;set;}="edge";
 
 public bool DockLeft {get;set;}=false;
 public int Stars {get;set;}=260; public int Rotation {get;set;}=0; public bool WhiteEffect {get;set;}=false; public int Animation {get;set;}=2; public bool DevourEnabled {get;set;}=false; public int DevourSpeed {get;set;}=100; public int DevourBlast {get;set;}=1; public static int NormalizeDevourSpeed(int value)=>Math.Clamp((int)Math.Round(Math.Clamp(value,50,200)/25.0)*25,50,200); public bool WindowCloseEnabled {get;set;}=false; public int WindowCloseSpeed {get;set;}=125; public int MaximizedCloseSpeed {get;set;}=150; public int WindowCloseCurveVersion {get;set;}=1; public bool WindowCloseSoundEnabled {get;set;}=true; public int WindowCloseSoundVolume {get;set;}=65; public bool Vibration {get;set;}=true; public bool SoundEnabled {get;set;}=true; public int SoundVolume {get;set;}=65; public bool IconSoundEnabled {get;set;}=true; public int IconSoundVolume {get;set;}=65;
 public bool OrbitStars {get;set;}=false; public bool RealisticSpace {get;set;}=false; public bool SpaceDebris {get;set;}=false; public int DebrisDensity {get;set;}=65; public int DebrisSize {get;set;}=50; public int DebrisDrift {get;set;}=35; public int SpaceDust {get;set;}=55; public int TopSpeed {get;set;}=100; public int EdgeSpeed {get;set;}=100; public int TopStarSpeed {get;set;}=100; public int EdgeStarSpeed {get;set;}=100; public uint DevourModifier {get;set;}=2; public int DevourKey {get;set;}=0x44;
 public int ShutdownDevourSeconds {get;set;}=8; public DevourMode DevourBehavior {get;set;}=DevourMode.Classic;
 public Dictionary<DevourMode,DevourBinding> DevourModeBindings {get;set;}=DevourModes.DefaultBindings();
 public int PlaybackSpeed=>Style=="top"?TopSpeed:EdgeSpeed;
 public static bool ValidShortcut(uint m,int k)=>(m is 1 or 2 or 4 or 8)&&!(m==8&&k==0x4C)&&!(m==1&&k is 0x09 or 0x73)&&ShortcutKeys.Allowed(k);

 public static string ModifierName(uint m)=>m switch{1=>"Alt",2=>"Ctrl",4=>"Shift",8=>"Win",_=>"Ctrl"};
 public string ShortcutName=>ModifierName(DevourModifier)+"+"+ShortcutKeys.Label(DevourKey);
 public CaptureMode Mode {get;set;}=CaptureMode.Eject; public bool CaptureEnabled {get;set;}=false;
 public double Size=>BaseSize*Zoom/100.0;
 public int EffectiveRadius(int width)=>Math.Clamp(Radius,35,500);
 public void Align(){CaptureX=CaptureY=.5;}
 public void RestoreDefaults(){var defaults=new Config{PrimaryDevice=PrimaryDevice};foreach(var p in typeof(Config).GetProperties(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public))if(p.CanRead&&p.CanWrite&&p.GetIndexParameters().Length==0)p.SetValue(this,p.GetValue(defaults));}
 public static string FileName=>Path.Combine(Program.DataRoot,"settings.json");
 public static Config Normalize(Config c){if(c.Version<12)c.RecycleArtworkSize=50;if(c.Version<14){c.IconSoundEnabled=c.SoundEnabled;c.IconSoundVolume=c.SoundVolume;foreach(var p in (c.DisplayProfiles??new()).Values)if(p!=null){p.IconSoundEnabled=p.SoundEnabled;p.IconSoundVolume=p.SoundVolume;}}if(c.Version<15){
  if(WallpaperProfile.IsLegacyCrimson(c.Palette,c.Temperature,c.Brightness,c.Glow,c.Contrast,c.Saturation,c.HueShift,c.DiscStyle,c.StarBrightness,c.DiscSpan)){c.Brightness=112;c.Glow=95;c.Contrast=110;c.Saturation=108;c.DiscStyle="standard";}
  foreach(var p in (c.DisplayProfiles??new()).Values)p?.UpgradeCrimson();
 }bool retiredLegacyMode=!Enum.IsDefined(c.DevourBehavior);bool legacyShortcuts=c.Version<21;bool legacyViews=c.Version<16;bool legacyCenter=c.Version<19;if(legacyCenter){c.Align();foreach(var p in (c.DisplayProfiles??new()).Values)if(p!=null)p.CaptureX=p.CaptureY=.5;}if(c.Version<19){if(c.WindowCloseSpeed==50)c.WindowCloseSpeed=125;if(c.MaximizedCloseSpeed==100)c.MaximizedCloseSpeed=150;}if(c.Version>CurrentVersion)throw new InvalidDataException("This configuration was created by a newer version.");c.Version=CurrentVersion;
 c.Palette=WallpaperProfile.Palettes.Contains(c.Palette)?c.Palette:"original";c.Temperature=Math.Clamp(c.Temperature,2500,12000);c.Brightness=Math.Clamp(c.Brightness,25,160);c.Glow=Math.Clamp(c.Glow,0,200);c.DiscStyle=WallpaperProfile.DiscStyles.Contains(c.DiscStyle)?c.DiscStyle:"standard";c.Renderer=WallpaperProfile.Renderers.Contains(c.Renderer)?c.Renderer:"video";c.Quality=WallpaperProfile.NormalizeQuality(c.Quality);c.GpuAdapter=GraphicsAdapters.Normalize(c.GpuAdapter);if(c.GpuAdapter=="cpu"&&c.Renderer is "auto" or "procedural")c.Renderer="video";c.DynamicGravity=true;c.PauseFullscreen=true;c.DiscSpan=Math.Clamp(c.DiscSpan,70,160);c.LightSpeed=Math.Clamp(c.LightSpeed,0,300);c.Contrast=Math.Clamp(c.Contrast,50,180);c.Saturation=Math.Clamp(c.Saturation,0,200);c.HueShift=Math.Clamp(c.HueShift,-180,180);c.StarBrightness=Math.Clamp(c.StarBrightness,0,200);c.Fps=DisplayRefresh.Normalize(c.Fps);
 c.DisplayProfiles=(c.DisplayProfiles??new()).Where(x=>!string.IsNullOrEmpty(x.Key)&&x.Key.Length<128&&x.Value!=null).Take(16).GroupBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).ToDictionary(x=>x.Key,x=>{var profile=x.First().Value;profile.Normalize();return profile;},StringComparer.OrdinalIgnoreCase);c.RecycleArtworkSize=Math.Clamp(c.RecycleArtworkSize,0,150);c.RecycleArtworkOffset=Math.Clamp(c.RecycleArtworkOffset,-100,100);c.RecycleArtworkRotation=Math.Clamp(c.RecycleArtworkRotation,0,360);c.IconSoundVolume=Math.Clamp(c.IconSoundVolume,0,100);c.TopStarSpeed=Math.Clamp(c.TopStarSpeed,0,300);c.EdgeStarSpeed=Math.Clamp(c.EdgeStarSpeed,0,300);c.TopSpeed=Math.Clamp(c.TopSpeed,25,200);c.EdgeSpeed=Math.Clamp(c.EdgeSpeed,25,200);if(!ValidShortcut(c.DevourModifier,c.DevourKey)){c.DevourModifier=2;c.DevourKey=0x44;}c.Zoom=Math.Clamp(c.Zoom,100,250);c.Radius=Math.Clamp(c.Radius,35,500);c.Stars=Math.Clamp(c.Stars,0,10000);c.DebrisDensity=Math.Clamp(c.DebrisDensity,0,100);c.DebrisSize=Math.Clamp(c.DebrisSize,0,100);c.DebrisDrift=Math.Clamp(c.DebrisDrift,0,100);c.SpaceDust=Math.Clamp(c.SpaceDust,0,100);c.Rotation=Math.Clamp(c.Rotation,0,360);c.Animation=2;if(c.WindowCloseCurveVersion<1){if(c.WindowCloseSpeed==100)c.WindowCloseSpeed=50;c.WindowCloseCurveVersion=1;}c.DevourBlast=c.DevourBlast==2?2:1;c.DevourSpeed=NormalizeDevourSpeed(c.DevourSpeed);c.DevourBehavior=DevourMode.Classic;c.ShutdownDevourSeconds=ShutdownDevour.Duration(c.ShutdownDevourSeconds);c.DevourModeBindings=DevourModes.Normalize(c.DevourModeBindings);if(legacyShortcuts&&!retiredLegacyMode&&!c.DevourModeBindings.ContainsKey(c.DevourBehavior)&&!c.DevourModeBindings.Values.Contains(new DevourBinding(c.DevourModifier,c.DevourKey)))c.DevourModeBindings[c.DevourBehavior]=new(c.DevourModifier,c.DevourKey);c.WindowCloseSpeed=Math.Clamp(c.WindowCloseSpeed,1,200);c.MaximizedCloseSpeed=Math.Clamp(c.MaximizedCloseSpeed,35,200);c.WindowCloseSoundVolume=Math.Clamp(c.WindowCloseSoundVolume,0,100);c.SoundVolume=Math.Clamp(c.SoundVolume,0,100);c.CaptureX=double.IsFinite(c.CaptureX)?Math.Clamp(c.CaptureX,0,1):EdgeAlignX;c.CaptureY=double.IsFinite(c.CaptureY)?Math.Clamp(c.CaptureY,0,1):EdgeAlignY;c.Style=c.Style=="top"?"top":"edge";if(!Enum.IsDefined(c.Mode))c.Mode=CaptureMode.Eject;ViewAppearance.NormalizeOther(c,legacyViews);return c;} public static Config Load(){
  Config c;
  if(!File.Exists(FileName))c=ReadLastGood()??new();
  else{
   var raw=File.ReadAllText(FileName);
   try{
    using var doc=JsonDocument.Parse(raw);
    if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new JsonException("Settings must be an object.");
    if(doc.RootElement.TryGetProperty("Version",out var v)&&v.TryGetInt32(out int version)&&version>CurrentVersion)throw new NotSupportedException("Settings belong to a newer version. Install that version; your settings have not been changed.");
    // Remove retired enum names before deserializing older settings. Preserve every unrelated property.
    if(doc.RootElement.TryGetProperty("DevourModeBindings",out var bindings)&&bindings.ValueKind==JsonValueKind.Object||doc.RootElement.TryGetProperty("DevourBehavior",out _)){
     var node=System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
     if(node["DevourModeBindings"] is System.Text.Json.Nodes.JsonObject modes){foreach(var key in modes.Select(p=>p.Key).ToArray())if(key.Equals("Lock",StringComparison.OrdinalIgnoreCase)||key=="1"||key.Equals("Sleep",StringComparison.OrdinalIgnoreCase)||key.Equals("DisplayOff",StringComparison.OrdinalIgnoreCase)||key=="2"||key=="3")modes.Remove(key);}
     if(node["DevourBehavior"] is System.Text.Json.Nodes.JsonValue oldMode){if(oldMode.ToString().Equals("Lock",StringComparison.OrdinalIgnoreCase))node["DevourBehavior"]=1;else if(oldMode.ToString().Equals("Sleep",StringComparison.OrdinalIgnoreCase))node["DevourBehavior"]=2;else if(oldMode.ToString().Equals("DisplayOff",StringComparison.OrdinalIgnoreCase))node["DevourBehavior"]=3;}
     raw=node.ToJsonString();
    }
    c=JsonSerializer.Deserialize<Config>(raw)??throw new JsonException("Empty settings.");
    if(c.Version<21&&!doc.RootElement.TryGetProperty("DevourModeBindings",out _))c.DevourModeBindings=new();if(!doc.RootElement.TryGetProperty("OtherViewAppearance",out _))c.Version=Math.Min(c.Version,15);
    if(c.Version<CurrentVersion){var backup=FileName+".before-v"+CurrentVersion;if(!File.Exists(backup))File.Copy(FileName,backup);}
    c=Normalize(c);
   }catch(JsonException){
    // Do not silently destroy corrupt data or grant integrations.
    var backup=FileName+".corrupt-"+Guid.NewGuid().ToString("N");
    File.Copy(FileName,backup);c=new(){BlackHoleRecycleIcon=false};var recovered=false;
    var previous=ReadLastGood();if(previous!=null){c=previous;recovered=true;}
    File.AppendAllText(Path.Combine(Program.DataRoot,"activity.log"),"Invalid settings preserved at "+Path.GetFileName(backup)+(recovered?"; recovered last good settings.":"; safe defaults loaded.")+Environment.NewLine);
   }
  }
  c.BindPrimary(Screen.PrimaryScreen?.DeviceName??"");
  GpuRecovery.Restore(c);return c;
 }
 internal bool BindPrimary(string device){
  if(string.IsNullOrWhiteSpace(device)||string.Equals(device,PrimaryDevice,StringComparison.OrdinalIgnoreCase))return false;
  if(string.IsNullOrWhiteSpace(PrimaryDevice)){PrimaryDevice=device;return false;}
  var previous=WallpaperProfile.From(this);previous.Enabled=false;previous.CaptureEnabled=false;if(previous.Mode==CaptureMode.Recycle)previous.Mode=CaptureMode.VisualOnly;
  DisplayProfiles[PrimaryDevice]=previous;
  if(!DisplayProfiles.Remove(device,out var next))next=new WallpaperProfile();
  var audio=(SoundEnabled,SoundVolume,IconSoundEnabled,IconSoundVolume);
  next.Apply(this,true);(SoundEnabled,SoundVolume,IconSoundEnabled,IconSoundVolume)=audio;
  PrimaryDevice=device;return true;
 }

 static Config? ReadLastGood(){
  var path=FileName+".last-good";if(!File.Exists(path))return null;
  try{
   var previous=JsonSerializer.Deserialize<Config>(File.ReadAllText(path));
   if(previous==null)return null;
   if(previous.Version>CurrentVersion)throw new NotSupportedException("Settings backup belongs to a newer version. Install that version; your settings have not been changed.");
   return Normalize(previous);
  }catch(JsonException){return null;}
 }
 internal Config? PreviewBaseline;internal Config Snapshot()=>JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(this))!;
  internal static void SaveSnapshot(Config value){
  var bytes=System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value,new JsonSerializerOptions{WriteIndented=true}));
  // Replace the primary and then the recovery copy atomically. If the second write
  // fails, autosave retries; a valid primary or prior backup remains available.
  WriteSettingsCopy(FileName,bytes);
  WriteSettingsCopy(FileName+".last-good",bytes);
 }
 static void WriteSettingsCopy(string path,byte[] bytes){
  if(File.Exists(path)&&File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))return;
  var tmp=path+".tmp";
  using(var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){stream.Write(bytes);stream.Flush(true);}
  if(File.Exists(path))File.Replace(tmp,path,null,true);else File.Move(tmp,path);
 }
 public void Save()=>SaveSnapshot(PreviewBaseline??this);
 internal void CommitPreview(){var candidate=Snapshot();SaveSnapshot(candidate);PreviewBaseline=candidate;}
}
sealed class Scene {
 readonly Config cfg;readonly Size size;readonly string? effectiveAdapter;readonly Stopwatch clock=Stopwatch.StartNew();
 sealed class Effect {public long Id,StartMs;public double Start;public Point Source,Exit;public string? Icon;public Color Hue;public bool Eject,Landed;public int Animation,IconSize;public double Arrival=5.5,Duration=5.5;}
 readonly List<Effect> effects=[];long eventId,revision;readonly string session=Guid.NewGuid().ToString("N");string effectStyle="edge";double effectSize=28;int effectRotation;
 public bool SettingsOpen,Hold;public RenderBudget Budget;public double GravityX=.5,GravityY=.5,GravityStrength;
 public Scene(Config c,Size z,string? adapter=null){cfg=c;size=z;effectiveAdapter=adapter;Budget=new(c.Fps,false,false);}
 public PointF Center=>new((float)(size.Width*cfg.CaptureX),(float)(size.Height*cfg.CaptureY));
 public int Radius=>cfg.EffectiveRadius(size.Width);
 public bool Within(Point p)=>Math.Sqrt(Math.Pow(p.X-Center.X,2)+Math.Pow(p.Y-Center.Y,2))<=Radius;
 public bool Playing=>effects.Count>0;
 public static Color IconHue(Bitmap b){
  var w=new double[24];var r=new double[24];var g=new double[24];var bl=new double[24];
  for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){var c=b.GetPixel(x,y);if(c.A<100)continue;float sat=c.GetSaturation(),v=c.GetBrightness();if(sat<.24||v<.10)continue;int k=((int)Math.Round(c.GetHue()/15))%24;double q=sat*sat*c.A;w[k]+=q;r[k]+=q*c.R;g[k]+=q*c.G;bl[k]+=q*c.B;}
  int n=Array.IndexOf(w,w.Max());if(w[n]<500)return Color.White;double m=Math.Max(r[n],Math.Max(g[n],bl[n]));return Color.FromArgb((int)Math.Clamp(255*r[n]/m,0,255),(int)Math.Clamp(255*g[n]/m,0,255),(int)Math.Clamp(255*bl[n]/m,0,255));
 }
 public long Trigger(Bitmap? b,Point from,Point to,bool isEject,int iconSize=40){
  if(effects.Count==0){effectStyle=cfg.Style;effectSize=cfg.Size;effectRotation=cfg.Rotation;}
  string? data=null;if(b!=null){using var ms=new MemoryStream();b.Save(ms,ImageFormat.Png);data="data:image/png;base64,"+Convert.ToBase64String(ms.ToArray());}
  var e=new Effect{Id=++eventId,Start=clock.Elapsed.TotalSeconds,StartMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),Source=from,Exit=to,Eject=isEject,Animation=2,IconSize=iconSize,Icon=data,Hue=cfg.WhiteEffect||b==null?Color.White:IconHue(b)};if(isEject){e.Arrival=7.35;e.Duration=7.80;}effects.Add(e);return e.Id;
 }
 public void SetExit(long id,Point p){var e=effects.Find(x=>x.Id==id);if(e!=null)e.Exit=p;}
 public (double Arrival,double Duration) Timing(long id){var e=effects.First(x=>x.Id==id);return(e.Arrival,e.Duration);}
 public void Land(long id,Point p){var e=effects.Find(x=>x.Id==id);if(e!=null){e.Exit=p;e.Landed=true;}}
 public void Complete(long id)=>effects.RemoveAll(x=>x.Id==id);
 public void Cancel(){Hold=false;effects.Clear();}
 public string StateJson(){bool active=effects.Count>0;var e=effects.FirstOrDefault();var now=clock.Elapsed.TotalSeconds;return JsonSerializer.Serialize(new{size=active?effectSize:cfg.Size,style=active?effectStyle:cfg.Style,rotation=(active?effectStyle:cfg.Style)=="edge"?(active?effectRotation:cfg.Rotation):0,stars=cfg.Stars,orbitStars=cfg.OrbitStars,realisticSpace=cfg.RealisticSpace,spaceDebris=cfg.SpaceDebris,debrisDensity=cfg.DebrisDensity,debrisSize=cfg.DebrisSize,debrisDrift=cfg.DebrisDrift,spaceDust=cfg.SpaceDust,topSpeed=cfg.TopSpeed,edgeSpeed=cfg.EdgeSpeed,topStarSpeed=cfg.TopStarSpeed,edgeStarSpeed=cfg.EdgeStarSpeed,palette=cfg.Palette,temperature=cfg.Temperature,brightness=cfg.Brightness,glow=cfg.Glow,discSpan=cfg.DiscSpan,lightSpeed=cfg.LightSpeed,contrast=cfg.Contrast,saturation=cfg.Saturation,hueShift=cfg.HueShift,starBrightness=cfg.StarBrightness,gpuAdapter=effectiveAdapter??cfg.GpuAdapter,discStyle=cfg.DiscStyle,renderer=cfg.Renderer,gpuQuality=cfg.Quality,dynamicGravity=true,gravityX=GravityX,gravityY=GravityY,gravityStrength=GravityStrength,holeEnabled=cfg.HoleEnabled,renderFps=Budget.Fps,renderPaused=Budget.Paused,batteryRestricted=Budget.BatteryRestricted,x=50,y=50,cx=cfg.CaptureX,cy=cfg.CaptureY,radius=Radius,radiusRatio=Radius/(double)Math.Max(1,size.Height),ring=false,animation=2,devourEnabled=cfg.DevourEnabled,vibration=cfg.Vibration,soundEnabled=cfg.IconSoundEnabled,soundVolume=cfg.IconSoundVolume,active,t=e==null?0:now-e.Start,hold=Hold,eventStartMs=e?.StartMs??0,session,revision=++revision,eventId=e?.Id??0,events=effects.Select(v=>new{eventId=v.Id,eventStartMs=v.StartMs,t=now-v.Start,hue=$"#{v.Hue.R:X2}{v.Hue.G:X2}{v.Hue.B:X2}",icon=v.Icon,iconSize=v.IconSize,sx=v.Source.X/(double)size.Width,sy=v.Source.Y/(double)size.Height,ex=v.Exit.X/(double)size.Width,ey=v.Exit.Y/(double)size.Height,eject=v.Eject,animation=v.Animation,arrival=v.Arrival,duration=v.Duration,landed=v.Landed}).ToArray()});}
}
sealed class Wallpaper:IDisposable {
 public readonly Scene View;public readonly Config Config;public readonly string Device;public readonly Rectangle Bounds,WorkingArea;
 readonly IWallpaperRenderer host;readonly Action<Wallpaper,string,bool> graphicsRecovery;string markerKey="";readonly System.Windows.Forms.Timer tick=new(){Interval=250};bool disposed,wasPlaying;
 public readonly string AdapterKey,ResolvedAdapter;public string ActiveAdapter=>host.ActiveAdapter;public string GpuDetails=>host.GpuDetails;public bool Ready=>host.Ready;public bool Disposed=>disposed;public string RenderStatus=>host.RenderStatus;
 public Task SetDevourHoleHidden(bool hidden)=>host.SetDevourHoleHidden(hidden);
 public Task<string?> TakeDevourRocks()=>host.TakeDevourRocks();
 public Task<string?> TakeDevourDisc()=>host.TakeDevourDisc();
 public Task<string?> TakeDevourMatter()=>host.TakeDevourMatter();
 public Task ReturnDevourRocks(string? state)=>host.ReturnDevourRocks(state);
 public Task UnpinDevourRocks()=>host.UnpinDevourRocks();
 public Wallpaper(Config c,Screen screen,bool primary,Action<string> report,Action<Wallpaper,long> arrival,Action<Wallpaper,string,bool> recover,Func<bool>? canWriteFallback=null){
  graphicsRecovery=recover;Config=c;AdapterKey=c.GpuAdapter;Device=screen.DeviceName;ResolvedAdapter=GraphicsAdapters.Resolve(AdapterKey,Device);Bounds=screen.Bounds;WorkingArea=screen.WorkingArea;
  View=new(c,Bounds.Size,ResolvedAdapter);host=File.Exists(Path.Combine(AppContext.BaseDirectory,"native-renderer-trial.enabled"))?new TrialWallpaperHost(report,id=>arrival(this,id),Device,Bounds,(why,balanced)=>graphicsRecovery(this,why,balanced),ResolvedAdapter,canWriteFallback):new StandaloneHost(report,id=>arrival(this,id),Device,Bounds,(why,balanced)=>graphicsRecovery(this,why,balanced),ResolvedAdapter,canWriteFallback);Publish();
  tick.Tick+=(s,e)=>{bool playing=View.Playing||View.Hold;if(playing||wasPlaying)Publish();wasPlaying=playing;};tick.Start();_=host.StartAsync();
 }
 public Point Local(Point p)=>new(p.X-Bounds.X,p.Y-Bounds.Y);
 public Point Global(PointF p)=>new(Bounds.X+(int)Math.Round(p.X),Bounds.Y+(int)Math.Round(p.Y));
 public void Park(){View.Budget=View.Budget with {Paused=true};Publish();host.Park();}
 public void Resume(){host.Resume();UpdateBudget(false,false);Publish();}
 public void UpdateBudget(bool interaction,bool devour){var b=PerformancePolicy.Calculate(Config,Bounds,interaction||View.Playing,devour);if(View.Budget!=b){View.Budget=b;Publish();}}
 public void SetGravity(Point p,double strength){var l=Local(p);strength=Math.Clamp(strength,0,1);double x=Math.Clamp(l.X/(double)Bounds.Width,0,1),y=Math.Clamp(l.Y/(double)Bounds.Height,0,1);if(Math.Abs(View.GravityStrength-strength)<.025&&(strength==0||Math.Abs(View.GravityX-x)+Math.Abs(View.GravityY-y)<.015))return;View.GravityX=x;View.GravityY=y;View.GravityStrength=strength;Publish();}
 public void Publish(){if(disposed)return;var key=Config.Renderer+":"+Config.Quality;if(markerKey!=key){GpuRecovery.Set(Device,Config.Renderer,Config.Quality);markerKey=key;}var json=View.StateJson();host.Publish(json);}
 public void Dispose(){if(disposed)return;disposed=true;tick.Dispose();host.Dispose();GpuRecovery.Clear(Device);}
}
sealed class RingOverlay:Form {
 [StructLayout(LayoutKind.Sequential)] struct P {public int X,Y;public P(int x,int y){X=x;Y=y;}}
 [StructLayout(LayoutKind.Sequential)] struct B {public byte Op,Flags,Alpha,Format;}
 [StructLayout(LayoutKind.Sequential)] struct BI {public uint Size;public int Width,Height;public ushort Planes,Bits;public uint Compression,ImageSize;public int XP,YP;public uint Used,Important;}
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BI info,uint usage,out IntPtr bits,IntPtr section,uint offset);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref P pos,ref P size,IntPtr src,ref P origin,uint key,ref B blend,uint flags);
 const int Max=1020;readonly Rectangle screen;IntPtr dc,dib,old;Bitmap? bitmap;Graphics? graphics;PointF center;int radius=-1;bool ready;
 public RingOverlay(Rectangle bounds){screen=bounds;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;Bounds=new Rectangle(bounds.X,bounds.Y,1,1);TopMost=true;}
 protected override bool ShowWithoutActivation=>true;
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80000|0x08000000|0x80|0x20;return p;}}
 void EnsureSurface(){if(ready)return;dc=CreateCompatibleDC(IntPtr.Zero);var info=new BI{Size=40,Width=Max,Height=-Max,Planes=1,Bits=32};dib=CreateDIBSection(dc,ref info,0,out var bits,IntPtr.Zero,0);if(dib==IntPtr.Zero||bits==IntPtr.Zero)throw new InvalidOperationException("Could not create capture ring surface.");old=SelectObject(dc,dib);bitmap=new Bitmap(Max,Max,Max*4,PixelFormat.Format32bppPArgb,bits);graphics=Graphics.FromImage(bitmap);graphics.SmoothingMode=SmoothingMode.AntiAlias;ready=true;}
 public void UpdateRing(PointF p,int r){if(center==p&&radius==r&&ready)return;center=p;radius=r;EnsureSurface();var g=graphics!;int d=2*r+12;g.CompositingMode=CompositingMode.SourceCopy;using(var clear=new SolidBrush(Color.Transparent))g.FillRectangle(clear,0,0,d,d);g.CompositingMode=CompositingMode.SourceOver;using(var pen=new Pen(Color.FromArgb(235,211,153),1.7f){DashStyle=DashStyle.Dash,DashCap=DashCap.Round})g.DrawEllipse(pen,6,6,2*r,2*r);g.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);var pt=new P(screen.X+(int)Math.Round(p.X)-r-6,screen.Y+(int)Math.Round(p.Y)-r-6);var sz=new P(d,d);var zero=new P(0,0);var blend=new B{Alpha=255,Format=1};if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref pt,ref sz,dc,ref zero,0,ref blend,2))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
 protected override void Dispose(bool disposing){if(disposing){graphics?.Dispose();bitmap?.Dispose();if(dc!=IntPtr.Zero){SelectObject(dc,old);DeleteObject(dib);DeleteDC(dc);}}base.Dispose(disposing);}
}
sealed class SmoothTrackBar:TrackBar {
 public bool Dragging{get;private set;}
 [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal int PointerStep{get;set;}=1;
 public SmoothTrackBar(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,!SystemInformation.HighContrast);}
 protected override void OnPaint(PaintEventArgs e){if(SystemInformation.HighContrast)base.OnPaint(e);else Theme.DrawSlider(e.Graphics,this);}
 protected override void OnPaintBackground(PaintEventArgs e){if(SystemInformation.HighContrast)base.OnPaintBackground(e);}
 protected override void OnValueChanged(EventArgs e){base.OnValueChanged(e);Invalidate();}
 protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
 protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
 protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
 void Pointer(int x){int left=12,right=Math.Max(left+1,ClientSize.Width-13);int value=Minimum+(int)Math.Round((Maximum-Minimum)*Math.Clamp((x-left)/(double)(right-left),0,1));if(PointerStep>1)value=Math.Clamp(Minimum+(int)Math.Round((value-Minimum)/(double)PointerStep)*PointerStep,Minimum,Maximum);if(Value!=value)Value=value;}
 protected override void WndProc(ref Message m){
  const int Down=0x201,Move=0x200,Up=0x202,CaptureChanged=0x215;
  if(m.Msg is Down or Move or Up){int x=unchecked((short)((long)m.LParam&65535)),y=unchecked((short)((long)m.LParam>>16));var e=new MouseEventArgs(MouseButtons.Left,1,x,y,0);
   if(m.Msg==Down&&Enabled){Focus();Dragging=true;Capture=true;OnMouseDown(e);Pointer(x);return;}
   if(m.Msg==Move&&Dragging){Pointer(x);OnMouseMove(e);return;}
   if(m.Msg==Up&&Dragging){Pointer(x);Dragging=false;OnMouseUp(e);Capture=false;return;}
  }
  if(m.Msg==CaptureChanged)Dragging=false;
  if(!SystemInformation.HighContrast&&m.Msg is 0x317 or 0x318&&m.WParam!=IntPtr.Zero){using var g=Graphics.FromHdc(m.WParam);Theme.DrawSlider(g,this);return;}
  base.WndProc(ref m);if(m.Msg is 0x100 or 0x101 or 0x7 or 0x8)Invalidate();
 }
}
sealed class CenterHandle:Form {
 readonly Action<Point,bool> move;bool follow,drag,lockClick;Point start;public bool Moving=>follow||drag;
 public CenterHandle(Action<Point,bool> callback){SetStyle(ControlStyles.StandardClick|ControlStyles.StandardDoubleClick,true);move=callback;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;TopMost=true;Size=new(22,22);BackColor=Color.Magenta;TransparencyKey=Color.Magenta;DoubleBuffered=true;Cursor=Cursors.SizeAll;using var p=new GraphicsPath();p.AddEllipse(0,0,22,22);Region=new Region(p);}
 protected override bool ShowWithoutActivation=>true;
 protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
 public void Place(Point p){var next=new Point(p.X-Width/2,p.Y-Height/2);if(Location!=next)Location=next;}
 public void Follow(){if(follow)move(Cursor.Position,false);}
 public void Stop(){follow=drag=lockClick=false;Capture=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){if(e.Button!=MouseButtons.Right)return;if(follow){follow=false;lockClick=true;move(Cursor.Position,true);Invalidate();return;}drag=true;start=Cursor.Position;Capture=true;Invalidate();}
 protected override void OnMouseDoubleClick(MouseEventArgs e){base.OnMouseDoubleClick(e);if(e.Button!=MouseButtons.Left)return;drag=false;lockClick=false;Capture=false;follow=!follow;move(Cursor.Position,!follow);Invalidate();}
 protected override void OnMouseMove(MouseEventArgs e){if(drag)move(Cursor.Position,false);}
 protected override void OnMouseUp(MouseEventArgs e){if(e.Button!=MouseButtons.Right)return;if(lockClick){lockClick=false;return;}if(!drag)return;drag=false;Capture=false;var p=Cursor.Position;if(Math.Abs(start.X-p.X)+Math.Abs(start.Y-p.Y)<4){follow=true;move(p,false);}else move(p,true);Invalidate();}
 protected override void OnPaint(PaintEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.None;using var b=new SolidBrush(Moving?Color.FromArgb(244,198,101):Color.FromArgb(32,34,38));using var p=new Pen(Color.FromArgb(242,213,156),2);e.Graphics.FillEllipse(b,2,2,18,18);e.Graphics.DrawEllipse(p,2,2,18,18);using var d=new SolidBrush(Moving?Color.Black:Color.FromArgb(242,213,156));e.Graphics.FillEllipse(d,8,8,6,6);}
}
static class Slots {
 public static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
 // Treat each Shell icon as an occupied cell using Explorer's actual icon spacing.
 public static bool Free(Point p,IEnumerable<Native.DesktopItem> items,string path,Point spacing)=>items.All(i=>Same(i.Path,path)||MainForm.IsParkingPosition(i.Position)||Math.Abs(i.Position.X-p.X)>=spacing.X-5||Math.Abs(i.Position.Y-p.Y)>=spacing.Y-5);
 public static Point ClampSlot(Rectangle area,Point p,Point spacing)=>new(Math.Clamp(p.X,area.Left,Math.Max(area.Left,area.Right-spacing.X)),Math.Clamp(p.Y,area.Top,Math.Max(area.Top,area.Bottom-spacing.Y)));
 public static Point Mirror(Rectangle area,Point origin,Point spacing)=>ClampSlot(area,new(area.Left+area.Right-spacing.X-origin.X,area.Top+area.Bottom-spacing.Y-origin.Y),spacing);
 public static List<Point> Near(Rectangle area,Point desired,Point spacing,List<Native.DesktopItem> items,string path,HashSet<Point>? exclude=null){
  int sx=Math.Max(48,spacing.X),sy=Math.Max(48,spacing.Y);if(!area.Contains(desired))desired=ClampSlot(area,desired,spacing);
  var candidates=new HashSet<Point>();candidates.Add(desired);
  var anchors=items.Where(i=>!Same(i.Path,path)&&area.Contains(i.Position)).OrderBy(i=>Distance(i.Position,desired)).ToList();
  int ax=anchors.Count>0?anchors[0].Position.X:area.Left+12,ay=anchors.Count>0?anchors[0].Position.Y:area.Top+12;
  int mod(int x,int n)=>((x%n)+n)%n;
  int firstX=area.Left+mod(ax-area.Left,sx),firstY=area.Top+mod(ay-area.Top,sy);
  for(int x=firstX;x<=area.Right-48;x+=sx)for(int y=firstY;y<=area.Bottom-64;y+=sy)candidates.Add(ClampSlot(area,new(x,y),spacing));
  return candidates.Where(p=>(exclude==null||!exclude.Contains(p))&&Free(p,items,path,spacing)).OrderBy(p=>Distance(p,desired)).ThenBy(p=>p.X).ThenBy(p=>p.Y).ToList();
 }
 static long Distance(Point a,Point b)=>(long)(a.X-b.X)*(a.X-b.X)+(long)(a.Y-b.Y)*(a.Y-b.Y);
 public static List<Point> Candidates(Rectangle area,Point origin,Point spacing,List<Native.DesktopItem> items,string path,HashSet<Point>? exclude=null)=>Near(area,Mirror(area,origin,spacing),spacing,items,path,exclude);
 public static Point ChooseNear(Point desired,string path,HashSet<Point>? exclude=null){var items=Native.Items();var spacing=Native.Spacing();var area=Screen.PrimaryScreen!.WorkingArea;var candidates=Near(area,desired,spacing,items,path,exclude);if(candidates.Count==0)throw new InvalidOperationException("No free desktop icon slot.");return candidates[0];}
 public static Point Choose(Point origin,string path,HashSet<Point>? exclude=null)=>ChooseNear(Mirror(Screen.PrimaryScreen!.WorkingArea,origin,Native.Spacing()),path,exclude);
 public static Point Place(string path,Point desired,Point intended,Func<List<Native.DesktopItem>>? occupied=null,Func<Point,bool>? allowed=null,Rectangle? destinationArea=null){
  var area=destinationArea??Screen.PrimaryScreen!.WorkingArea;var rejected=new HashSet<Point>();var dest=intended;var spacing=Native.Spacing();List<Native.DesktopItem> Inventory()=>occupied?.Invoke()??Native.Items();Point Next()=>Near(area,desired,spacing,Inventory(),path,rejected).First(p=>allowed==null||allowed(p));
  for(int i=0;i<8;i++){if((allowed!=null&&!allowed(dest))||!Free(dest,Inventory(),path,spacing))dest=Next();if(!Native.Position(path,dest))throw new InvalidOperationException("Explorer refused icon placement.");
   var items=Inventory();var actual=items.FirstOrDefault(x=>Same(x.Path,path));if(actual!=null&&area.Contains(actual.Position)&&Free(actual.Position,items,path,spacing)&&(allowed==null||allowed(actual.Position)))return actual.Position;
   rejected.Add(dest);dest=Next();
  }throw new InvalidOperationException("No verified non-overlapping icon position.");
 }
}
sealed class CaptionCloseButton:Button {
 bool hover,pressed;
 public CaptionCloseButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=pressed=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){pressed=true;Invalidate();}}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
 protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(pressed?Color.FromArgb(188,34,43):hover?Color.FromArgb(232,17,35):BackColor);g.SmoothingMode=SmoothingMode.None;float x=(Width-1)/2f,y=(Height-1)/2f;using var p=new Pen(Color.FromArgb(246,246,246),1f);g.DrawLine(p,x-5,y-5,x+5,y+5);g.DrawLine(p,x+5,y-5,x-5,y+5);}
}
sealed class DockArrowButton:Button {
 public bool PointRight;bool hover,pressed;
 public DockArrowButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=pressed=false;Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){pressed=true;Invalidate();}}
 protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
 protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(pressed?Color.FromArgb(62,65,72):hover?Color.FromArgb(47,50,57):BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;float x=Width/2f,y=Height/2f,d=PointRight?1:-1;using var p=new Pen(Color.FromArgb(232,226,214),1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};g.DrawLine(p,x-6,y,x+6,y);g.DrawLines(p,[new PointF(x+d*1,y-5),new PointF(x+d*6,y),new PointF(x+d*1,y+5)]);}
}
sealed class MainForm:Form {
 [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterHotKey(IntPtr hWnd,int id,uint modifiers,uint key);
 [DllImport("user32.dll",SetLastError=true)]static extern bool UnregisterHotKey(IntPtr hWnd,int id);
 bool escapeRegistered,devourQueued,desktopReady;long devourLastUsed;
 long devourQueueUntil;string? devourTargetDevice;
 DevourHost? devour; WindowCloseAnimation? windowClose;
 DevourMode queuedMode;bool modeEditing;
 readonly Dictionary<DevourMode,DevourBinding> registeredModes=new();
 readonly Dictionary<DevourMode,DevourBinding> priorityModes=new();
 DevourPriorityHook? priorityHook;string modeRegistrationSignature="";long modeRetry,nextModeCheck;
 const int ModeHotkeyBase=0x5360;
 void ClearModeHotkeys(){priorityHook?.Dispose();priorityModes.Clear();foreach(var mode in registeredModes.Keys.ToArray())UnregisterHotKey(Handle,ModeHotkeyBase+(int)mode);registeredModes.Clear();modeRegistrationSignature="";}
 bool InstallPriority(){
  priorityHook??=new(mode=>{try{BeginInvoke((Action)(()=>{if(!closing&&!modeEditing&&EffectsActive&&cfg.DevourEnabled&&priorityModes.ContainsKey(mode))DevourToggle(mode);}));}catch{}});
  return priorityHook.SetBindings(priorityModes);
 }
 bool InstallBindings(Dictionary<DevourMode,DevourBinding> desired,bool strict=false){
  foreach(var p in desired){
   if(RegisterHotKey(Handle,ModeHotkeyBase+(int)p.Key,0x4000|p.Value.Modifier,(uint)p.Value.Key))registeredModes[p.Key]=p.Value;
   else if(p.Key==DevourMode.Shutdown){if(strict){ClearModeHotkeys();return false;}Report("Shutdown shortcut is occupied; choose another shortcut.");}else priorityModes[p.Key]=p.Value;
  }
  if(!InstallPriority()){ClearModeHotkeys();return false;}
  return true;
 }
 void UpdateModeHotkeys(bool force=false){
  if(auditMode||closing||modeEditing||!IsHandleCreated)return;
  long check=Environment.TickCount64;if(!force&&check<nextModeCheck)return;nextModeCheck=check+250;
  bool want=EffectsActive;
  var desired=want?DevourModes.Normalize(cfg.DevourModeBindings):new Dictionary<DevourMode,DevourBinding>();if(!cfg.DevourEnabled)desired.Remove(DevourMode.Classic);
  string signature=string.Join(";",desired.Select(p=>$"{p.Key}:{p.Value.Modifier}:{p.Value.Key}"));
  long now=Environment.TickCount64;
  if(signature==modeRegistrationSignature&&registeredModes.Count+priorityModes.Count==desired.Count)return;
  if(signature==modeRegistrationSignature&&!force&&now-modeRetry<3000)return;
  ClearModeHotkeys();bool ok=InstallBindings(desired);
  if(ok){foreach(var p in registeredModes)Report("Devour "+p.Key+" shortcut ready.");foreach(var p in priorityModes)Report("Devour "+p.Key+" shortcut priority hook ready.");}
  else Report("Devour priority hook unavailable; shortcuts not installed. Retrying.");
  modeRegistrationSignature=signature;modeRetry=now;
 }
 internal bool SaveModeBindings(Dictionary<DevourMode,DevourBinding> next){
  if(DevourModes.Normalize(next).Count!=next.Count)return false;
  var old=cfg.DevourModeBindings;ClearModeHotkeys();
  if(!auditMode&&!InstallBindings(next,true))return false;
  try{cfg.DevourModeBindings=new(next);if(cfg.PreviewBaseline!=null)cfg.PreviewBaseline.DevourModeBindings=new(next);cfg.Save();}
  catch{ClearModeHotkeys();cfg.DevourModeBindings=old;if(cfg.PreviewBaseline!=null)cfg.PreviewBaseline.DevourModeBindings=old;return false;}
  // The edit dialog stays active until it closes; do not intercept its input.
  ClearModeHotkeys();Changed(false);return true;
 }
 void EditModeShortcuts(){
  if(devour?.Busy==true||modeEditing)return;
  devourQueued=false;devourTargetDevice=null;modeEditing=true;ClearModeHotkeys();
  using var dialog=new ModeShortcutDialog(cfg.DevourModeBindings,SaveModeBindings);
  cancelShortcutRecording=()=>dialog.Close();
  try{dialog.ShowDialog(this);}finally{cancelShortcutRecording=null;modeEditing=false;if(!closing&&!updating)UpdateDevourHotkey(true);}
 }
 const int DevourEscapeId=0x5345;
 void DevourChanged(){devourLastUsed=Environment.TickCount64;if(closing)return;foreach(var w in Surfaces())w.UpdateBudget(false,devour?.Busy==true);UpdateDevourHotkey(true);UpdateOverlay();if(devour?.Busy!=true){Reset();wasDown=(Native.GetAsyncKeyState(1)&0x8000)!=0;nextSnapshot=0;}}
 Wallpaper? DevourTarget(){
  if(devourQueued&&devourTargetDevice!=null)return Surfaces().FirstOrDefault(w=>w.Device==devourTargetDevice);
  var fg=Native.GetForegroundWindow();return (fg!=IntPtr.Zero?Surfaces().FirstOrDefault(w=>w.Device==Screen.FromHandle(fg).DeviceName):null)??SurfaceAt(Cursor.Position)??wallpaper;
 }
  bool queryingSession;
 void StartShutdownDevour(bool servicing=false){
  if(!EffectsActive||auditMode||!cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))return;
  if(devour?.Busy==true){if(devour.ActiveMode==DevourMode.Shutdown)devour.RequestRestore();return;}
  if(devourQueued&&!servicing){devourQueued=false;devourTargetDevice=null;Report("Queued Devour cancelled.");return;}if(!desktopReady||studioWindow!=null||recordingShortcut||captures.Count!=0||Surfaces().Any(w=>w.View.Playing)||recycleLayer.Dragging){
   Report("Shutdown Devour unavailable: finish current interactions or wait for the renderer.");return;
  }
  var current=DevourTarget();if(current==null||!current.Ready||!current.Config.HoleEnabled){Report("Shutdown Devour requires a ready black hole.");return;}
  EnsureDevour();
  if(devour?.Ready!=true){if(!devourQueued){queuedMode=DevourMode.Shutdown;devourTargetDevice=current.Device;devourQueued=true;devourQueueUntil=Environment.TickCount64+15000;Report("Shutdown Devour preparing; repeat shortcut to cancel.");}return;}
  devourQueued=false;devourTargetDevice=null;
  // The deliberately assigned shutdown shortcut is the explicit user action.
  // Escape or the same shortcut cancels until the final black frame.
  devour.Begin(current.Config,current.SetDevourHoleHidden,current.Bounds,cfg.DevourSpeed,cfg.DevourBlast,current.TakeDevourRocks,current.ReturnDevourRocks,current.UnpinDevourRocks,current.TakeDevourDisc,current.TakeDevourMatter,ShutdownIntent.ConfirmedPowerOff,cfg.ShutdownDevourSeconds,()=>{cfg.Save();ShutdownDevour.RequestPowerOff();Report("Windows graceful shutdown requested.");});
 }
 void DevourToggle(DevourMode requested,bool servicing=false){
  if(requested==DevourMode.Shutdown){StartShutdownDevour(servicing);return;}
  if(requested!=DevourMode.Classic)return;
  if(devour?.Busy==true){if(devour.ActiveMode!=requested){Report("Finish the current Devour behavior before starting another.");return;}if(devour.Phase=="restore"){Report("Devour restoration in progress; press again after it finishes.");return;}devour.RequestRestore();return;}
  if(recordingShortcut)return;
  if(devourQueued&&!servicing){devourQueued=false;devourTargetDevice=null;Report("Queued Devour cancelled.");return;}
  if(!cfg.DevourEnabled||wallpaper==null){devourQueued=false;Report("Devour is disabled or wallpaper inactive.");return;}
  var current=DevourTarget();
  if(current==null||!current.Config.HoleEnabled){devourQueued=false;devourTargetDevice=null;Report("Devour unavailable on a display without an active black hole.");return;}
  EnsureDevour();if(!desktopReady||!current.Ready||devour?.Ready!=true||captures.Count>0||Surfaces().Any(w=>w.View.Playing)||recycleLayer.Dragging){
   if(!devourQueued){queuedMode=requested;devourTargetDevice=current.Device;devourQueued=true;devourQueueUntil=Environment.TickCount64+15000;Report("Devour request retained for "+current.Device+" until renderer and capture are ready.");}return;
  }
  devourQueued=false;devourTargetDevice=null;
  devour.Begin(current.Config,current.SetDevourHoleHidden,current.Bounds,cfg.DevourSpeed,cfg.DevourBlast,current.TakeDevourRocks,current.ReturnDevourRocks,current.UnpinDevourRocks,current.TakeDevourDisc,current.TakeDevourMatter);
 }
 void ServiceDevourRequest(){
  if(!devourQueued)return;
  if(!EffectsActive||(queuedMode==DevourMode.Classic&&!cfg.DevourEnabled)||(queuedMode==DevourMode.Shutdown&&!cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))||Environment.TickCount64>=devourQueueUntil||DevourTarget()==null){devourQueued=false;devourTargetDevice=null;Report("Devour pending request expired or disabled.");return;}
  if(recordingShortcut||recycleLayer.Dragging)return;EnsureDevour();
  if(desktopReady&&DevourTarget()?.Ready==true&&devour?.Ready==true&&captures.Count==0&&!Surfaces().Any(w=>w.View.Playing))DevourToggle(queuedMode,true);
 }
 bool recordingShortcut=>modeEditing;Action? cancelShortcutRecording;
 void UpdateDevourHotkey(bool force=false){
  if(closing||!IsHandleCreated)return;bool busy=devour?.Busy==true;
  UpdateModeHotkeys(force);bool escapeWant=busy&&devour!.OwnsForeground;if(escapeWant&&!escapeRegistered)escapeRegistered=RegisterHotKey(Handle,DevourEscapeId,0x4000,0x1B);else if(!escapeWant&&escapeRegistered){UnregisterHotKey(Handle,DevourEscapeId);escapeRegistered=false;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x11){
   queryingSession=true;try{base.WndProc(ref m);}finally{queryingSession=false;}
   return;
  }
  if(m.Msg==0x16){
   if(m.WParam==IntPtr.Zero){}
   else{try{FinishClosing(CloseReason.WindowsShutDown);}catch(Exception ex){Report("Shutdown cleanup: "+ex.Message);}}
   base.WndProc(ref m);return;
  }
  if(m.Msg==Program.SetupCloseMessage&&Program.SetupCloseMessage!=0){
   RequestUpdateShutdown();return;
  }
  if(m.Msg==0x0312){if(recordingShortcut||modeEditing)return;int id=m.WParam.ToInt32();if(id>=ModeHotkeyBase&&id<ModeHotkeyBase+5&&registeredModes.ContainsKey((DevourMode)(id-ModeHotkeyBase))){DevourToggle((DevourMode)(id-ModeHotkeyBase));return;}if(id==DevourEscapeId){if(devour?.OwnsForeground==true)devour.RequestRestore();return;}}base.WndProc(ref m);
 }
 void RequestUpdateShutdown(){
  if(closing||updating)return;updating=true;cancelShortcutRecording?.Invoke();studioWindow?.Close();
  BeginInvoke((Action)(()=>{
   if(closing)return;
   try{
    Report("Installer requested graceful update shutdown.");ClearModeHotkeys();poll.Stop();save.Stop();devourQueued=false;
    recycleLayer.Hide();if(devour?.Busy==true)devour.End("Devour ended for update.");
    AbortCapture();Recover();if(File.Exists(Journal)||File.Exists(Path.Combine(Program.DataRoot,"devour-mute-lease.json"))||File.Exists(Path.Combine(Program.DataRoot,"recycle-widget-lease.json")))throw new IOException("Desktop or audio recovery journal remains.");
    cfg.Save();
    // All recoverable state is now on disk; a bounded exit protects setup if WebView2 disposal stalls.
    var guard=new Thread(()=>{Thread.Sleep(12000);if(!File.Exists(Journal))Environment.Exit(0);}){IsBackground=true,Name="Singularity update exit guard"};guard.Start();
    Close();
   }catch(Exception ex){Report("Update shutdown blocked: "+ex.Message);if(!closing){updating=false;poll.Start();}}
  }));
 }
 readonly Config cfg;Rectangle screen=Screen.PrimaryScreen!.Bounds;readonly Dictionary<string,Wallpaper> secondary=new(StringComparer.OrdinalIgnoreCase);Wallpaper? gestureWallpaper;long nextPerformance,nextDisplayCheck,nextGravity,nextRecovery;Action? updateDock,refreshPrimaryControls,collapseSettings;string lastTopology="";StudioForm? studioWindow;string studioTopology="";Config? studioRuntime;bool studioApplying;
 readonly System.Windows.Forms.Timer poll=new(){Interval=16},save=new(){Interval=300}; bool settingsDirty,secondaryAudioDirty;double lastSliderChange=-100;bool sliderDragging;readonly List<SmoothTrackBar> sliders=[];readonly DesktopMouseTrace mouseTrace=new();readonly RecycleArtworkLayer recycleLayer=new();long nextRecycleSync;bool updating;
 readonly NotifyIcon tray;readonly CheckBox armed;readonly RoundedChoices mode;
 readonly Button activation;readonly RichTextBox logBox;RingOverlay overlay;readonly CenterHandle dot;readonly RadiusHandle radiusHandle;Action? refreshRadiusControl;readonly UpdateController updater;
 bool deactivating;int activationGeneration;bool EffectsActive=>wallpaper!=null&&!deactivating&&!closing&&!updating;Action? cancelBinTimer;readonly Stopwatch watch=Stopwatch.StartNew();readonly string log=Path.Combine(Program.DataRoot,"activity.log");
 Wallpaper? wallpaper;bool wasDown,startedOnDesktop,cancelled,closing,gestureConsumed;Point origin,lastPoint;bool originHit,dragDistanceReached;Native.DesktopItem? sourceAtDown;CaptureMode action;bool overlayVisible;double nextSelect;Point? firstEntry;List<Native.DesktopItem> iconPositions=[];Point currentSpacing=new(90,90);double nextSnapshot,nextClearance;
 readonly List<Native.DesktopItem> candidates=[];
 sealed class CaptureJob {public required string Path,Name;public required Wallpaper Surface;public FileIdentity? Identity;public Point Original,Desired,Target,Parking,IconOffset;public Rectangle Footprint;public int ChainCount;public bool Automatic,EscapeLoop;public CaptureMode Action;public double ParkDue,Started,Due,Arrival;public bool Parked,Retargeted,RecoverOnly,Landed,ArrivalReported,AwaitDragEnd,ConsentRevoked;public long EffectId;}
 readonly List<CaptureJob> captures=[];readonly CaptureLoopGuard captureLoops=new();
 internal sealed record ParkRecord(string Path,int X,int Y,int ParkX=-5000,int ParkY=-5000);
 static string Journal=>Path.Combine(Program.DataRoot,"parked-icon.json");
 static bool IsParked(string path,Point p)=>Native.Items().Any(i=>Slots.Same(i.Path,path)&&i.Position==p);
 internal static bool IsParkingPosition(Point p)=>p.X<=-4000&&p.Y<=-4000&&!SystemInformation.VirtualScreen.Contains(p);
 static Point ParkingPoint(int slot){var area=SystemInformation.VirtualScreen;return new(Math.Min(-5000,area.Left-5000)-slot*128,Math.Min(-5000,area.Top-5000));}
 static bool IsParked(string path)=>Native.Items().Any(i=>Slots.Same(i.Path,path)&&IsParkingPosition(i.Position));
 bool rebindingDefaults;readonly bool auditMode,startupMode;bool preserveFallback,startupVisibilityReleased;protected override void SetVisibleCore(bool value){if(value&&startupMode&&!startupVisibilityReleased){if(!IsHandleCreated)CreateHandle();return;}base.SetVisibleCore(value);}protected override bool ShowWithoutActivation=>auditMode||startupMode;
 public MainForm(bool startup=false,bool audit=false,Config? initial=null){cfg=initial??Config.Load();auditMode=audit;startupMode=startup;
  Text="Singularity | Desktop Settings";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=false;BackColor=Color.FromArgb(18,20,24);ForeColor=Color.White;Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.Manual;var area=Screen.PrimaryScreen!.WorkingArea;Bounds=new Rectangle(cfg.DockLeft?area.Left:area.Right-320,area.Top,320,area.Height);
  overlay=new(screen);dot=new(MoveCenter);radiusHandle=new(ResizeRadius);
  var side=new DarkFlowPanel{Dock=DockStyle.Fill,Padding=new Padding(14),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Color.FromArgb(26,29,35)};Controls.Add(side);
  var header=new Panel{Dock=DockStyle.Top,Height=60,BackColor=side.BackColor};
  var title=new Label{Text="SINGULARITY",Font=new Font("Segoe UI Semibold",15),AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,Bounds=new Rectangle(54,10,178,25),ForeColor=Theme.Text};
  var subtitle=new Label{Text="INTERACTIVE DESKTOP",Font=new Font("Segoe UI",8),AutoSize=false,Bounds=new Rectangle(55,37,190,17),ForeColor=Theme.Muted};header.Controls.Add(subtitle);
  var logo=new PictureBox{Bounds=new Rectangle(9,8,42,44),SizeMode=PictureBoxSizeMode.Zoom};var iconPath=Path.Combine(AppContext.BaseDirectory,"WebWallpaper","app-icon.png");if(File.Exists(iconPath)){using var img=Image.FromFile(iconPath);logo.Image=new Bitmap(img);}header.Controls.Add(logo);header.Controls.Add(title);
  var cross=new CaptionCloseButton{Location=new Point(0,0),Anchor=AnchorStyles.Top|AnchorStyles.Left,Size=new Size(46,32),BackColor=header.BackColor,AccessibleName="Close settings",TabStop=false};cross.Click+=(s,e)=>Hide();header.Controls.Add(cross);cross.BringToFront();
  var dockButton=new DockArrowButton{Size=new Size(36,32),BackColor=header.BackColor,TabStop=false};header.Controls.Add(dockButton);dockButton.BringToFront();
  void UpdateDock(){var a=Screen.PrimaryScreen!.WorkingArea;Bounds=new Rectangle(auditMode?-4000:cfg.DockLeft?a.Left:a.Right-320,auditMode?-4000:a.Top,320,a.Height);dockButton.PointRight=cfg.DockLeft;dockButton.AccessibleName=cfg.DockLeft?"Dock sidebar right":"Dock sidebar left";dockButton.Invalidate();}
  updateDock=UpdateDock;dockButton.Click+=(s,e)=>{cfg.DockLeft=!cfg.DockLeft;UpdateDock();save.Stop();save.Start();};
  Controls.Remove(side);var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty,Padding=Padding.Empty};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,60));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,108));header.Dock=DockStyle.Fill;header.Margin=Padding.Empty;side.Margin=Padding.Empty;layout.Controls.Add(header,0,0);layout.Controls.Add(side,0,1);Controls.Add(layout);void PositionCaptionButtons(){cross.Location=new Point(header.ClientSize.Width-cross.Width,0);dockButton.Location=new Point(cross.Left-dockButton.Width,0);}header.SizeChanged+=(s,e)=>PositionCaptionButtons();PositionCaptionButtons();UpdateDock();
  Label LabelFor(string t)=>new(){Text=t,AutoSize=false,Width=275,Height=34,Font=new Font("Segoe UI Semibold",10),ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  Button ButtonFor(string t,Action f){var b=new DarkButton{Name=t=="Auto Align"?"AutoAlign":t=="Reset to defaults"?"ResetDefaults":"",Text=t,Width=275,Height=33,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(43,47,55),ForeColor=Color.White,Margin=new Padding(0,5,0,0)};b.Click+=(s,e)=>{try{f();}catch(Exception ex){Report(ex.Message);}};return b;}
  void WireSlider(TrackBar b){if(b is SmoothTrackBar smooth)sliders.Add(smooth);b.MouseDown+=(s,e)=>{sliderDragging=true;lastSliderChange=watch.Elapsed.TotalSeconds;};b.MouseUp+=(s,e)=>{sliderDragging=false;lastSliderChange=watch.Elapsed.TotalSeconds;nextClearance=lastSliderChange+.22;};b.MouseCaptureChanged+=(s,e)=>{if(!b.Capture)sliderDragging=false;};}
  var sliderLabels=new Dictionary<TrackBar,Label>();
  TrackBar Slider(string name,int min,int max,int val,Action<int> set,string suffix="",bool affectsWallpaper=true){var label=LabelFor(name+"  "+val+suffix);label.AutoSize=false;label.Size=new Size(275,23);label.Margin=new Padding(0,9,0,2);var bar=new SmoothTrackBar{AccessibleName=name,Minimum=min,Maximum=max,Value=Math.Clamp(val,min,max),TickStyle=TickStyle.None,Width=275,Height=29,Margin=new Padding(0,0,0,5)};WireSlider(bar);bar.ValueChanged+=(s,e)=>{lastSliderChange=watch.Elapsed.TotalSeconds;set(bar.Value);label.Text=name+"  "+bar.Value+suffix;Changed(affectsWallpaper);};side.Controls.Add(label);side.Controls.Add(bar);sliderLabels.Add(bar,label);return bar;}
  side.Controls.Add(LabelFor("Black hole view"));var style=new ViewTiles();style.SelectedIndex=cfg.Style=="top"?1:0;side.Controls.Add(style);
  var radiusLabel=LabelFor("Effect radius");radiusLabel.AutoSize=false;radiusLabel.Size=new Size(275,23);var radiusBar=new SmoothTrackBar{AccessibleName="Effect radius",Minimum=35,Maximum=500,TickStyle=TickStyle.None,Width=275,Height=29};
  bool refresh=false;void RefreshRadius(){refresh=true;var r=cfg.EffectiveRadius(screen.Width);if(radiusBar.Value!=r)radiusBar.Value=r;radiusBar.Enabled=true;var label="Effect radius  "+r+" px";if(radiusLabel.Text!=label)radiusLabel.Text=label;refresh=false;}
  refreshRadiusControl=RefreshRadius;var zoomBar=Slider("Black hole size",100,250,cfg.Zoom,v=>{cfg.Zoom=v;},"%");
  var rotationGroup=new Panel{Width=275,Height=56,Margin=new Padding(0,4,0,0),Visible=cfg.Style=="edge"};
  var rotationLabel=LabelFor("Edge rotation  "+cfg.Rotation+" degrees");rotationLabel.AutoSize=false;rotationLabel.Size=new Size(275,23);rotationLabel.Location=new Point(0,0);rotationGroup.Controls.Add(rotationLabel);
  var rotationBar=new SmoothTrackBar{AccessibleName="Edge rotation",Minimum=0,Maximum=360,Value=cfg.Rotation,TickStyle=TickStyle.None,Width=275,Height=29,Location=new Point(0,23),SmallChange=1,LargeChange=15};
  WireSlider(rotationBar);rotationBar.ValueChanged+=(s,e)=>{lastSliderChange=watch.Elapsed.TotalSeconds;cfg.Rotation=rotationBar.Value;rotationLabel.Text="Edge rotation  "+cfg.Rotation+" degrees";Changed();};rotationGroup.Controls.Add(rotationBar);side.Controls.Add(rotationGroup);
  var starsBar=Slider("Star count",0,10000,cfg.Stars,v=>cfg.Stars=v);
  var orbitCheck=new PremiumSwitch{Text="Animate stars",Checked=cfg.OrbitStars,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211)};orbitCheck.CheckedChanged+=(s,e)=>{cfg.OrbitStars=orbitCheck.Checked;Changed();};side.Controls.Add(orbitCheck);
  var realisticCheck=new PremiumSwitch{Text="Nebula",Checked=cfg.RealisticSpace,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211)};
  var debrisCheck=new PremiumSwitch{Text="Debris",Checked=cfg.SpaceDebris,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211)};
  realisticCheck.CheckedChanged+=(s,e)=>{if(rebindingDefaults)return;cfg.RealisticSpace=realisticCheck.Checked;Changed();};
  debrisCheck.CheckedChanged+=(s,e)=>{if(rebindingDefaults)return;cfg.SpaceDebris=debrisCheck.Checked;Changed();};
  side.Controls.Add(realisticCheck);side.Controls.Add(debrisCheck);
  var topStarSpeedBar=Slider("Top view star speed",0,300,cfg.TopStarSpeed,v=>cfg.TopStarSpeed=v,"%");
  var edgeStarSpeedBar=Slider("Edge view star speed",0,300,cfg.EdgeStarSpeed,v=>cfg.EdgeStarSpeed=v,"%");
  var topSpeedBar=Slider("Top view disc speed",25,200,cfg.TopSpeed,v=>cfg.TopSpeed=v,"%");
  var edgeSpeedBar=Slider("Edge view light-bending speed",25,200,cfg.EdgeSpeed,v=>cfg.EdgeSpeed=v,"%");
  Action<int>? openStudio=null;var visualStudio=ButtonFor("Visual customization",()=>openStudio?.Invoke(0));side.Controls.Add(visualStudio);
  side.Controls.Add(ButtonFor("Auto Align",()=>{dot.Stop();cfg.Align();RefreshRadius();Changed();cfg.Save();Report("Capture centered at 50% / 50%; radius unchanged: "+cfg.Radius+" px.");}));
  WireSlider(radiusBar);radiusBar.ValueChanged+=(s,e)=>{if(refresh)return;lastSliderChange=watch.Elapsed.TotalSeconds;cfg.Radius=radiusBar.Value;radiusLabel.Text="Effect radius  "+cfg.Radius+" px";Changed();};

  var note=new Panel{Width=275,Height=66,BackColor=Color.FromArgb(38,36,32),Margin=new Padding(0,7,0,3)};
  note.Paint+=(s,e)=>{using var br=new SolidBrush(Color.FromArgb(214,178,111));e.Graphics.FillRectangle(br,0,0,3,note.Height);};
  note.Controls.Add(new Label{Text="MOVE THE EFFECT CIRCLE",Bounds=new Rectangle(10,5,258,17),ForeColor=Color.FromArgb(242,208,146),Font=new Font("Segoe UI Semibold",8.5f)});
  note.Controls.Add(new Label{Text="Right-click or double-click the center dot to move. Repeat either action to lock.",Bounds=new Rectangle(10,23,258,40),ForeColor=Color.FromArgb(233,223,204),Font=new Font("Segoe UI",9)});
  side.Controls.Add(note);
  side.Controls.Add(radiusLabel);side.Controls.Add(radiusBar);RefreshRadius();
  side.Controls.Add(LabelFor("Effect color"));var effectColor=new RoundedChoices(["White","Icon-based color"]){Width=275,AccessibleName="Effect color"};effectColor.SelectedIndex=cfg.WhiteEffect?0:1;effectColor.SelectedIndexChanged+=(s,e)=>{cfg.WhiteEffect=effectColor.SelectedIndex==0;Changed();};side.Controls.Add(effectColor);
  void UpdateViewControls(){side.SuspendLayout();bool top=cfg.Style=="top";rotationGroup.Visible=!top;topSpeedBar.Visible=sliderLabels[topSpeedBar].Visible=top;edgeSpeedBar.Visible=sliderLabels[edgeSpeedBar].Visible=!top;topStarSpeedBar.Visible=sliderLabels[topStarSpeedBar].Visible=top;edgeStarSpeedBar.Visible=sliderLabels[edgeStarSpeedBar].Visible=!top;side.ResumeLayout(true);}
  UpdateViewControls();
  void RefreshAppearanceControls(){
    var prior=rebindingDefaults;rebindingDefaults=true;try{
     style.SelectedIndex=cfg.Style=="top"?1:0;zoomBar.Value=cfg.Zoom;rotationBar.Value=cfg.Rotation;starsBar.Value=cfg.Stars;orbitCheck.Checked=cfg.OrbitStars;realisticCheck.Checked=cfg.RealisticSpace;debrisCheck.Checked=cfg.SpaceDebris;
     UpdateViewControls();RefreshRadius();
    }finally{rebindingDefaults=prior;}
   }
   style.SelectedIndexChanged+=(s,e)=>{
    if(rebindingDefaults)return;var next=style.SelectedIndex==1?"top":"edge";if(next==cfg.Style)return;
    if(devour?.Busy==true||captures.Count!=0||Surfaces().Any(w=>w.View.Playing||w.View.Hold)){
     RefreshAppearanceControls();Report("Finish the current animation before switching views.");return;
    }
    Reset();if(cfg.PreviewBaseline!=null&&studioWindow!=null){ViewAppearance.Switch(cfg.PreviewBaseline,next);if(studioRuntime!=null)ViewAppearance.Switch(studioRuntime,next);studioWindow.SwitchSidebarView(next);}
    ViewAppearance.Switch(cfg,next);RefreshAppearanceControls();Changed();cfg.Save();
   };
  var vibrationButton=new PremiumSwitch{Text="Black hole vibration",Checked=cfg.Vibration,AccessibleName="Toggle black hole vibration",Width=275,Height=34,Margin=new Padding(0,4,0,3)};
  void UpdateVibration(){vibrationButton.Checked=cfg.Vibration;}
  vibrationButton.CheckedChanged+=(s,e)=>{cfg.Vibration=vibrationButton.Checked;Changed();};side.Controls.Add(vibrationButton);
  armed=new PremiumSwitch{Text="Enable icon capture",Checked=cfg.CaptureEnabled,AutoSize=false,Width=275,Height=34,Font=new Font("Segoe UI Semibold",10),ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  side.Controls.Add(armed);
  mode=new RoundedChoices(["Visual only","Eject opposite","Recycle Bin","Random"],["Visual only","Eject opposite","Send to Recycle Bin","Random"]){Width=275,AccessibleName="Capture action"};mode.SelectedIndex=(int)cfg.Mode;mode.Enabled=armed.Checked;side.Controls.Add(mode);
  bool captureModeRebind=false;
  mode.SelectedIndexChanged+=(s,e)=>{
   if(captureModeRebind||mode.SelectedIndex<0)return;var next=(CaptureMode)mode.SelectedIndex;
   if(!rebindingDefaults&&!auditMode&&next==CaptureMode.Recycle&&cfg.Mode!=next&&!Theme.Confirm(this,"Enable Recycle Bin capture?","Dragging eligible files into the black hole will move them to the Windows Recycle Bin. Continue?")){captureModeRebind=true;mode.SelectedIndex=(int)cfg.Mode;captureModeRebind=false;return;}
   if(next!=CaptureMode.Recycle)RevokeRecycleJobs();cfg.Mode=next;Reset();wasDown=false;nextSnapshot=0;Changed();cfg.Save();Report("Capture mode: "+cfg.Mode);
  };
  armed.CheckedChanged+=(s,e)=>{if(!armed.Checked)RevokeRecycleJobs();cfg.CaptureEnabled=armed.Checked;mode.Enabled=armed.Checked;Changed();Report(armed.Checked?"Capture enabled.":"Capture disabled.");};
  var soundCheck=new PremiumSwitch{Text="Devour sound effects",Checked=cfg.SoundEnabled,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  soundCheck.CheckedChanged+=(s,e)=>{cfg.SoundEnabled=soundCheck.Checked;devour?.ConfigureAudio(cfg);Changed();};side.Controls.Add(soundCheck);
  var soundVolume=Slider("Devour volume",0,100,cfg.SoundVolume,v=>{cfg.SoundVolume=v;devour?.ConfigureAudio(cfg);},"%",false);
  side.Controls.Add(LabelFor("Restoration explosion"));
  var blastChoice=new RoundedChoices(["Sound 1","Sound 2"],["Explosion FX","Large Realistic Explosion 08"]){Width=275,AccessibleName="Restoration explosion sound"};
  blastChoice.SelectedIndex=cfg.DevourBlast==2?1:0;
  blastChoice.SelectedIndexChanged+=(s,e)=>{cfg.DevourBlast=blastChoice.SelectedIndex==1?2:1;Changed();};
  side.Controls.Add(blastChoice);soundVolume.Enabled=blastChoice.Enabled=soundCheck.Checked;soundCheck.CheckedChanged+=(s,e)=>soundVolume.Enabled=blastChoice.Enabled=soundCheck.Checked;
  var iconSoundCheck=new PremiumSwitch{Text="Icon interaction sounds",Checked=cfg.IconSoundEnabled,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  iconSoundCheck.CheckedChanged+=(s,e)=>{cfg.IconSoundEnabled=iconSoundCheck.Checked;SyncIconAudio();Changed();};side.Controls.Add(iconSoundCheck);
  var iconSoundVolume=Slider("Icon interaction volume",0,100,cfg.IconSoundVolume,v=>{cfg.IconSoundVolume=v;SyncIconAudio();},"%");iconSoundVolume.Enabled=iconSoundCheck.Checked;iconSoundCheck.CheckedChanged+=(s,e)=>iconSoundVolume.Enabled=iconSoundCheck.Checked;
  var windowSoundCheck=new PremiumSwitch{Text="Window closing sound",AccessibleName="Window closing sound",Checked=cfg.WindowCloseSoundEnabled,AutoSize=false,Width=275,Height=36,Margin=new Padding(0,7,0,3)};
  side.Controls.Add(windowSoundCheck);
  var windowSoundVolume=Slider("Window closing volume",0,100,cfg.WindowCloseSoundVolume,v=>{cfg.WindowCloseSoundVolume=v;windowClose?.ConfigureAudio(cfg.WindowCloseSoundEnabled,v);},"%",false);
  windowSoundVolume.Enabled=cfg.WindowCloseSoundEnabled;
  windowSoundCheck.CheckedChanged+=(s,e)=>{cfg.WindowCloseSoundEnabled=windowSoundCheck.Checked;windowSoundVolume.Enabled=cfg.WindowCloseSoundEnabled;windowClose?.ConfigureAudio(cfg.WindowCloseSoundEnabled,cfg.WindowCloseSoundVolume);Changed();};
  var devourPanel=new Panel{Width=275,Height=126,BackColor=Color.FromArgb(38,41,48),Visible=true,Margin=new Padding(0,3,0,3)};
  var devourCheck=new PremiumSwitch{Text="Enable Devour",Checked=cfg.DevourEnabled,AutoSize=false,Width=255,Height=28,Location=new Point(10,3),ForeColor=Color.FromArgb(226,222,211),AccessibleName="Enable Devour shortcut"};
  devourPanel.Controls.Add(devourCheck);
  devourPanel.Height=36;side.Controls.Add(devourPanel);
  var shortcutModes=ButtonFor("Behavior shortcuts",EditModeShortcuts);side.Controls.Add(shortcutModes);
  devourCheck.CheckedChanged+=(s,e)=>{cfg.DevourEnabled=devourCheck.Checked;UpdateDevourHotkey(true);Changed();};
  var devourSpeed=Slider("Classic animation speed",50,200,cfg.DevourSpeed,v=>cfg.DevourSpeed=Config.NormalizeDevourSpeed(v),"%",false);((SmoothTrackBar)devourSpeed).PointerStep=25;
  devourSpeed.SmallChange=25;devourSpeed.LargeChange=25;devourSpeed.AccessibleName="Devour animation speed";
  devourSpeed.ValueChanged+=(s,e)=>{int normalized=Config.NormalizeDevourSpeed(devourSpeed.Value);if(devourSpeed.Value!=normalized)devourSpeed.Value=normalized;};
  var behaviorLabel=LabelFor("Devour behavior");side.Controls.Add(behaviorLabel);
  var behavior=new DevourBehaviorGuide(){Width=275};side.Controls.Add(behavior);
  int behaviorAt=side.Controls.GetChildIndex(sliderLabels[devourSpeed]);side.Controls.SetChildIndex(behaviorLabel,behaviorAt);side.Controls.SetChildIndex(behavior,behaviorAt+1);

  var shutdownDuration=Slider("Shutdown absorption duration",4,15,cfg.ShutdownDevourSeconds,v=>cfg.ShutdownDevourSeconds=v," sec",false);
  void RefreshDevourMode(){shortcutModes.Enabled=true;devourSpeed.Enabled=cfg.DevourEnabled;behavior.Enabled=true;shutdownDuration.Enabled=true;}
  devourCheck.CheckedChanged+=(s,e)=>{if(!cfg.DevourEnabled){devourQueued=false;if(devour?.Busy==true&&devour.ActiveMode==DevourMode.Classic)devour.End("Classic Devour disabled.");if(!cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown)){var previous=devour;devour=null;previous?.Dispose();}}RefreshDevourMode();};RefreshDevourMode();
  var windowCloseCheck=new PremiumSwitch{Text="Black hole window closing",AccessibleName="Black hole window closing",Checked=cfg.WindowCloseEnabled,AutoSize=false,Width=275,Height=36,Margin=new Padding(0,7,0,3)};
  side.Controls.Add(windowCloseCheck);
  var windowCloseSpeed=Slider("Normal window speed",1,200,cfg.WindowCloseSpeed,v=>{cfg.WindowCloseSpeed=v;cfg.WindowCloseCurveVersion=1;},"%",false);
  windowCloseSpeed.Enabled=cfg.WindowCloseEnabled;
  var maximizedCloseSpeed=Slider("Maximized Devour speed",35,200,Math.Clamp(cfg.MaximizedCloseSpeed,35,200),v=>cfg.MaximizedCloseSpeed=v,"%",false);
  maximizedCloseSpeed.Enabled=cfg.WindowCloseEnabled;
  bool windowCloseSync=false;
  void ApplyWindowClose(bool requested,CloseFrameStore? prepared=null){
   if(windowCloseSync||windowClose==null){prepared?.Dispose();return;}windowCloseSync=true;
   try{
    bool active=windowClose.SetEnabled(EffectsActive&&requested,prepared);if(!EffectsActive)active=requested;
    cfg.WindowCloseEnabled=active;windowCloseCheck.Checked=active;windowCloseCheck.Invalidate();
    windowCloseSpeed.Enabled=active;maximizedCloseSpeed.Enabled=active;
    if(requested&&!active)Report("Window closing animation could not start; check the activity log.");
    else Report(active?"Black hole window closing enabled.":"Black hole window closing disabled.");
    Changed();
   }finally{windowCloseSync=false;}
  }
  windowCloseCheck.CheckedChanged+=(s,e)=>ApplyWindowClose(windowCloseCheck.Checked);
  var binCheck=new PremiumSwitch{Text="Black hole Recycle Bin icon",Checked=cfg.BlackHoleRecycleIcon,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  var startupCheck=new PremiumSwitch{Text="Startup permission",Checked=cfg.StartAtSignIn,AutoSize=false,Width=275,Height=34,ForeColor=Color.FromArgb(226,222,211),Margin=new Padding(0,7,0,3)};
  bool integrationRefresh=false;
  binCheck.CheckedChanged+=(s,e)=>{if(integrationRefresh)return;
  if(binCheck.Checked&&!auditMode&&!Theme.Confirm(this,"Customize the Windows Recycle Bin?","Singularity will replace the Recycle Bin artwork and may temporarily hide its native desktop icon while the transparent widget is active. You can disable this at any time.")){integrationRefresh=true;binCheck.Checked=false;integrationRefresh=false;return;}
  try{if(!auditMode)DesktopIntegration.SetRecycle(EffectsActive&&binCheck.Checked,cfg.RecycleArtworkSize,cfg.RecycleArtworkOffset,cfg.RecycleArtworkRotation);cfg.BlackHoleRecycleIcon=binCheck.Checked;if(!binCheck.Checked)recycleLayer.Hide();nextRecycleSync=0;Changed();Report(cfg.BlackHoleRecycleIcon?"Black-hole Recycle Bin icon enabled.":"Original Recycle Bin icon restored.");}catch(Exception ex){Report("Recycle Bin icon: "+ex.Message);integrationRefresh=true;binCheck.Checked=cfg.BlackHoleRecycleIcon;integrationRefresh=false;}};
  startupCheck.CheckedChanged+=(s,e)=>{if(integrationRefresh)return;try{if(!auditMode){if(startupCheck.Checked&&MessageBox.Show(this,"Allow Singularity to run when you sign in to Windows?","Startup permission",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes){integrationRefresh=true;startupCheck.Checked=false;integrationRefresh=false;return;}DesktopIntegration.SetStartup(startupCheck.Checked);if(startupCheck.Checked&&!DesktopIntegration.StartupAllowed)DesktopIntegration.OpenStartupSettings();}cfg.StartAtSignIn=startupCheck.Checked;Changed();Report(cfg.StartAtSignIn?"Wallpaper startup enabled.":"Wallpaper startup disabled.");}catch(Exception ex){Report("Startup: "+ex.Message);integrationRefresh=true;startupCheck.Checked=cfg.StartAtSignIn;integrationRefresh=false;}};
  side.Controls.Add(binCheck);
  var binTimer=new System.Windows.Forms.Timer{Interval=120};
  var binSize=Slider("Recycle Bin icon size",0,150,cfg.RecycleArtworkSize,v=>{cfg.RecycleArtworkSize=v;nextRecycleSync=0;if(v<=50)recycleLayer.Hide();if(EffectsActive&&cfg.BlackHoleRecycleIcon&&!auditMode&&!binTimer.Enabled)binTimer.Start();},"%");
  void ScheduleBin(){nextRecycleSync=0;if(EffectsActive&&cfg.BlackHoleRecycleIcon&&!auditMode&&!binTimer.Enabled)binTimer.Start();}
  var binOffset=Slider("Logo horizontal offset",-100,100,cfg.RecycleArtworkOffset,v=>{cfg.RecycleArtworkOffset=v;ScheduleBin();},"%");
  var binRotation=Slider("Logo rotation",0,360,cfg.RecycleArtworkRotation,v=>{cfg.RecycleArtworkRotation=v;ScheduleBin();},"\u00B0");
  side.Controls.Add(new Label{Text="0% = centered. Rotated and shifted artwork stays inside its slot.",AutoSize=false,Width=275,Height=40,ForeColor=Theme.Muted,Font=new Font("Segoe UI",9)});binOffset.Enabled=binRotation.Enabled=binCheck.Checked;binCheck.CheckedChanged+=(s,e)=>binOffset.Enabled=binRotation.Enabled=binCheck.Checked;
  cancelBinTimer=binTimer.Stop;binTimer.Tick+=(s,e)=>{binTimer.Stop();if(EffectsActive&&cfg.BlackHoleRecycleIcon)try{if(cfg.RecycleArtworkSize>50&&sliderDragging){binTimer.Start();return;}DesktopIntegration.SetRecycle(true,cfg.RecycleArtworkSize,cfg.RecycleArtworkOffset,cfg.RecycleArtworkRotation);}catch(Exception ex){Report("Recycle Bin artwork: "+ex.Message);}};Disposed+=(s,e)=>binTimer.Dispose();
  binSize.Enabled=binCheck.Checked;binCheck.CheckedChanged+=(s,e)=>binSize.Enabled=binCheck.Checked;
  var binHelp=new Label{Text="0% minimum  /  50% normal  /  150% maximum",AutoSize=false,Width=275,Height=22,ForeColor=Color.FromArgb(172,177,186),Font=new Font("Segoe UI",8.5f),Margin=new Padding(0,0,0,6)};side.Controls.Add(binHelp);binHelp.AccessibleDescription="Above 50 percent, an independent transparent desktop widget uses the Windows Recycle Bin operations.";
  side.Controls.Add(ButtonFor("Performance & Graphics",()=>openStudio?.Invoke(1)));side.Controls.Add(ButtonFor("Display profiles",()=>openStudio?.Invoke(2)));side.Controls.Add(ButtonFor("Presets",()=>openStudio?.Invoke(3)));side.Controls.Add(startupCheck);
  var startupStatus=LabelFor("Windows startup status");startupStatus.MaximumSize=new Size(275,0);
  void RefreshStartupStatus(){startupStatus.Text=auditMode?"Windows startup status":!cfg.StartAtSignIn?"Startup not requested":DesktopIntegration.StartupAllowed?"Windows startup: allowed":"Windows startup: approval needed";}
  RefreshStartupStatus();startupCheck.CheckedChanged+=(s,e)=>RefreshStartupStatus();side.Controls.Add(startupStatus);
  side.Controls.Add(ButtonFor("GitHub",()=>{try{Process.Start(new ProcessStartInfo("https://github.com/mtsk-studio/singularity-desktop"){UseShellExecute=true});}catch(Exception ex){Report("GitHub: "+ex.Message);}}));
  var permissionTimer=new System.Windows.Forms.Timer{Interval=2000};permissionTimer.Tick+=(s,e)=>{if(Visible)RefreshStartupStatus();};if(!auditMode)permissionTimer.Start();Disposed+=(s,e)=>permissionTimer.Dispose();
  activation=ButtonFor("Activate",()=>{if(wallpaper==null)ActivateWallpaper();else StopWallpaper();});side.Controls.Add(activation);
  var resetDefaults=ButtonFor("Reset to defaults",()=>{if(devour?.Busy==true||captures.Count!=0||Surfaces().Any(w=>w.View.Playing)){Report("Finish the active interaction before resetting.");return;}if(!auditMode&&!Theme.Confirm(this,"Reset all settings?","All appearance, audio, capture, graphics, startup and Recycle Bin settings will return to their defaults. Exported presets will be kept."))return;if(devour?.Busy==true||captures.Count!=0||Surfaces().Any(w=>w.View.Playing)){Report("Finish the active interaction before resetting.");return;}rebindingDefaults=true;integrationRefresh=true;try{binTimer.Stop();dot.Stop();if(!auditMode)DesktopIntegration.SetStartup(false);cfg.RestoreDefaults();if(!cfg.BlackHoleRecycleIcon)recycleLayer.Hide();if(!auditMode){try{DesktopIntegration.SetRecycle(EffectsActive&&cfg.BlackHoleRecycleIcon,cfg.RecycleArtworkSize,cfg.RecycleArtworkOffset,cfg.RecycleArtworkRotation);}catch(Exception ex){Report("Recycle Bin reset: "+ex.Message);}}nextRecycleSync=0;binCheck.Checked=cfg.BlackHoleRecycleIcon;binSize.Value=cfg.RecycleArtworkSize;binOffset.Value=cfg.RecycleArtworkOffset;binRotation.Value=cfg.RecycleArtworkRotation;startupCheck.Checked=cfg.StartAtSignIn;ClearModeHotkeys();RefreshStartupStatus();orbitCheck.Checked=cfg.OrbitStars;topSpeedBar.Value=cfg.TopSpeed;edgeSpeedBar.Value=cfg.EdgeSpeed;topStarSpeedBar.Value=cfg.TopStarSpeed;edgeStarSpeedBar.Value=cfg.EdgeStarSpeed;style.SelectedIndex=0;zoomBar.Value=cfg.Zoom;rotationBar.Value=cfg.Rotation;starsBar.Value=cfg.Stars;realisticCheck.Checked=cfg.RealisticSpace;debrisCheck.Checked=cfg.SpaceDebris;effectColor.SelectedIndex=cfg.WhiteEffect?0:1;devourCheck.Checked=cfg.DevourEnabled;devourSpeed.Value=cfg.DevourSpeed;shutdownDuration.Value=cfg.ShutdownDevourSeconds;RefreshDevourMode();UpdateModeHotkeys(true);blastChoice.SelectedIndex=cfg.DevourBlast==2?1:0;windowCloseCheck.Checked=cfg.WindowCloseEnabled;windowCloseSpeed.Value=cfg.WindowCloseSpeed;maximizedCloseSpeed.Value=Math.Clamp(cfg.MaximizedCloseSpeed,35,200);windowSoundCheck.Checked=cfg.WindowCloseSoundEnabled;windowSoundVolume.Value=cfg.WindowCloseSoundVolume;soundCheck.Checked=cfg.SoundEnabled;soundVolume.Value=cfg.SoundVolume;iconSoundCheck.Checked=cfg.IconSoundEnabled;iconSoundVolume.Value=cfg.IconSoundVolume;UpdateVibration();UpdateViewControls();UpdateDock();mode.SelectedIndex=(int)cfg.Mode;armed.Checked=cfg.CaptureEnabled;cfg.Align();RefreshRadius();devour?.ConfigureAudio(cfg);if(wallpaper!=null)ReconcileDisplays(true);cfg.Save();}finally{integrationRefresh=false;rebindingDefaults=false;}Changed();Report("All application settings restored to defaults. Exported preset files retained.");});side.Controls.Add(resetDefaults);
     refreshPrimaryControls=()=>{
    var prior=rebindingDefaults;rebindingDefaults=true;try{RefreshAppearanceControls();topSpeedBar.Value=cfg.TopSpeed;edgeSpeedBar.Value=cfg.EdgeSpeed;topStarSpeedBar.Value=cfg.TopStarSpeed;edgeStarSpeedBar.Value=cfg.EdgeStarSpeed;effectColor.SelectedIndex=cfg.WhiteEffect?0:1;UpdateVibration();mode.SelectedIndex=(int)cfg.Mode;armed.Checked=cfg.CaptureEnabled;RefreshRadius();}finally{rebindingDefaults=prior;}
   };
   openStudio=tab=>{
   if(studioWindow!=null&&!studioWindow.IsDisposed){studioWindow.SelectTab(tab);studioWindow.Activate();return;}
   if(captures.Count!=0||Surfaces().Any(w=>w.View.Playing)||devour?.Busy==true||(Native.GetAsyncKeyState(1)&0x8000)!=0){Report("Finish the current desktop interaction before editing profiles.");return;}Reset();wasDown=false;
   void ApplyProfiles(WallpaperProfile primary,Dictionary<string,WallpaperProfile> displays,bool commit){
   if(closing||updating)return;if(studioWindow!=null&&studioTopology!=DisplayTopology()){Report("Display layout changed; reopen Studio to edit the new layout.");studioWindow.Close();return;}studioApplying=true;try{Reset();wasDown=false;var oldPrimary=WallpaperProfile.From(cfg);var oldDisplays=JsonSerializer.Serialize(cfg.DisplayProfiles);var oldMode=cfg.Mode;var oldArmed=cfg.CaptureEnabled;var audio=(cfg.SoundEnabled,cfg.SoundVolume,cfg.IconSoundEnabled,cfg.IconSoundVolume);primary.Apply(cfg);(cfg.SoundEnabled,cfg.SoundVolume,cfg.IconSoundEnabled,cfg.IconSoundVolume)=audio;cfg.Mode=oldMode;cfg.CaptureEnabled=oldArmed;cfg.DisplayProfiles=displays.ToDictionary(x=>x.Key,x=>StudioForm.Clone(x.Value),StringComparer.OrdinalIgnoreCase);SyncIconAudio();
   RefreshAppearanceControls();
     var previousRebind=rebindingDefaults;rebindingDefaults=true;try{topSpeedBar.Value=cfg.TopSpeed;edgeSpeedBar.Value=cfg.EdgeSpeed;topStarSpeedBar.Value=cfg.TopStarSpeed;edgeStarSpeedBar.Value=cfg.EdgeStarSpeed;effectColor.SelectedIndex=cfg.WhiteEffect?0:1;soundCheck.Checked=cfg.SoundEnabled;soundVolume.Value=cfg.SoundVolume;iconSoundCheck.Checked=cfg.IconSoundEnabled;iconSoundVolume.Value=cfg.IconSoundVolume;UpdateVibration();RefreshRadius();UpdateViewControls();}finally{rebindingDefaults=previousRebind;}
   devour?.ConfigureAudio(cfg);
    bool displaysChanged=oldDisplays!=JsonSerializer.Serialize(cfg.DisplayProfiles);
    if(wallpaper!=null&&(displaysChanged||oldPrimary.GpuAdapter!=cfg.GpuAdapter))ReconcileDisplays(true);
    else if(wallpaper!=null&&!WallpaperProfile.Equivalent(oldPrimary,WallpaperProfile.From(cfg)))wallpaper.UpdateBudget(false,devour?.Busy==true);
    if(commit){cfg.CommitPreview();Report("Studio profile settings applied.");}
    Changed();}finally{studioRuntime=cfg.Snapshot();studioApplying=false;}
   }
   save.Stop();cfg.Save();cfg.PreviewBaseline=cfg.Snapshot();studioRuntime=cfg.Snapshot();var studio=new StudioForm(cfg,tab,Surfaces().ToDictionary(w=>w.Device,w=>w.RenderStatus,StringComparer.OrdinalIgnoreCase),s=>ApplyProfiles(s.Primary,s.Secondary,true),key=>Surfaces().FirstOrDefault(w=>w.Device==key)?.ActiveAdapter??"",key=>Surfaces().FirstOrDefault(w=>w.Device==key)?.GpuDetails??"",s=>ApplyProfiles(s.Primary,s.Secondary,false));
   studioTopology=DisplayTopology();studioWindow=studio;UpdateDevourHotkey(true);
   studio.FormClosed+=(sender,args)=>{
     studioWindow=null;studioRuntime=null;var baseline=cfg.PreviewBaseline;
     if(baseline!=null&&!closing&&!updating){
      // Apply the last committed profile through the same runtime path.
      ApplyProfiles(WallpaperProfile.From(baseline),baseline.DisplayProfiles,false);
     }
     if(baseline!=null&&(closing||updating)){foreach(var prop in typeof(Config).GetProperties())if(prop.CanRead&&prop.CanWrite&&prop.GetIndexParameters().Length==0)prop.SetValue(cfg,prop.GetValue(baseline));}cfg.PreviewBaseline=null;if(!closing&&!updating){cfg.Save();if(wallpaper!=null)ReconcileDisplays(true);UpdateDevourHotkey(true);}Reset();wasDown=false;
    };studio.Show(this);
  };
  var logButton=ButtonFor("Show logs",()=>{});side.Controls.Add(logButton);
  logBox=new RichTextBox{Width=275,Height=170,ReadOnly=true,BackColor=Color.Black,ForeColor=Color.FromArgb(195,215,192),BorderStyle=BorderStyle.FixedSingle,Font=new Font("Consolas",9),Visible=false,WordWrap=true};side.Controls.Add(logBox);
  logButton.Click+=(s,e)=>{logBox.Visible=!logBox.Visible;logButton.Text=logBox.Visible?"Hide logs":"Show logs";if(logBox.Visible)RefreshLog();};
  {
   var controls=side.Controls.Cast<Control>().ToList();
   int At(Control c)=>controls.IndexOf(c);
   int auto=At(controls.First(c=>c is Button b&&b.Text=="Auto Align")), sound=At(soundCheck), devour=At(devourPanel), window=At(windowCloseCheck), bin=At(binCheck), advanced=At(controls.First(c=>c is Button b&&b.Text.StartsWith("Performance & Graphics"))), active=At(activation);
   var groups=new List<SettingsSection>();
   IEnumerable<Control> Slice(int from,int to)=>controls.Skip(from).Take(to-from);
   side.SuspendLayout();side.Controls.Clear();
   var overview=new Label{Text="Make space yours.",Width=275,Height=25,Font=new Font("Segoe UI Semibold",12),ForeColor=Theme.Text,Margin=new Padding(0,0,0,2)};
   var overviewHint=new Label{Text="Choose a category to customize your desktop.",Width=275,Height=35,Font=new Font("Segoe UI",9),ForeColor=Theme.Muted,Margin=new Padding(0,0,0,9)};
   side.Controls.Add(overview);side.Controls.Add(overviewHint);
   void Group(string name,string description,IEnumerable<Control> members){
    var group=new SettingsSection(name,description,275,members);
    groups.Add(group);side.Controls.Add(group);
   }
   Group("Appearance","View, size, stars and motion",Slice(0,auto));
   Group("Gravity & Capture","Effect area and icon behavior",Slice(auto,sound));
   Group("Devour","Desktop absorption and shortcut",Slice(devour,window));
   Group("Window effects","Black-hole window closing",Slice(window,bin));
   Group("Sound","Independent audio and volume",Slice(sound,devour));
   Group("Recycle Bin","Artwork and placement",Slice(bin,advanced));
   Group("Advanced","Performance, displays and system",Slice(advanced,active).Concat(controls.Skip(active+1).Where(c=>c!=resetDefaults)).Append(resetDefaults));
   collapseSettings=()=>{side.SuspendLayout();try{foreach(var group in groups)group.SetExpanded(false);}finally{side.ResumeLayout(true);side.ScrollTo(0);}};
   side.ResumeLayout(true);
   var footer=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,Padding=new Padding(14,5,30,10),BackColor=Theme.Surface};
   activation.Dock=DockStyle.Fill;activation.Margin=Padding.Empty;activation.Height=42;activation.Name="WallpaperActivation";
   resetDefaults.AccessibleDescription="Confirm before restoring all application settings";
   var buttons=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty,Padding=Padding.Empty};
   buttons.RowStyles.Add(new RowStyle(SizeType.Percent,50));buttons.RowStyles.Add(new RowStyle(SizeType.Percent,50));
   var updateButton=new DarkButton{Text="Check for updates",Name="CheckForUpdates",Dock=DockStyle.Fill,Margin=new Padding(0,0,0,6),AccessibleName="Check for updates"};
   updater=new UpdateController(updateButton,Report,()=>!closing&&!updating&&studioWindow==null&&this.devour?.Busy!=true&&captures.Count==0&&!radiusHandle.Moving&&!sliderDragging&&Surfaces().All(w=>!w.View.Playing),auditMode);
   buttons.Controls.Add(updateButton,0,0);buttons.Controls.Add(activation,0,1);footer.Controls.Add(buttons);layout.Controls.Add(footer,0,2);
  }
  Theme.Apply(this);HandleCreated+=(s,e)=>Theme.RoundWindow(this);if(IsHandleCreated)Theme.RoundWindow(this);recycleLayer.Capture=CaptureRecycleWidget;windowClose=new WindowCloseAnimation(()=>EffectsActive&&desktopReady&&!recordingShortcut&&devour?.Busy!=true&&!devourQueued,()=>cfg.WindowCloseSpeed,Report,()=>cfg.MaximizedCloseSpeed,b=>Native.DesktopForeground()&&Surfaces().Any(w=>w.Bounds==b&&w.Ready&&w.Config.HoleEnabled),()=>cfg.DevourSpeed);windowClose.ConfigureAudio(cfg.WindowCloseSoundEnabled,cfg.WindowCloseSoundVolume);
  var trayIcon=SystemIcons.Application;var ico=Path.Combine(AppContext.BaseDirectory,"WebWallpaper","app.ico");if(File.Exists(ico))trayIcon=new Icon(ico);
  Icon=trayIcon;tray=new NotifyIcon{Icon=trayIcon,Visible=!auditMode,Text="Singularity Interactive Desktop"};var menu=new ContextMenuStrip();menu.Items.Add("Settings",null,(s,e)=>ToggleSettings());menu.Items.Add("Activate / deactivate Singularity",null,(s,e)=>{try{if(wallpaper==null)ActivateWallpaper();else StopWallpaper();}catch(Exception ex){Report(ex.Message);}});menu.Items.Add("Exit",null,(s,e)=>Close());tray.ContextMenuStrip=menu;tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)ToggleSettings();};
  save.Tick+=(s,e)=>{save.Stop();try{cfg.Save();save.Interval=300;}catch(Exception ex){Report("Settings save failed; retrying: "+ex.Message);save.Interval=2000;if(!closing&&!updating)save.Start();}};
  poll.Tick+=(s,e)=>{try{if(Program.UpdateSignal.WaitOne(0)){RequestUpdateShutdown();return;}if(updating||closing)return;if(!desktopReady){UpdateDevourHotkey();return;}if(!EffectsActive){mouseTrace.Drain(out _);RetryPendingRecovery(Environment.TickCount64);if(Environment.TickCount64>=nextRecycleSync){nextRecycleSync=Environment.TickCount64+2000;try{DesktopIntegration.SetRecycle(false);}catch(Exception ex){Report("Recycle restoration retry: "+ex.Message);}}return;}TrimIdleDevour();UpdateOverlay();dot.Follow();FlushSettings();UpdateDevourHotkey();if(studioWindow==null&&!recycleLayer.Dragging)TrackDrag();else{mouseTrace.Drain(out _);Reset();wasDown=false;ServiceDevourRequest();}UpdateDisplayPolicies();if(Environment.TickCount64>=nextRecycleSync){nextRecycleSync=Environment.TickCount64+300;try{if(cfg.BlackHoleRecycleIcon&&cfg.RecycleArtworkSize>50&&(studioWindow!=null||recycleLayer.Dragging)&&watch.Elapsed.TotalSeconds>=nextSnapshot){nextSnapshot=watch.Elapsed.TotalSeconds+.65;RefreshIconPositions();}recycleLayer.Sync(cfg,iconPositions,EffectsActive&&devour?.Busy!=true&&!devourQueued);}catch(Exception ex){recycleLayer.Hide();Report("Recycle artwork layer: "+ex.Message);nextRecycleSync=Environment.TickCount64+3000;}}}catch(Exception ex){Reset();Report("Input processing: "+ex.Message);}};if(!auditMode)poll.Start();
  VisibleChanged+=(s,e)=>{if(!Visible)dot.Stop();Changed();UpdateOverlay();};
  var startupKick=new System.Windows.Forms.Timer{Interval=1};startupKick.Tick+=async(s,e)=>{startupKick.Stop();startupKick.Dispose();if(auditMode||closing||updating)return;try{
   var boot=Stopwatch.StartNew();Report("Startup: main settings constructed; launching wallpaper first.");
   ActivateWallpaper(deferDesktop:true);UpdateDevourHotkey(true);await Task.Delay(100);
   bool waitingLogged=false;
   while(Native.ListView()==IntPtr.Zero&&!closing&&!updating){
    if(!waitingLogged&&boot.Elapsed.TotalSeconds>10){Report("Startup waiting for Explorer; native wallpaper retained.");waitingLogged=true;}
    await Task.Delay(waitingLogged?250:50);
   }
   if(closing||updating)return;
   while(EffectsActive&&wallpaper?.Ready!=true&&boot.Elapsed.TotalSeconds<20&&!closing&&!updating)await Task.Delay(50);
   if(closing||updating)return;
   try{Recover();RecycleVisibilityLease.RestoreStale();}catch(Exception ex){Report("Recovery pending: "+ex.Message);}
   try{RefreshIconPositions();}catch(Exception ex){Report("Desktop icon snapshot: "+ex.Message);}
   desktopReady=true;nextSnapshot=0;
   ReconcileDisplays(true);UpdateOverlay();
   Report("Startup desktop integration ready ("+boot.ElapsedMilliseconds+" ms since initialization).");
   Report(mouseTrace.Ready?"Desktop mouse trace ready.":"Mouse trace starting; polling fallback available.");

  }catch(Exception ex){Report("Startup initialization: "+ex.Message);}finally{_=FinishStartupServices();}};if(!auditMode)startupKick.Start();else startupKick.Dispose();

 }
 async Task FinishStartupServices(){
  while(EffectsActive&&wallpaper?.Ready!=true)await Task.Delay(100);
  if(closing||updating)return;updater.Start();
  if(cfg.StartAtSignIn&&DesktopIntegration.StartupAllowed)try{DesktopIntegration.SyncStartupTask(true);}catch(Exception ex){Program.LogUnhandled("Startup fallback migration",ex);}
 }
 async Task StartActiveFeatures(int generation){
  try{
   while(EffectsActive&&generation==activationGeneration&&!desktopReady)await Task.Delay(50);
   if(!EffectsActive||generation!=activationGeneration)return;
   Report("Activation: Explorer ready; applying Recycle Bin preference.");
   try{DesktopIntegration.SetRecycle(cfg.BlackHoleRecycleIcon,cfg.RecycleArtworkSize,cfg.RecycleArtworkOffset,cfg.RecycleArtworkRotation);nextRecycleSync=0;}catch(Exception ex){Report("Recycle Bin activation: "+ex.Message);}
   while(EffectsActive&&generation==activationGeneration&&wallpaper?.Ready!=true)await Task.Delay(50);if(!EffectsActive||generation!=activationGeneration)return;Report("Activation: live wallpaper ready; enabling remaining effects.");UpdateDevourHotkey(true);
   if(!cfg.WindowCloseEnabled)return;
   var frames=await Task.Run(ClothOverlay.LoadHoleFrames);
   if(!EffectsActive||generation!=activationGeneration||!cfg.WindowCloseEnabled){frames.Dispose();return;}
   if(windowClose?.SetEnabled(true,frames)==true)Report("Black hole window closing enabled.");else Report("Window closing animation unavailable; preference retained.");
  }catch(Exception ex){Report("Active feature initialization: "+ex.Message);}
 }
 void EnsureDevour(){if(auditMode||!EffectsActive||(!cfg.DevourEnabled&&!cfg.DevourModeBindings.ContainsKey(DevourMode.Shutdown))||devour!=null)return;devourLastUsed=Environment.TickCount64;devour=new(Report,DevourChanged);devour.ConfigureAudio(cfg);_=devour.InitializeAsync();}
 void TrimIdleDevour(){
  if(devour==null||devour.Busy||devourQueued||Environment.TickCount64-devourLastUsed<30000)return;
  var unused=devour;devour=null;unused.Dispose();Report("Idle Devour renderer and audio released.");
 }
 void ToggleSettings(){startupVisibilityReleased=true;if(Visible)Hide();else{collapseSettings?.Invoke();Show();Activate();UpdateOverlay();}}
 void RefreshLog(){try{logBox.Text=File.ReadAllText(log);logBox.SelectionStart=logBox.TextLength;logBox.ScrollToCaret();}catch{}}
 long nextLogSizeCheck;
 void Report(string msg){try{long now=Environment.TickCount64;if(now>=nextLogSizeCheck){nextLogSizeCheck=now+30000;if(File.Exists(log)&&new FileInfo(log).Length>4*1024*1024)File.Move(log,log+".previous",true);}File.AppendAllText(log,DateTime.Now.ToString("HH:mm:ss")+" "+msg+Environment.NewLine);}catch{}if(logBox?.Visible==true){logBox.AppendText(DateTime.Now.ToString("HH:mm:ss")+" "+msg+Environment.NewLine);logBox.ScrollToCaret();}}
 Point Local(Point p)=>new(p.X-screen.X,p.Y-screen.Y);
 Point Global(PointF p)=>new(screen.X+(int)Math.Round(p.X),screen.Y+(int)Math.Round(p.Y));
 void MoveCenter(Point p,bool locked){if(wallpaper==null)return;var l=Local(p);double x=Math.Clamp(l.X,12,screen.Width-12)/(double)screen.Width,y=Math.Clamp(l.Y,12,screen.Height-12)/(double)screen.Height;if(x!=cfg.CaptureX||y!=cfg.CaptureY){cfg.CaptureX=x;cfg.CaptureY=y;Changed();}if(locked)Report("Capture zone locked at "+Global(wallpaper.View.Center));}
 void SyncIconAudio(){
  if(rebindingDefaults)return;
  foreach(var p in cfg.DisplayProfiles.Values){p.IconSoundEnabled=cfg.IconSoundEnabled;p.IconSoundVolume=cfg.IconSoundVolume;}
  foreach(var w in secondary.Values){if(w.Config.IconSoundEnabled==cfg.IconSoundEnabled&&w.Config.IconSoundVolume==cfg.IconSoundVolume)continue;w.Config.IconSoundEnabled=cfg.IconSoundEnabled;w.Config.IconSoundVolume=cfg.IconSoundVolume;if(sliderDragging)secondaryAudioDirty=true;else w.Publish();}
 }
 void Changed(bool affectsWallpaper=true){if(closing||rebindingDefaults)return;
  if(!studioApplying&&studioWindow!=null&&studioRuntime!=null&&cfg.PreviewBaseline!=null){
   var actual=cfg.Snapshot();ProfileMerge.CopyChanges(studioRuntime,actual,cfg.PreviewBaseline);studioWindow.MergeSidebar(studioRuntime,actual);studioRuntime=actual;
  }if(!save.Enabled)save.Start();if(affectsWallpaper&&wallpaper!=null){settingsDirty=true;if(!sliderDragging)FlushSettings();}}
 void FlushSettings(){if(settingsDirty){settingsDirty=false;if(wallpaper!=null){wallpaper.View.SettingsOpen=overlayVisible;UpdateRing();wallpaper.Publish();}}if(secondaryAudioDirty){secondaryAudioDirty=false;foreach(var w in secondary.Values)if(!w.Disposed)w.Publish();}}
 void ResizeRadius(int value,bool finished){
  if(wallpaper==null||closing||updating)return;
  lastSliderChange=watch.Elapsed.TotalSeconds;nextClearance=lastSliderChange+.22;
  if(cfg.Radius!=value){cfg.Radius=value;refreshRadiusControl?.Invoke();Changed();}
  if(finished)try{cfg.Save();}catch(Exception ex){Report("Radius save failed: "+ex.Message);if(!save.Enabled)save.Start();}
 }
 void UpdateRing(){if(wallpaper==null||!overlayVisible)return;var c=wallpaper.View.Center;overlay.UpdateRing(c,wallpaper.View.Radius);dot.Place(Global(c));radiusHandle.Place(Global(c),wallpaper.View.Radius,Screen.FromRectangle(screen).WorkingArea);}
 void UpdateOverlay(){bool visible=devour?.Busy!=true&&wallpaper!=null&&cfg.HoleEnabled&&Visible&&(Native.DesktopForeground()||Native.GetForegroundWindow()==Handle||Native.GetForegroundWindow()==dot.Handle||Native.GetForegroundWindow()==radiusHandle.Handle||dot.Moving||radiusHandle.Moving);
  if(visible==overlayVisible)return;overlayVisible=visible;if(wallpaper!=null){wallpaper.View.SettingsOpen=visible;settingsDirty=true;}if(visible){UpdateRing();overlay.Show();dot.Show();dot.BringToFront();radiusHandle.Show();radiusHandle.BringToFront();}else{overlay.Hide();dot.Stop();dot.Hide();radiusHandle.Stop();radiusHandle.Hide();}}
 void OnGraphicsRecovery(Wallpaper w,string why,bool balanced){
  if(closing||updating||w.Disposed)return;
  var previousRenderer=w.Config.Renderer;var previousQuality=w.Config.Quality;var previousAdapter=w.Config.GpuAdapter;
  if(why.StartsWith("adaptive-quality:",StringComparison.Ordinal)&&WallpaperProfile.Qualities.Contains(why[17..])){w.Config.Quality=why[17..];why="Selected highest measured sustainable resolution.";}
  else if(balanced){var next=GpuRecovery.RecoveryTarget(w.Config.Renderer,w.Config.Quality);w.Config.Renderer=next.Renderer;w.Config.Quality=next.Quality;}
  else{w.Config.Renderer="video";w.Config.Quality="1080p";}
  if(w!=wallpaper&&cfg.DisplayProfiles.TryGetValue(w.Device,out var profile)){profile.Renderer=w.Config.Renderer;profile.Quality=w.Config.Quality;}
  if(cfg.PreviewBaseline is Config baseline){
   if(w==wallpaper&&baseline.Renderer==previousRenderer&&baseline.Quality==previousQuality&&baseline.GpuAdapter==previousAdapter){baseline.Renderer=w.Config.Renderer;baseline.Quality=w.Config.Quality;}
   else if(w!=wallpaper&&baseline.DisplayProfiles.TryGetValue(w.Device,out var bp)&&bp.Renderer==previousRenderer&&bp.Quality==previousQuality&&bp.GpuAdapter==previousAdapter){bp.Renderer=w.Config.Renderer;bp.Quality=w.Config.Quality;}
  }
  cfg.Save();w.Publish();studioWindow?.ReflectRecovery(w.Device,w.Config.Renderer,w.Config.Quality,why);Report("Graphics safety recovery: "+w.Device+" -> "+w.Config.Renderer+" / "+w.Config.Quality+". "+why);
 }
 IEnumerable<Wallpaper> Surfaces(){if(wallpaper!=null)yield return wallpaper;foreach(var w in secondary.Values)yield return w;}
 Wallpaper? SurfaceAt(Point p)=>Surfaces().FirstOrDefault(w=>w.Bounds.Contains(p));
 static string DisplayTopology()=>string.Join(";",Screen.AllScreens.OrderBy(x=>x.DeviceName).Select(x=>$"{x.DeviceName}:{x.Bounds}:{x.WorkingArea}:{x.Primary}"));
 void ReconcileDisplays(bool force=false){
  if(studioWindow!=null&&studioTopology!=DisplayTopology()){Report("Display layout changed; unapplied Studio changes discarded.");studioWindow.Close();return;}
  if(wallpaper==null||captures.Any(c=>!c.RecoverOnly)||Surfaces().Any(w=>w.View.Playing||w.View.Hold)||devour?.Busy==true||wasDown)return;
  var primary=Screen.PrimaryScreen!;var all=Screen.AllScreens;bool primaryChanged=cfg.BindPrimary(primary.DeviceName);if(primaryChanged){refreshPrimaryControls?.Invoke();cfg.Save();}var topology=string.Join(";",all.OrderBy(x=>x.DeviceName).Select(x=>$"{x.DeviceName}:{x.Bounds}:{x.Primary}"));bool changedTopology=topology!=lastTopology;lastTopology=topology;
  if(wallpaper.Device!=primary.DeviceName||wallpaper.Bounds!=primary.Bounds||wallpaper.WorkingArea!=primary.WorkingArea||wallpaper.AdapterKey!=cfg.GpuAdapter||(changedTopology&&wallpaper.ResolvedAdapter!=GraphicsAdapters.Resolve(cfg.GpuAdapter,primary.DeviceName))){
   wallpaper.Dispose();screen=primary.Bounds;overlay.Hide();overlay.Dispose();overlay=new(screen);overlayVisible=false;dot.Hide();dot.Stop();radiusHandle.Stop();radiusHandle.Hide();updateDock?.Invoke();wallpaper=new(cfg,primary,true,Report,OnArrival,OnGraphicsRecovery,()=>cfg.PreviewBaseline==null);Report("Primary display geometry synchronized.");
  }
  var enabled=all.Where(x=>!x.Primary&&cfg.DisplayProfiles.TryGetValue(x.DeviceName,out var p)&&p.Enabled).ToDictionary(x=>x.DeviceName,StringComparer.OrdinalIgnoreCase);
  foreach(var key in secondary.Keys.ToArray()){
   var w=secondary[key];if(!enabled.TryGetValue(key,out var monitor)||w.Bounds!=monitor.Bounds||w.WorkingArea!=monitor.WorkingArea||w.AdapterKey!=cfg.DisplayProfiles[key].GpuAdapter||(changedTopology&&w.ResolvedAdapter!=GraphicsAdapters.Resolve(cfg.DisplayProfiles[key].GpuAdapter,key))){
    w.Dispose();secondary.Remove(key);if(cfg.PreviewBaseline==null&&key!=primary.DeviceName&&all.Any(x=>x.DeviceName==key)&&!enabled.ContainsKey(key))try{DesktopIntegration.RestoreFallbackFor(w.Bounds);}catch(Exception ex){Report("Display restore: "+ex.Message);}
   }
  }
  foreach(var (key,monitor) in enabled){
   var p=cfg.DisplayProfiles[key];p.IconSoundEnabled=cfg.IconSoundEnabled;p.IconSoundVolume=cfg.IconSoundVolume;if(!secondary.TryGetValue(key,out var existing)){secondary[key]=new Wallpaper(p.ToConfig(),monitor,false,Report,OnArrival,OnGraphicsRecovery,()=>cfg.PreviewBaseline==null);Report("Independent wallpaper enabled: "+key);}
   else if(force&&!WallpaperProfile.Equivalent(p,WallpaperProfile.From(existing.Config))){p.Apply(existing.Config,true);existing.UpdateBudget(false,false);existing.Publish();}
  }
  if(cfg.PreviewBaseline==null&&(force||changedTopology))foreach(var monitor in all.Where(m=>!m.Primary&&!enabled.ContainsKey(m.DeviceName)))try{DesktopIntegration.RestoreFallbackFor(monitor.Bounds);}catch(Exception ex){Report("Display restore: "+ex.Message);}
  if(force&&wallpaper!=null){wallpaper.UpdateBudget(false,false);wallpaper.Publish();}
 }
 bool CaptureRecycleWidget(Point origin,Point from,Point to,Action<Point> done){
  if(closing||updating||studioWindow!=null||devour?.Busy==true||captures.Count!=0)return false;
  var w=SurfaceAt(origin);if(w?.Ready!=true||!w.Config.HoleEnabled||!w.Config.CaptureEnabled||!SegmentEntry(w.Local(from),w.Local(to),w.View.Center,w.View.Radius,out var entry))return false;
  Point destination=origin;
  try{
   if(w.Config.Mode==CaptureMode.Eject||w.Config.Mode==CaptureMode.Random){
    var spacing=Native.Spacing();var target=w.Config.Mode==CaptureMode.Eject?Slots.Mirror(w.WorkingArea,origin,spacing):RandomDestination(w,origin,"shell:::"+Native.RecycleBinId);
    destination=Allocate(w,target,"shell:::"+Native.RecycleBinId);
   }
   using var image=new Bitmap(256,256,PixelFormat.Format32bppArgb);using(var source=DesktopIntegration.LoadArtwork())using(var g=Graphics.FromImage(image)){g.Clear(Color.Transparent);g.InterpolationMode=InterpolationMode.HighQualityBicubic;DesktopIntegration.DrawArtwork(g,source,new RectangleF(0,0,256,256),.985,cfg.RecycleArtworkOffset,cfg.RecycleArtworkRotation);}long id=w.View.Trigger(image,entry,w.Local(destination),true,Math.Clamp((int)Math.Round(76*RecycleArtworkLayer.Scale(cfg.RecycleArtworkSize)),16,256));
   var timing=w.View.Timing(id);w.Publish();var started=Environment.TickCount64;var timer=new System.Windows.Forms.Timer{Interval=50};bool landed=false;
   timer.Tick+=(s,e)=>{try{
    var elapsed=(Environment.TickCount64-started)/1000.0;
    if(!EffectsActive||w.Disposed||!w.View.Playing){timer.Dispose();done(origin);return;}
    if(!landed&&elapsed>=timing.Arrival){landed=true;w.View.Land(id,w.Local(destination));w.Publish();}
    if(elapsed>=timing.Duration){timer.Dispose();w.View.Complete(id);w.Publish();done(destination);}
   }catch(Exception ex){timer.Dispose();w.View.Complete(id);done(origin);Report("Recycle widget capture: "+ex.Message);}};
   timer.Start();Report("Absorbing: Recycle Bin widget (non-destructive).");return true;
  }catch(Exception ex){Report("Recycle widget capture: "+ex.Message);return false;}
 }
 void UpdateDisplayPolicies(){
  if(wallpaper==null)return;long now=Environment.TickCount64;
  if(now>=nextDisplayCheck){nextDisplayCheck=now+1800;ReconcileDisplays();}
  if(now>=nextPerformance){nextPerformance=now+500;foreach(var w in Surfaces())w.UpdateBudget(w==gestureWallpaper&&wasDown,devour?.Busy==true);}
  if(now>=nextGravity){nextGravity=now+50;var p=Cursor.Position;foreach(var w in Surfaces()){double strength=0;if(((w==gestureWallpaper&&startedOnDesktop&&originHit&&wasDown&&!gestureConsumed&&!cancelled)||(recycleLayer.Dragging&&w.Bounds.Contains(p)&&w.Config.CaptureEnabled))&&devour?.Busy!=true){var c=w.Global(w.View.Center);var d=Math.Sqrt(Math.Pow(p.X-c.X,2)+Math.Pow(p.Y-c.Y,2));strength=Math.Clamp(1-d/(Math.Max(w.View.Radius,w.Bounds.Width*w.Config.Size/100*.30)*2.5),0,1);}w.SetGravity(p,strength);}}
 }
 void ActivateWallpaper(bool deferDesktop=false){if(wallpaper!=null||closing||updating)return;deactivating=false;if(!auditMode)WallpaperCompetition.Start();int generation=++activationGeneration;var p=Screen.PrimaryScreen!;if(cfg.BindPrimary(p.DeviceName)){refreshPrimaryControls?.Invoke();cfg.Save();}if(screen!=p.Bounds){screen=p.Bounds;overlay.Hide();overlay.Dispose();overlay=new(screen);overlayVisible=false;dot.Hide();dot.Stop();radiusHandle.Stop();radiusHandle.Hide();updateDock?.Invoke();}wallpaper=new(cfg,p,true,Report,OnArrival,OnGraphicsRecovery,()=>cfg.PreviewBaseline==null);if(!deferDesktop){RefreshIconPositions();ReconcileDisplays(true);}wallpaper.View.SettingsOpen=overlayVisible;wallpaper.Publish();activation.Text="Deactivate";UpdateOverlay();Report("Wallpaper active. "+cfg.Mode+" mode.");if(!auditMode){mouseTrace.SetActive(true);_=StartActiveFeatures(generation);}}
 void StopWallpaper(){EarlyWallpaper.Cancel();var elapsed=Stopwatch.StartNew();deactivating=true;++activationGeneration;studioWindow?.Close();cancelBinTimer?.Invoke();mouseTrace.SetActive(false);ClearModeHotkeys();if(escapeRegistered){UnregisterHotKey(Handle,DevourEscapeId);escapeRegistered=false;}overlay.Hide();dot.Hide();radiusHandle.Hide();windowClose?.SetEnabled(false);recycleLayer.Hide();devourQueued=false;devour?.DismissRockDepth();if(devour?.Busy==true)devour.End();AbortCapture();overlay.Hide();dot.Hide();dot.Stop();radiusHandle.Stop();radiusHandle.Hide();overlayVisible=false;var oldDevour=devour;devour=null;oldDevour?.Dispose();var hadWallpaper=wallpaper!=null;foreach(var w in Surfaces())w.Park();if(!auditMode&&!preserveFallback)try{DesktopIntegration.SetRecycle(false);}catch(Exception ex){Report("Restore original Recycle Bin: "+ex.Message);}if(hadWallpaper&&!auditMode&&!preserveFallback)try{DesktopIntegration.RestoreFallback();}catch(Exception ex){Report("Restore original wallpaper: "+ex.Message);}foreach(var w in secondary.Values)w.Dispose();secondary.Clear();wallpaper?.Dispose();wallpaper=null;WallpaperCompetition.Stop(!preserveFallback);nextRecycleSync=0;activation.Text="Activate";deactivating=false;Report("Singularity fully deactivated; preferences retained. "+elapsed.ElapsedMilliseconds+" ms.");}
 static List<ParkRecord> ReadJournal(){if(!File.Exists(Journal))return [];var raw=File.ReadAllText(Journal);return raw.TrimStart().StartsWith("[")?(JsonSerializer.Deserialize<List<ParkRecord>>(raw)??[]):[JsonSerializer.Deserialize<ParkRecord>(raw)??throw new InvalidOperationException("Invalid recovery record.")];}
 static void SaveJournal(List<ParkRecord> records){if(records.Count==0){if(File.Exists(Journal))File.Delete(Journal);return;}File.WriteAllText(Journal+".tmp",JsonSerializer.Serialize(records));File.Move(Journal+".tmp",Journal,true);}
 internal static bool RestoreIconAt(string path,Point original,Rectangle area,Point spacing,Func<List<Native.DesktopItem>> inventory,Func<string,Point,bool> position){
  var rejected=new HashSet<Point>();var desired=Slots.ClampSlot(area,original,spacing);
  for(int i=0;i<8;i++){
   var items=inventory();if(!items.Any(x=>Slots.Same(x.Path,path)))return false;
   var options=Slots.Near(area,desired,spacing,items,path,rejected);if(options.Count==0)return false;
   var destination=options[0];if(!position(path,destination))return false;
   items=inventory();var actual=items.FirstOrDefault(x=>Slots.Same(x.Path,path));
   if(actual!=null&&area.Contains(actual.Position)&&!IsParkingPosition(actual.Position)&&Slots.Free(actual.Position,items,path,spacing))return true;
   rejected.Add(destination);if(actual!=null)rejected.Add(actual.Position);
  }return false;
 }
 static bool RestoreIcon(string path,Point original){
  var area=Screen.AllScreens.FirstOrDefault(s=>s.WorkingArea.Contains(original))?.WorkingArea??Screen.PrimaryScreen!.WorkingArea;
  return RestoreIconAt(path,original,area,Native.Spacing(),()=>Native.Items(),Native.Position);
 }
 internal static List<string> RecoverRecords(List<ParkRecord> records,Func<ParkRecord,bool> recover,Action<List<ParkRecord>> persist){
  var unresolved=new List<string>();foreach(var r in records.ToArray()){
   try{if(!recover(r)){unresolved.Add(r.Path);continue;}}catch{unresolved.Add(r.Path);continue;}
   records.Remove(r);persist(records);
  }return unresolved;
 }
 internal static void Recover(bool force=false){
  var records=ReadJournal();var unresolved=RecoverRecords(records,r=>{
   var item=Native.Items().FirstOrDefault(i=>Slots.Same(i.Path,r.Path));if(item==null)return false;
   var area=Screen.AllScreens.FirstOrDefault(s=>s.WorkingArea.Contains(item.Position))?.WorkingArea;
   bool needsRestore=force||item.Position==new Point(r.ParkX,r.ParkY)||IsParkingPosition(item.Position)||area==null||!Slots.Free(item.Position,Native.Items(),r.Path,Native.Spacing());
   return !needsRestore||RestoreIcon(r.Path,new Point(r.X,r.Y));
  },SaveJournal);
  if(unresolved.Count>0)throw new InvalidOperationException($"{unresolved.Count} desktop recovery item(s) unavailable; unresolved journal retained.");
 }
 bool RecoveryBlocked(){return captures.Any(c=>c.RecoverOnly)||(captures.Count==0&&File.Exists(Journal));}
 void RetryPendingRecovery(long now){
  if(now<nextRecovery||captures.Count!=0)return;nextRecovery=now+5000;
  try{if(File.Exists(Journal)){Recover();Report("Pending desktop recovery completed.");}
   if(Native.ListView()!=IntPtr.Zero&&File.Exists(Path.Combine(Program.DataRoot,"recycle-widget-lease.json")))RecycleVisibilityLease.RestoreStale();
  }catch(Exception ex){Report("Recovery pending: "+ex.Message);}
 }
 internal static bool RecoveryRetryDue(bool recoverOnly,double now,double due)=>recoverOnly&&now>=due;
 void PersistCaptures()=>SaveJournal(captures.Where(c=>!c.Landed).Select(c=>new ParkRecord(c.Path,c.Original.X,c.Original.Y,c.Parking.X,c.Parking.Y)).ToList());
 void Reset(){gestureWallpaper?.SetGravity(Cursor.Position,0);gestureWallpaper=null;originHit=false;dragDistanceReached=false;sourceAtDown=null;candidates.Clear();startedOnDesktop=false;cancelled=false;gestureConsumed=false;nextSelect=0;firstEntry=null;}
 void AbortCapture(){try{Recover(true);}catch(Exception ex){Report("Recovery: "+ex.Message);}captures.Clear();foreach(var w in Surfaces()){w.View.Cancel();w.Publish();}Reset();}
 bool NeedsIconInventory()=>cfg.BlackHoleRecycleIcon&&cfg.RecycleArtworkSize>50||Surfaces().Any(w=>w.Config.CaptureEnabled&&w.Config.HoleEnabled);
 void RefreshIconPositions(){mouseTrace.SetDesktopList(Native.ListView());iconPositions=Native.Items(includeBounds:true);currentSpacing=Native.Spacing();nextSnapshot=watch.Elapsed.TotalSeconds+.65;}
 internal static Native.DesktopItem? HitIcon(IEnumerable<Native.DesktopItem> items,Point p,Point spacing){
  // Use a conservative icon footprint for the rapid-selection fallback, never a whole empty grid cell.
  return items.Where(i=>(i.Bounds.IsEmpty?new Rectangle(i.Position.X-4,i.Position.Y-4,Math.Max(24,spacing.X-22)+8,Math.Max(24,spacing.Y-25)+8):i.Bounds).Contains(p)).OrderBy(i=>Math.Abs(i.Center.X-p.X)+Math.Abs(i.Center.Y-p.Y)).FirstOrDefault();
 }
 void SelectCandidate(Point pos,bool force=false){
  if(candidates.Count>0||cancelled||!originHit||!dragDistanceReached)return;
  if(!force&&watch.Elapsed.TotalSeconds<nextSelect)return;nextSelect=watch.Elapsed.TotalSeconds+.025;
  var spacing=Native.Spacing();var selected=Native.Items(true);var prior=selected.Select(i=>iconPositions.FirstOrDefault(x=>Slots.Same(x.Path,i.Path))??i).Where(i=>!captures.Any(c=>Slots.Same(c.Path,i.Path))).ToList();
  var hit=sourceAtDown??HitIcon(iconPositions,origin,spacing);
  if(hit!=null&&prior.Any(i=>Slots.Same(i.Path,hit.Path)))candidates.AddRange(prior);
  else if(hit!=null&&!captures.Any(c=>Slots.Same(c.Path,hit.Path)))candidates.Add(hit);
 }
 internal static CaptureMode EffectiveAction(CaptureMode requested,string key)=>requested==CaptureMode.Recycle&&!Native.Eligible(key)?CaptureMode.VisualOnly:requested;
 List<Native.DesktopItem> Occupied(string path)=>Native.Items().Concat(captures.Where(c=>!Slots.Same(c.Path,path)&&c.Action!=CaptureMode.Recycle).Select(c=>new Native.DesktopItem("reserved:"+c.Path,c.Target))).Concat(captures.Where(c=>!Slots.Same(c.Path,path)).Select(c=>new Native.DesktopItem("original:"+c.Path,c.Original))).ToList();
 // Explorer positions are top-left coordinates. Keep the icon footprint outside the circle, not merely its anchor.
 internal static bool OutsideCircle(Point pos,PointF center,int radius,int width=48,int height=48){var x=Math.Clamp(center.X,pos.X,pos.X+width);var y=Math.Clamp(center.Y,pos.Y,pos.Y+height);double dx=x-center.X,dy=y-center.Y;return dx*dx+dy*dy>(radius+4.0)*(radius+4.0);}
 // Use the same translated, measured icon footprint for candidate slots,
 // post-placement validation and automatic capture. No anchor-only mismatch.
 internal static Rectangle CaptureFootprint(Native.DesktopItem item,Point spacing){
  var estimated=new Rectangle(0,0,Math.Max(24,spacing.X-16),Math.Max(24,spacing.Y-14));
  if(!item.IconBounds.IsEmpty){var real=item.IconBounds;real.Offset(-item.Position.X,-item.Position.Y);estimated=Rectangle.Union(estimated,real);}
  if(!item.Bounds.IsEmpty){var real=item.Bounds;real.Offset(-item.Position.X,-item.Position.Y);estimated=Rectangle.Union(estimated,real);}
  return estimated;
 }
 internal static bool OutsideFootprint(Point pos,PointF center,int radius,Rectangle footprint,int margin=0)=>OutsideCircle(new Point(pos.X+footprint.X,pos.Y+footprint.Y),center,radius+margin,footprint.Width,footprint.Height);
 string CaptureGeometry(Wallpaper w)=>$"{w.Device}:{w.Bounds}:{w.View.Center}:{w.View.Radius}:{currentSpacing}";
 bool OutsideFor(Wallpaper w,Point pos,Rectangle footprint,int margin=0)=>OutsideFootprint(pos,w.Global(w.View.Center),w.View.Radius,footprint,margin);
 bool AllowedDestination(CaptureJob c,Point pos)=>c.Action==CaptureMode.VisualOnly&&pos==c.Original||(!c.Automatic||pos!=c.Original)&&OutsideFor(c.Surface,pos,c.Footprint,c.EscapeLoop?24:8);
 Point AllocateIcon(Wallpaper w,Point desired,string path,Rectangle footprint,int margin=8,bool random=false,Point? exclude=null){
  var slots=Slots.Near(w.WorkingArea,desired,Native.Spacing(),Occupied(path),path).Where(p=>OutsideFor(w,p,footprint,margin)&&(!exclude.HasValue||p!=exclude.Value)).ToList();
  if(slots.Count==0)throw new InvalidOperationException("No free safe icon slot outside the effect circle.");
  return random?slots[System.Random.Shared.Next(slots.Count)]:slots[0];
 }
 bool Outside(Wallpaper w,Point pos){var spacing=currentSpacing;return OutsideCircle(pos,w.Global(w.View.Center),w.View.Radius,Math.Max(24,spacing.X-16),Math.Max(24,spacing.Y-14));}
 Point Allocate(Wallpaper w,Point desired,string path){var slots=Slots.Near(w.WorkingArea,desired,Native.Spacing(),Occupied(path),path).Where(p=>Outside(w,p)).ToList();if(slots.Count==0)throw new InvalidOperationException("No free desktop icon slot outside the effect circle.");return slots[0];}
 internal static Point RandomSlot(Rectangle area,Point original,Point spacing,List<Native.DesktopItem> occupied,string path,Func<Point,bool> outside){var slots=Slots.Near(area,original,spacing,occupied,path).Where(p=>outside(p)&&p!=original).ToList();if(slots.Count==0)throw new InvalidOperationException("No random destination outside the effect radius.");return slots[System.Random.Shared.Next(slots.Count)];}
 Point RandomDestination(Wallpaper w,Point original,string path)=>RandomSlot(w.WorkingArea,original,Native.Spacing(),Occupied(path),path,p=>Outside(w,p));
 bool StartCapture(Wallpaper surface,Native.DesktopItem i,Point from,CaptureMode mode,Point desired,bool held,bool automatic){
  if(surface.Disposed||!surface.Ready||!surface.Config.HoleEnabled||!surface.Config.CaptureEnabled||captures.Any(c=>Slots.Same(c.Path,i.Path)))return false;
  var geometry=CaptureGeometry(surface);var chain=captureLoops.Begin(i.Path,i.Position,geometry,watch.Elapsed.TotalSeconds,automatic);
  if(chain==0)return false;
  var footprint=CaptureFootprint(i,Native.Spacing());bool escape=automatic&&chain>=2&&mode!=CaptureMode.Recycle;
  try{
   var target=mode==CaptureMode.Recycle?from:mode==CaptureMode.VisualOnly&&Slots.Free(i.Position,Occupied(i.Path),i.Path,Native.Spacing())?i.Position:AllocateIcon(surface,desired,i.Path,footprint,escape?24:8,escape,automatic?i.Position:null);
   if(escape){desired=target;mode=CaptureMode.Random;Report("Repeat capture: selecting a different safe random slot for "+i.Name);}
   int slot=0;while(captures.Any(c=>c.Parking==ParkingPoint(slot)))slot++;
   var identity=mode==CaptureMode.Recycle?FileIdentity.Read(i.Path):null;if(mode==CaptureMode.Recycle&&identity==null)throw new IOException("Cannot verify the original file identity; recycling cancelled.");
   var started=watch.Elapsed.TotalSeconds;var c=new CaptureJob{Path=i.Path,Name=i.Name,Surface=surface,Identity=identity,Original=i.Position,IconOffset=new Point(i.Center.X-i.Position.X,i.Center.Y-i.Position.Y),Desired=desired,Target=target,Parking=ParkingPoint(slot),Action=mode,Footprint=footprint,ChainCount=chain,Automatic=automatic,EscapeLoop=escape,AwaitDragEnd=held,Started=started,ParkDue=started+(held?.095:.015),Due=started+5.5};
   using var icon=Native.GetIcon(i.Path);captures.Add(c);PersistCaptures();
      c.EffectId=surface.View.Trigger(icon,surface.Local(from),surface.Local(new Point(target.X+i.Center.X-i.Position.X,target.Y+i.Center.Y-i.Position.Y)),mode!=CaptureMode.Recycle,i.IconSize);
   c.Started=watch.Elapsed.TotalSeconds;var timing=surface.View.Timing(c.EffectId);c.Arrival=c.Started+timing.Arrival;c.Due=c.Started+timing.Duration;
   Report((automatic?"Clearing effect circle: ":"Absorbing: ")+i.Name);return true;
  }catch(Exception ex){if(automatic)captureLoops.Block(i.Path,i.Position,geometry,watch.Elapsed.TotalSeconds);Report("Capture not started: "+i.Name+" | "+ex.Message);var failed=captures.Find(c=>Slots.Same(c.Path,i.Path)&&c.EffectId==0);if(failed!=null){captures.Remove(failed);PersistCaptures();}return false;}
 }
 void ClearCircle(double now){
  if(wallpaper==null||dot.Moving||radiusHandle.Moving||now<nextClearance||RecoveryBlocked())return;nextClearance=now+.65;if(!Native.ManualIcons())return;
  foreach(var w in Surfaces().Where(w=>w.Ready&&w.Config.HoleEnabled&&w.Config.CaptureEnabled&&(w.Config.Mode is CaptureMode.Eject or CaptureMode.Random)&&!w.View.Budget.Paused)){
   var inside=iconPositions.Where(i=>w.Bounds.Contains(i.Position)&&!OutsideFor(w,i.Position,CaptureFootprint(i,currentSpacing))&&!captures.Any(c=>Slots.Same(c.Path,i.Path))&&!captureLoops.Suppressed(i.Path,i.Position,CaptureGeometry(w))).ToArray();
   if(inside.Length==0)continue;
   bool changed=false;foreach(var i in inside){try{var selected=w.Config.Mode;var desired=selected==CaptureMode.Random?RandomDestination(w,i.Position,i.Path):i.Position;if(StartCapture(w,i,i.Center,selected,desired,false,true))changed=true;}catch(Exception ex){Report("Automatic capture skipped: "+ex.Message);}}
   if(changed)w.Publish();
  }
 }
 bool BeginCapture(Point pos,bool held){
  var w=gestureWallpaper;if(w==null||!w.Ready||!w.Config.HoleEnabled||candidates.Count==0||!w.Config.CaptureEnabled||RecoveryBlocked())return false;
  if(!Native.ManualIcons())throw new InvalidOperationException("Disable Auto arrange icons to capture desktop icons.");
  var batch=candidates.Where(i=>w.Bounds.Contains(i.Position)&&!captures.Any(c=>Slots.Same(c.Path,i.Path))).ToArray();if(batch.Length==0)return false;
  if(held&&!Native.CancelDesktopDrag())return false;
  var spacing=Native.Spacing();var anchor=batch.OrderBy(i=>Math.Abs(i.Position.X-origin.X)+Math.Abs(i.Position.Y-origin.Y)).First().Position;
  bool started=false;foreach(var i in batch){
   try{var mode=EffectiveAction(w.Config.Mode,i.Path);var desired=mode==CaptureMode.Eject?Slots.Mirror(w.WorkingArea,i.Position,spacing):mode==CaptureMode.Random?RandomDestination(w,i.Position,i.Path):i.Position;
   started|=StartCapture(w,i,new Point(pos.X+i.Position.X-anchor.X,pos.Y+i.Position.Y-anchor.Y),mode,desired,held,false);}catch(Exception ex){Report("Capture not started: "+i.Name+" | "+ex.Message);}
  }
  if(started){w.Publish();gestureConsumed=true;candidates.Clear();}return started;
 }
 void OnArrival(Wallpaper w,long id){var c=captures.Find(v=>v.Surface==w&&v.EffectId==id);if(c!=null&&!c.Landed&&c.Action!=CaptureMode.Recycle&&watch.Elapsed.TotalSeconds>=c.Arrival-.10)c.ArrivalReported=true;}
 void RevokeRecycleJobs(){foreach(var c in captures)if(!c.Landed&&c.Action==CaptureMode.Recycle)c.ConsentRevoked=true;}
 void FinishCapture(CaptureJob c){
  var w=c.Surface;if(w.Disposed)throw new InvalidOperationException("Capture display unavailable.");
  if(c.Action==CaptureMode.Recycle){if(c.ConsentRevoked||!w.Config.HoleEnabled||!w.Config.CaptureEnabled||w.Config.Mode!=CaptureMode.Recycle||c.Identity==null||FileIdentity.Read(c.Path)!=c.Identity)throw new InvalidOperationException("Recycle authorization or file identity changed; restoring icon.");if(!Native.Recycle(c.Path,Handle))throw new InvalidOperationException("Recycle failed.");c.Landed=true;c.Parked=false;PersistCaptures();Report("Recycled: "+c.Name);}
  else{
   if(!AllowedDestination(c,c.Target)||!Slots.Free(c.Target,Occupied(c.Path),c.Path,Native.Spacing()))c.Target=AllocateIcon(w,c.Desired,c.Path,c.Footprint,c.EscapeLoop?24:8,c.EscapeLoop,c.Automatic?c.Original:null);
   var actual=Slots.Place(c.Path,c.Desired,c.Target,()=>Occupied(c.Path),p=>AllowedDestination(c,p),w.WorkingArea);
   var measured=Native.Items(includeBounds:true).FirstOrDefault(i=>Slots.Same(i.Path,c.Path));
   if(measured!=null){c.Footprint=CaptureFootprint(measured,Native.Spacing());
    if(!AllowedDestination(c,actual)){var safe=AllocateIcon(w,actual,c.Path,c.Footprint,24,true,actual);actual=Slots.Place(c.Path,safe,safe,()=>Occupied(c.Path),p=>OutsideFor(w,p,c.Footprint,24),w.WorkingArea);}
   }
   c.Target=actual;
   var settled=Native.Items(includeBounds:true).FirstOrDefault(i=>Slots.Same(i.Path,c.Path));
   if(settled!=null){c.Target=actual=settled.Position;c.IconOffset=new Point(settled.Center.X-actual.X,settled.Center.Y-actual.Y);}
   captureLoops.Record(c.Path,actual,CaptureGeometry(w),watch.Elapsed.TotalSeconds,c.ChainCount);
   w.View.Land(c.EffectId,w.Local(new Point(actual.X+c.IconOffset.X,actual.Y+c.IconOffset.Y)));Report((c.Action==CaptureMode.VisualOnly?"Returned: ":"Ejected: ")+c.Name+" | Destination: "+actual);}
 }
 void AdvanceCaptures(double now,bool released){
  if(wallpaper==null||captures.Count==0)return;bool changed=false;
  foreach(var c in captures.ToArray()){
   var w=c.Surface;try{
    if(!c.Landed&&!c.RecoverOnly&&c.Action==CaptureMode.Recycle&&(c.ConsentRevoked||!w.Config.CaptureEnabled||!w.Config.HoleEnabled||w.Config.Mode!=CaptureMode.Recycle))throw new InvalidOperationException("Recycle permission withdrawn.");
    if(c.Landed){if(now>=c.Due){captures.Remove(c);w.View.Complete(c.EffectId);changed=true;}continue;}if(c.RecoverOnly){if(!RecoveryRetryDue(c.RecoverOnly,now,c.Due))continue;try{if(!RestoreIcon(c.Path,c.Original))throw new InvalidOperationException("Recovery pending.");captures.Remove(c);PersistCaptures();changed=true;}catch(Exception ex){if(!captures.Contains(c))captures.Add(c);c.Due=now+5;Report("Recovery retained: "+ex.Message);}continue;}if(!Screen.AllScreens.Any(m=>m.DeviceName==w.Device&&m.Bounds==w.Bounds))throw new InvalidOperationException("Capture monitor disconnected or changed.");if(!c.Parked&&now>=c.ParkDue){if(c.AwaitDragEnd&&Native.DesktopDragStillCaptured()){if(now-c.Started<.85)continue;throw new InvalidOperationException("Explorer drag cancellation not confirmed.");}c.AwaitDragEnd=false;if(!Native.Position(c.Path,c.Parking)||!IsParked(c.Path,c.Parking))throw new InvalidOperationException("Explorer could not hide icon.");c.Parked=true;Report("Icon hidden: "+c.Name);}
    if(c.Parked&&released&&!IsParked(c.Path,c.Parking)){if(!Native.Position(c.Path,c.Parking)||!IsParked(c.Path,c.Parking))throw new InvalidOperationException("Could not maintain hidden icon.");}
    if(c.Parked&&c.Action!=CaptureMode.Recycle&&c.Action!=CaptureMode.VisualOnly&&!sliderDragging&&!sliders.Any(b=>b.Dragging)&&now-lastSliderChange>=.18&&(!c.Retargeted&&now-c.Started>=3.05||!AllowedDestination(c,c.Target)||now>=c.Arrival-.22&&now<c.Arrival-.15)){c.Retargeted=true;if(!AllowedDestination(c,c.Target)||!Slots.Free(c.Target,Occupied(c.Path),c.Path,Native.Spacing())){c.Target=AllocateIcon(w,c.Desired,c.Path,c.Footprint,c.EscapeLoop?24:8,c.EscapeLoop,c.EscapeLoop?c.Original:null);w.View.SetExit(c.EffectId,w.Local(new Point(c.Target.X+c.IconOffset.X,c.Target.Y+c.IconOffset.Y)));changed=true;}}
        if(c.Parked&&c.Arrival<c.Due&&(c.ArrivalReported&&now>=c.Arrival-.05||now>=c.Arrival+.10)){
     FinishCapture(c);c.Landed=true;c.Parked=false;PersistCaptures();changed=true;
     // Keep the visual event alive for the final dissipating trail, but never park the real icon again.
    }else if(c.Parked&&now>=c.Due){FinishCapture(c);captures.Remove(c);w.View.Complete(c.EffectId);PersistCaptures();changed=true;}
   }catch(Exception ex){
    Report("Capture failed: "+c.Name+" | "+ex.Message);if(c.Automatic)captureLoops.Block(c.Path,c.Original,CaptureGeometry(w),now);
    try{if(!Native.Items().Any(i=>Slots.Same(i.Path,c.Path))||!RestoreIcon(c.Path,c.Original))throw new Exception("Restore failed.");captures.Remove(c);PersistCaptures();}
    catch(Exception recovery){if(!captures.Contains(c))captures.Add(c);Report("Recovery retained: "+recovery.Message);c.RecoverOnly=true;c.Due=now+5;w.View.Complete(c.EffectId);changed=true;continue;}
    w.View.Complete(c.EffectId);changed=true;
   }
  }if(changed)foreach(var w in Surfaces())w.Publish();
 }
 internal static bool SegmentEntry(Point a,Point b,PointF c,float r,out Point hit){hit=b;double dx=b.X-a.X,dy=b.Y-a.Y,ox=a.X-c.X,oy=a.Y-c.Y,A=dx*dx+dy*dy,B=2*(ox*dx+oy*dy),C=ox*ox+oy*oy-r*r;if(C<=0){hit=a;return true;}if(A<.001)return false;double d=B*B-4*A*C;if(d<0)return false;double t=(-B-Math.Sqrt(d))/(2*A);if(t<0||t>1)return false;hit=new((int)Math.Round(a.X+t*dx),(int)Math.Round(a.Y+t*dy));return true;}
 void StartGesture(Point pos,bool desktop){
  Reset();origin=lastPoint=pos;gestureWallpaper=SurfaceAt(pos);startedOnDesktop=desktop&&gestureWallpaper?.Config.CaptureEnabled==true&&gestureWallpaper.Config.HoleEnabled&&gestureWallpaper.Ready;action=gestureWallpaper?.Config.Mode??CaptureMode.VisualOnly;if(!startedOnDesktop)return;
  if(iconPositions.Count==0)RefreshIconPositions();var spacing=Native.Spacing();sourceAtDown=HitIcon(iconPositions,pos,spacing);var exact=Native.DesktopIconHit(pos,out var key);if(exact==true&&key!=null){sourceAtDown=iconPositions.FirstOrDefault(i=>Slots.Same(i.Path,key))??Native.Items(includeBounds:true).FirstOrDefault(i=>Slots.Same(i.Path,key));}
  // If a whole fast gesture is already queued, Explorer may have moved the item at release.
  // Only use the conservative cached icon footprint in that case, not empty grid cells.
  if(sourceAtDown==null&&key==null){RefreshIconPositions();sourceAtDown=HitIcon(iconPositions,pos,spacing);}
  originHit=sourceAtDown!=null&&(exact!=false||((Native.GetAsyncKeyState(1)&0x8000)==0&&!sourceAtDown.Bounds.IsEmpty&&sourceAtDown.Bounds.Contains(pos)&&action!=CaptureMode.Recycle));
 }
 void TraceGesture(Point pos){
  var w=gestureWallpaper;if(!startedOnDesktop||!originHit||gestureConsumed||cancelled||w==null)return;
  if((Native.GetAsyncKeyState(27)&0x8000)!=0){cancelled=true;return;}
  bool crossed=SegmentEntry(w.Local(lastPoint),w.Local(pos),w.View.Center,w.View.Radius,out var entry);lastPoint=pos;
  dragDistanceReached|=Math.Abs(pos.X-origin.X)+Math.Abs(pos.Y-origin.Y)>5;if(crossed&&dragDistanceReached&&firstEntry==null)firstEntry=w.Global(entry);
 }
 void TryGesture(Point pos,bool held,bool force){
  var w=gestureWallpaper;if(!startedOnDesktop||!originHit||gestureConsumed||cancelled||w==null||!firstEntry.HasValue)return;
  SelectCandidate(pos,force||firstEntry.HasValue);if(candidates.Count==0)return;
  // A fast path may already be beyond the circle; the captured intersection remains authoritative.
  // Desktop origin plus a desktop-visible crossing excludes drags over unrelated app windows.
  if(!Native.DesktopForeground()&&!Native.DesktopPoint(firstEntry.Value))return;if(!held&&!Native.DesktopPoint(pos)&&!Native.DesktopForeground())return;
  BeginCapture(w.View.Within(w.Local(pos))?pos:firstEntry.Value,held);
 }
 void TrackDrag(){
  bool down=(Native.GetAsyncKeyState(1)&0x8000)!=0;Point pos=Cursor.Position;double now=watch.Elapsed.TotalSeconds;
  var samples=mouseTrace.Drain(out bool lost);foreach(var sample in samples)if(sample.Message==0x201)devour?.RockDepthClick(sample.Position);if(!down&&!wasDown)RetryPendingRecovery(Environment.TickCount64);
  if(wallpaper==null){Reset();wasDown=down;return;}
  AdvanceCaptures(now,!down&&wasDown);ServiceDevourRequest();
  if(!Surfaces().Any(w=>w.Config.CaptureEnabled&&w.Config.HoleEnabled)&&!recycleLayer.Dragging){if(NeedsIconInventory()&&now>=nextSnapshot&&!down)RefreshIconPositions();if(wasDown||gestureWallpaper!=null)Reset();wasDown=down;return;}
  if(devour?.Busy==true||devourQueued||sliderDragging||sliders.Any(b=>b.Dragging)||now-lastSliderChange<.18||dot.Moving||radiusHandle.Moving){Reset();wasDown=down;return;}
  if(lost){Reset();Report("Mouse trace overflow; gesture safely discarded.");}
  if(!down&&!wasDown&&samples.Count==0&&now>=nextSnapshot){if(NeedsIconInventory()) {RefreshIconPositions();ClearCircle(now);}else nextSnapshot=now+.65;}
  if(mouseTrace.Ready&&!lost){
   foreach(var sample in samples){
    if(sample.Message==0x201){StartGesture(sample.Position,sample.DesktopStart);wasDown=true;}
    else if(sample.Message==0x200){if(wasDown)TraceGesture(sample.Position);}
    else if(sample.Message==0x202){if(wasDown){TraceGesture(sample.Position);TryGesture(sample.Position,false,true);}Reset();wasDown=false;nextSnapshot=0;nextClearance=0;}
   }
   if(down&&wasDown){TraceGesture(pos);TryGesture(pos,true,false);}
   // If a hook was installed mid-gesture, fall back to polling only for that transition.
   if(down&&!wasDown){StartGesture(pos,Native.DesktopPoint(pos));wasDown=true;}
   if(!down&&wasDown){TraceGesture(pos);TryGesture(pos,false,true);Reset();wasDown=false;nextSnapshot=0;nextClearance=0;}
  }else{
   if(down&&!wasDown)StartGesture(pos,Native.DesktopPoint(pos));
   if(down||wasDown){TraceGesture(pos);TryGesture(pos,down,!down);}
   if(!down&&wasDown){Reset();nextSnapshot=0;nextClearance=0;}wasDown=down;
  }
 }
 void FinishClosing(CloseReason reason){if(closing)return;closing=true;ClearModeHotkeys();studioWindow?.Close();cancelShortcutRecording?.Invoke();preserveFallback=updating||(cfg.StartAtSignIn&&DesktopIntegration.StartupAllowed&&reason==CloseReason.WindowsShutDown);if(escapeRegistered){UnregisterHotKey(Handle,DevourEscapeId);escapeRegistered=false;}poll.Stop();save.Stop();mouseTrace.Dispose();windowClose?.Dispose();StopWallpaper();recycleLayer.Dispose();if(!auditMode&&!preserveFallback)try{DesktopIntegration.SetRecycle(false);Report("Original Recycle Bin icon restored on exit.");}catch(Exception ex){Report("Recycle Bin exit restore: "+ex.Message);}devour?.Dispose();overlay.Dispose();dot.Dispose();radiusHandle.Dispose();updater.Dispose();tray.Visible=false;tray.Dispose();cfg.Save();}
 protected override void OnFormClosing(FormClosingEventArgs e){if(!queryingSession)FinishClosing(e.CloseReason);base.OnFormClosing(e);}
}
static class Program {
 internal static string DataRoot {get;private set;}=AppContext.BaseDirectory;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint RegisterWindowMessage(string name);
 internal static readonly uint SetupCloseMessage=RegisterWindowMessage("SingularityDesktop.GracefulUpdate.v1");
  internal static EventWaitHandle UpdateSignal=null!;
 internal static void LogUnhandled(string source,Exception? error){try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),DateTime.Now.ToString("HH:mm:ss")+" "+source+": "+error+Environment.NewLine);}catch{}}
 [STAThread] static void Main(string[] args){
 DataRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Singularity","Settings");Directory.CreateDirectory(DataRoot);
 AppDomain.CurrentDomain.UnhandledException+=(s,e)=>LogUnhandled("Unhandled runtime failure",e.ExceptionObject as Exception);
 TaskScheduler.UnobservedTaskException+=(s,e)=>{LogUnhandled("Unobserved background task failure",e.Exception);e.SetObserved();};
 if(args.Contains("--startup"))LogUnhandled("Automatic startup: managed entry reached",null);ApplicationConfiguration.Initialize();if(args.Length==2&&args[0]=="--audit-native-cinematic"){Environment.ExitCode=NativeDevourAudit.Run(args[1]);return;}if(args.Length==2&&args[0]=="--devour-mute-guard"){try{DevourMuteLease.RunGuard(args[1]);}catch{}return;}
 if(args.Length==2&&args[0]=="--recycle-widget-guard"){try{RecycleVisibilityLease.RunGuard(args[1]);}catch{}return;}
Config? initialConfig=null;
if(!args.Contains("--after-update")&&!args.Contains("--after-update-hidden")&&!args.Contains("--uninstall-cleanup")&&!args.Contains("--configure-startup-on")&&!args.Contains("--configure-startup-off")&&Mutex.TryOpenExisting("SingularityDesktop-Setup-v1",out var setup)){setup.Dispose();return;}
 if(args.Contains("--startup"))LogUnhandled("Automatic startup process entered",null);using var mutex=new Mutex(true,"SingularityInteractiveDesktop-v3",out bool fresh);if(!fresh){if(args.Contains("--startup"))LogUnhandled("Automatic startup skipped: existing instance",null);if(args.Contains("--uninstall-cleanup")||args.Contains("--configure-startup-on")||args.Contains("--configure-startup-off"))Environment.ExitCode=1;return;}
if(args.Contains("--startup")){try{if(!DesktopIntegration.StartupAllowed||!(initialConfig=Config.Load()).StartAtSignIn){LogUnhandled("Automatic startup skipped: opt-in or Windows approval absent",null);return;}LogUnhandled("Automatic startup accepted",null);}catch(Exception ex){LogUnhandled("Automatic startup permission check failed",ex);return;}}
 if(args.Contains("--startup")&&initialConfig!=null){EarlyWallpaper.Start(initialConfig);WallpaperCompetition.Start();}
 try{DevourMuteLease.RestoreStale();}catch(Exception ex){try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Devour audio recovery: "+ex.Message+Environment.NewLine);}catch{}}
 try{RecycleVisibilityLease.RestoreStale();}catch(Exception ex){try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Recycle widget recovery: "+ex.Message+Environment.NewLine);}catch{}}
 if(args.Contains("--uninstall-cleanup")){
  foreach(Action cleanup in new Action[]{DevourMuteLease.RestoreStale,RecycleVisibilityLease.RestoreStale,()=>MainForm.Recover(),()=>DesktopIntegration.SetStartup(false),()=>DesktopIntegration.SetRecycle(false),DesktopIntegration.RestoreFallback}){
   try{cleanup();}catch(Exception e){try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Uninstall cleanup: "+e+Environment.NewLine);}catch{}Environment.ExitCode=1;}
  }
  if(File.Exists(Path.Combine(DataRoot,"devour-mute-lease.json"))||File.Exists(Path.Combine(DataRoot,"recycle-widget-lease.json"))||File.Exists(Path.Combine(DataRoot,"parked-icon.json")))Environment.ExitCode=1;return;
 }
 if(args.Contains("--configure-startup-on")||args.Contains("--configure-startup-off")){
  // Setup has already obtained the user's explicit consent and stopped the prior process.
  bool enabled=args.Contains("--configure-startup-on"),previous=DesktopIntegration.StartupEnabled;
  try{var c=Config.Load();DesktopIntegration.SetStartup(enabled);c.StartAtSignIn=enabled;c.Save();
   File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Installer startup preference: "+(enabled?"enabled":"disabled")+Environment.NewLine);
  }catch(Exception ex){try{DesktopIntegration.SetStartup(previous);}catch{}try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Startup configuration failed: "+ex.Message+Environment.NewLine);}catch{}Environment.ExitCode=1;}return;
 }
 using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,"SingularityDesktop.UpdateRequest.v2");UpdateSignal=signal;try{Application.Run(new MainForm(startup:args.Contains("--startup")||args.Contains("--after-update-hidden"),initial:initialConfig));}catch(Exception ex){EarlyWallpaper.Cancel();WallpaperCompetition.Stop(true);try{File.AppendAllText(Path.Combine(DataRoot,"activity.log"),"Startup failed: "+ex.Message+Environment.NewLine);}catch{}MessageBox.Show("Singularity could not start safely. "+ex.Message,"Singularity",MessageBoxButtons.OK,MessageBoxIcon.Error);Environment.ExitCode=1;}}
}
