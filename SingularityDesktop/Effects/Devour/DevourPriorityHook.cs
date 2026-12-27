using System.Runtime.InteropServices;
namespace SingularityDesktop;
internal sealed class DevourPriorityHook:IDisposable {
 delegate IntPtr Hook(int code,IntPtr w,IntPtr l);
 readonly Hook callback;IntPtr handle;readonly Action<DevourMode> trigger;
 readonly Dictionary<DevourBinding,DevourMode> bindings=new();readonly HashSet<int> consumed=new();
 internal DevourPriorityHook(Action<DevourMode> trigger){this.trigger=trigger;callback=Receive;}
 internal bool Active=>handle!=IntPtr.Zero;
 internal bool SetBindings(IEnumerable<KeyValuePair<DevourMode,DevourBinding>> values){
  bindings.Clear();foreach(var p in values)if(DevourModes.ValidBinding(p.Key,p.Value))bindings[p.Value]=p.Key;
  if(bindings.Count==0){Dispose();return true;}
  if(handle==IntPtr.Zero)handle=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
  return Active;
 }
 internal bool Feed(uint modifier,int key,bool pressed,Action<DevourMode> dispatch){
  if(!pressed)return consumed.Remove(key);
  if(consumed.Contains(key))return true;
  if(!bindings.TryGetValue(new(modifier,key),out var mode))return false;
  consumed.Add(key);dispatch(mode);return true;
 }
 IntPtr Receive(int code,IntPtr w,IntPtr l){
  if(code>=0){
   int msg=(int)w;bool pressed=msg is 0x100 or 0x104;
   if(pressed||msg is 0x101 or 0x105){
    int key=Marshal.ReadInt32(l);
    // Never intercept injected events, protected locking, or modifier keys.
    if((Marshal.ReadInt32(l,8)&0x10)==0&&!ShortcutKeys.IsModifier(key)){
     bool held(int v)=>(GetAsyncKeyState(v)&0x8000)!=0;
     uint mod=ShortcutKeys.ModifierFromKeys(held(0x11),held(0x12),held(0x10),held(0x5B)||held(0x5C));
     if(Feed(mod,key,pressed,trigger))return (IntPtr)1;
    }
   }
  }
  return CallNextHookEx(handle,code,w,l);
 }
 public void Dispose(){var h=handle;handle=IntPtr.Zero;if(h!=IntPtr.Zero)UnhookWindowsHookEx(h);bindings.Clear();consumed.Clear();}
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int id,Hook callback,IntPtr module,uint thread);
 [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr w,IntPtr l);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int v);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandle(string? name);
}
