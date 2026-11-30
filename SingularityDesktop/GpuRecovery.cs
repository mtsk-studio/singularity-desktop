using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace SingularityDesktop;
internal static class GpuRecovery {
 static string Folder=>Path.Combine(Program.DataRoot,"GraphicsRecovery");
 static string PathFor(string device)=>Path.Combine(Folder,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(device)))+".json");
 internal static void Set(string device,string renderer){
  if(renderer is not ("procedural" or "auto")){Clear(device);return;}
  Directory.CreateDirectory(Folder);var p=PathFor(device);File.WriteAllText(p+".tmp",JsonSerializer.Serialize(device));File.Move(p+".tmp",p,true);
 }
 internal static void Clear(string device){var p=PathFor(device);if(File.Exists(p))File.Delete(p);}
 internal static void Restore(Config c){
  if(!Directory.Exists(Folder))return;bool changed=false;var consumed=new List<string>();
  foreach(var p in Directory.GetFiles(Folder,"*.json")){
   try{var device=JsonSerializer.Deserialize<string>(File.ReadAllText(p));if(device==null)continue;
    if(device==Screen.PrimaryScreen?.DeviceName){if(c.Renderer is "auto" or "procedural"){c.Renderer="video";c.Quality="1080p";changed=true;}}
    else if(c.DisplayProfiles.TryGetValue(device,out var profile)&&profile.Renderer is "auto" or "procedural"){profile.Renderer="video";profile.Quality="1080p";changed=true;}
    consumed.Add(p);
   }catch{}
  }
  if(changed){c.Save();try{File.AppendAllText(Path.Combine(Program.DataRoot,"activity.log"),"Graphics safety: unclean GPU session recovered to Video / 1080p."+Environment.NewLine);}catch{}}foreach(var p in consumed)try{File.Delete(p);}catch{}
 }
}