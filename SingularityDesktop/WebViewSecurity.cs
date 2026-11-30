using Microsoft.Web.WebView2.Core;
namespace SingularityDesktop;
internal static class WebViewSecurity {
 internal static bool Allowed(string? uri){
  if(string.IsNullOrEmpty(uri))return false;
  if(uri.StartsWith("data:",StringComparison.OrdinalIgnoreCase))return true;
  if(uri.StartsWith("blob:https://singularity.local/",StringComparison.OrdinalIgnoreCase))return true;
  return Uri.TryCreate(uri,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.IdnHost.Equals("singularity.local",StringComparison.OrdinalIgnoreCase)&&u.IsDefaultPort&&string.IsNullOrEmpty(u.UserInfo);
 }
 internal static void Apply(CoreWebView2 core,CoreWebView2Environment env){
  core.Settings.AreHostObjectsAllowed=false;
  core.Settings.IsPasswordAutosaveEnabled=false;
  core.Settings.IsGeneralAutofillEnabled=false;
  core.NewWindowRequested+=(s,e)=>e.Handled=true;
  core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
  core.DownloadStarting+=(s,e)=>{e.Cancel=true;e.Handled=true;};
  core.FrameNavigationStarting+=(s,e)=>{if(!Allowed(e.Uri))e.Cancel=true;};
  core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
  core.WebResourceRequested+=(s,e)=>{if(!Allowed(e.Request.Uri))e.Response=env.CreateWebResourceResponse(null,403,"Blocked","Cache-Control: no-store");};
 }
}
