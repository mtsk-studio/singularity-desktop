using System.Runtime.InteropServices;
namespace SingularityDesktop;
public enum DevourMode { Classic=0, Privacy=4 }
public sealed record DevourBinding(uint Modifier,int Key);
internal static class DevourModes {
 internal static Dictionary<DevourMode,DevourBinding> DefaultBindings()=>new(){[DevourMode.Classic]=new(2,0x44)};
 internal static bool ValidBinding(DevourMode mode,DevourBinding b)=>Enum.IsDefined(mode)&&Config.ValidShortcut(b.Modifier,b.Key);
 internal static string Label(DevourMode mode)=>mode.ToString();
 internal static string Description(DevourMode mode)=>mode switch{
  DevourMode.Privacy=>"Hide all displays; shortcut or Escape returns. Not a secure lock.",
  _=>"Original cinematic absorption and rebirth."
 };
 internal static Dictionary<DevourMode,DevourBinding> Normalize(Dictionary<DevourMode,DevourBinding>? values){
  var result=new Dictionary<DevourMode,DevourBinding>();var used=new HashSet<(uint,int)>();
  foreach(var pair in (values??new()).OrderBy(p=>p.Key))
   if(Enum.IsDefined(pair.Key)&&pair.Value!=null&&ValidBinding(pair.Key,pair.Value)&&used.Add((pair.Value.Modifier,pair.Value.Key)))result[pair.Key]=pair.Value;
  return result;
 }
 internal static int Duration(int seconds)=>Math.Clamp(seconds,1,12);
 internal static int IdleMinutes(int minutes)=>Math.Clamp(minutes,1,120);
 internal static uint InputTick { get { var info=new InputInfo{Size=(uint)Marshal.SizeOf<InputInfo>()};return GetLastInputInfo(ref info)?info.Time:unchecked((uint)Environment.TickCount); } }
 internal static uint IdleMilliseconds=>unchecked((uint)Environment.TickCount-InputTick);
 [StructLayout(LayoutKind.Sequential)]struct InputInfo{public uint Size,Time;}
 [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref InputInfo info);
 internal static readonly Guid ConsoleDisplayState=new("6fe69556-704a-47a0-8f24-c28d936fda47");
 [DllImport("user32.dll",SetLastError=true)]internal static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient,ref Guid setting,uint flags);
 [DllImport("user32.dll")]internal static extern bool UnregisterPowerSettingNotification(IntPtr registration);
 [DllImport("wtsapi32.dll",SetLastError=true)]internal static extern bool WTSRegisterSessionNotification(IntPtr handle,uint flags);
 [DllImport("wtsapi32.dll")]internal static extern bool WTSUnRegisterSessionNotification(IntPtr handle);
}
internal sealed class DevourModeSession(DevourMode mode,bool automatic=false) {
 internal DevourMode Mode{get;}=mode;
 internal bool Automatic{get;}=automatic;
 internal string Stage{get;private set;}="absorbing";
 internal string OnAbsorbed(){
  if(Stage!="absorbing")return "";
  Stage=Mode==DevourMode.Privacy?"privacy":"classic";return Stage;
 }
 internal string OnLock(){
  Stage="cancelled";return "cancel";
 }
 internal string OnInput(){
  if(Stage=="privacy"){Stage="returning";return "return";}
  return "";
 }
 internal void Cancel()=>Stage="cancelled";
}
