using System.Runtime.InteropServices;
namespace SingularityDesktop;
internal readonly record struct RenderBudget(int Fps,bool Paused,bool BatteryRestricted);
internal static class PerformancePolicy {
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out Native.Rect rect,int size);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")]static extern int GetWindowRgn(IntPtr h,IntPtr region);
 [DllImport("gdi32.dll")]static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr p);
 [DllImport("user32.dll")]static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out uint flags);
 public static RenderBudget Calculate(Config c,Rectangle screen,bool interaction,bool devour){
  var power=SystemInformation.PowerStatus;
  var budget=Determine(c,LowBattery(power.PowerLineStatus,power.BatteryLifePercent,power.BatteryChargeStatus),IsFullscreen(screen),interaction,devour);
  var device=Screen.FromRectangle(screen).DeviceName;var hz=DisplayRefresh.Hz(device);
  var memory=GraphicsAdapters.AutoMemory(GraphicsAdapters.Resolve(c.GpuAdapter,device),device);
  int fps=DisplayRefresh.Effective(c.Fps,hz,memory);return budget with {Fps=budget.BatteryRestricted?Math.Min(15,fps):fps};
 }
 internal static bool LowBattery(PowerLineStatus line,float remaining,BatteryChargeStatus status)=>
  line==PowerLineStatus.Offline && (remaining is >=0 and <=.20f ||
   status!=BatteryChargeStatus.Unknown && (status&(BatteryChargeStatus.Low|BatteryChargeStatus.Critical))!=0);
 internal static RenderBudget Determine(Config c,bool lowBattery,bool fullscreen,bool interaction,bool devour){
  bool battery=c.BatterySaver&&lowBattery;bool paused=devour||(!interaction&&fullscreen);
  int fps=c.Fps==0?30:c.Fps;return new(battery?Math.Min(15,fps):fps,paused,battery);
 }
 // Subtract actual opaque rectangular coverage in z-order. A one-pixel gap keeps
 // rendering alive. Rounded, layered and cloaked windows are treated conservatively.
 public static bool IsFullscreen(Rectangle screen){
  var regions=new List<Rectangle>();var desktopOwner=Native.GetParent(Native.GetParent(Native.ListView()));
  Native.EnumWindows((h,l)=>{
   var cls=Native.Class(h);
   if(h==desktopOwner&&Native.IsWindowVisible(h))return false;if(cls is "Progman" or "WorkerW" or "SHELLDLL_DefView")return true;
   if(cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"||!Native.IsWindowVisible(h)||IsIconic(h))return true;
   if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0&&cloaked!=0)return true;
   int ex=Native.GetWindowLong(h,-20);if((ex&0x20)!=0)return true;
   if((ex&0x80000)!=0&&(!GetLayeredWindowAttributes(h,out _,out byte a,out uint flags)||(flags&1)!=0||((flags&2)!=0&&a<255)))return true;
   Native.Rect r;if(DwmGetWindowAttribute(h,9,out r,Marshal.SizeOf<Native.Rect>())!=0&&!Native.GetWindowRect(h,out r))return true;
   var rect=Rectangle.Intersect(screen,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));if(rect.IsEmpty)return true;
   var region=CreateRectRgn(0,0,0,0);try{if(region!=IntPtr.Zero&&GetWindowRgn(h,region)==3)return true;}finally{if(region!=IntPtr.Zero)DeleteObject(region);}
   // Nonmaximized Win11 rounded windows may leave corners visible. Ignore a
   // conservative four-pixel margin unless the window truly spans the monitor.
   if(!Covers(screen,rect)){rect.Inflate(-4,-4);if(rect.Width<=0||rect.Height<=0)return true;}
   regions.Add(rect);return !Covered(screen,regions);
  },IntPtr.Zero);
  return Covered(screen,regions);
 }
 internal static bool Covers(Rectangle screen,Rectangle window)=>window.Left<=screen.Left&&window.Top<=screen.Top&&window.Right>=screen.Right&&window.Bottom>=screen.Bottom;
 internal static bool Covered(Rectangle screen,IEnumerable<Rectangle> rectangles){
  var remaining=new List<Rectangle>{screen};
  foreach(var r in rectangles){var next=new List<Rectangle>();foreach(var s in remaining){
   var i=Rectangle.Intersect(s,r);if(i.Width<=0||i.Height<=0){next.Add(s);continue;}
   void Add(int l,int t,int rr,int b){if(rr>l&&b>t)next.Add(Rectangle.FromLTRB(l,t,rr,b));}
   Add(s.Left,s.Top,s.Right,i.Top);Add(s.Left,i.Bottom,s.Right,s.Bottom);Add(s.Left,i.Top,i.Left,i.Bottom);Add(i.Right,i.Top,s.Right,i.Bottom);
  }remaining=next;if(remaining.Count==0)return true;if(remaining.Count>4096)return false;}
  return false;
 }
}