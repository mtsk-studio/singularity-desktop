using System.Diagnostics;
namespace SingularityDesktop;

internal enum ShutdownIntent { None, ConfirmedPowerOff }
internal static class ShutdownDevour {
 internal static bool ShouldPowerOff(ShutdownIntent intent,bool finished,bool isolated)=>intent==ShutdownIntent.ConfirmedPowerOff&&finished&&!isolated;
 internal static int Duration(int value)=>Math.Clamp(value,4,15);
 internal static ProcessStartInfo Command(){
  var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe")){UseShellExecute=false,CreateNoWindow=true};
  start.ArgumentList.Add("/s");start.ArgumentList.Add("/t");start.ArgumentList.Add("0");return start;
 }
 internal static void RequestPowerOff(){
  using var process=Process.Start(Command())??throw new IOException("Could not start Windows shutdown.");
 }
}