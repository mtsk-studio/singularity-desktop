using System.Diagnostics;
namespace SingularityDesktop;
internal static class WallpaperCompetition{
 static readonly object gate=new();
 static readonly Dictionary<int,(string Path,DateTime Started,long Checked)> stopped=new();
 static System.Threading.Timer? timer;
 static int running;
 static volatile bool active;static long lastForced,activeSince;
 internal static void Start(){if(active)return;lock(gate){if(!active){activeSince=Environment.TickCount64;lastForced=0;}active=true;timer??=new System.Threading.Timer(_=>Scan(),null,0,750);}}
 internal static void Reassert(){long now=Environment.TickCount64;if(active&&now-Interlocked.Read(ref lastForced)>=3000){Interlocked.Exchange(ref lastForced,now);ThreadPool.QueueUserWorkItem(_=>Scan(true));}}
 static void Scan(bool force=false){
  if(Interlocked.Exchange(ref running,1)!=0)return;
  try{
   lock(gate){
    if(!active)return;
    using var self=Process.GetCurrentProcess();int session=self.SessionId;
    foreach(string name in new[]{"wallpaper32","wallpaper64"}){
     foreach(var proc in Process.GetProcessesByName(name))using(proc){
      try{
       if(proc.SessionId!=session||proc.HasExited)continue;
       string? path=proc.MainModule?.FileName;
       if(path==null||!string.Equals(Path.GetFileName(Path.GetDirectoryName(path)),"wallpaper_engine",StringComparison.OrdinalIgnoreCase))continue;
       DateTime started=proc.StartTime;
       if(stopped.TryGetValue(proc.Id,out var prior)&&prior.Started==started&&!force&&Environment.TickCount64-prior.Checked<(Environment.TickCount64-activeSince<20000?1500:15000))continue;
       bool initial=!stopped.TryGetValue(proc.Id,out var known)||known.Started!=started;
       if(initial||force)Command(path,"pause");
       if(Command(path,"stop")){bool first=!stopped.ContainsKey(proc.Id);stopped[proc.Id]=(path,started,Environment.TickCount64);if(first||force)Program.LogUnhandled("Wallpaper Engine stop command acknowledged (PID "+proc.Id+")",null);}
      }catch(Exception ex){Program.LogUnhandled("Wallpaper competitor check",ex);}
     }
    }
   }
  }finally{Volatile.Write(ref running,0);}
 }
 static bool Command(string path,string verb){
  try{using var proc=Process.Start(new ProcessStartInfo(path,"-control "+verb){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(path)!});return proc!=null&&proc.WaitForExit(2500)&&proc.ExitCode==0;}catch(Exception ex){Program.LogUnhandled("Wallpaper Engine "+verb,ex);return false;}
 }
 internal static void Stop(bool resume){
  lock(gate){
   active=false;timer?.Dispose();timer=null;
   if(resume)foreach(var (pid,info) in stopped)try{using var proc=Process.GetProcessById(pid);if(!proc.HasExited&&proc.StartTime==info.Started&&string.Equals(proc.MainModule?.FileName,info.Path,StringComparison.OrdinalIgnoreCase)){Command(info.Path,"play");Program.LogUnhandled("Wallpaper Engine playback released",null);}}catch{}
   stopped.Clear();
  }
 }
}
