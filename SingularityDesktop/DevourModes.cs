using System.Runtime.InteropServices;
namespace SingularityDesktop;
public enum DevourMode { Classic=0, Shutdown=1, Privacy=4 } // Legacy Privacy value: deserialize old settings only.
public sealed record DevourBinding(uint Modifier,int Key);
internal static class DevourModes {
 internal static Dictionary<DevourMode,DevourBinding> DefaultBindings()=>new(){[DevourMode.Classic]=new(2,0x44)};
 internal static bool ValidBinding(DevourMode mode,DevourBinding b)=>(mode==DevourMode.Classic||mode==DevourMode.Shutdown)&&Config.ValidShortcut(b.Modifier,b.Key);
 internal static string Label(DevourMode mode)=>mode.ToString();
 internal static string Description(DevourMode mode)=>mode switch{

  DevourMode.Shutdown=>"Absorption, final explosion, then graceful shutdown.", _=>"Original cinematic absorption and rebirth."
 };
 internal static Dictionary<DevourMode,DevourBinding> Normalize(Dictionary<DevourMode,DevourBinding>? values){
  var result=new Dictionary<DevourMode,DevourBinding>();var used=new HashSet<(uint,int)>();
  foreach(var pair in (values??new()).OrderBy(p=>p.Key))
   if(Enum.IsDefined(pair.Key)&&pair.Value!=null&&ValidBinding(pair.Key,pair.Value)&&used.Add((pair.Value.Modifier,pair.Value.Key)))result[pair.Key]=pair.Value;
  return result;
 }
 internal static readonly Guid ConsoleDisplayState=new("6fe69556-704a-47a0-8f24-c28d936fda47");
 [DllImport("user32.dll",SetLastError=true)]internal static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient,ref Guid setting,uint flags);
 [DllImport("user32.dll")]internal static extern bool UnregisterPowerSettingNotification(IntPtr registration);
 [DllImport("wtsapi32.dll",SetLastError=true)]internal static extern bool WTSRegisterSessionNotification(IntPtr handle,uint flags);
 [DllImport("wtsapi32.dll")]internal static extern bool WTSUnRegisterSessionNotification(IntPtr handle);
}
