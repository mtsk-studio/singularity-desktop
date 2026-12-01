namespace SingularityDesktop;

// The Windows host is independent of rendering technology. All backends
// must preserve the same lifecycle, capture and interaction contracts.
internal interface IWallpaperRenderer:IDisposable {
 bool Ready{get;}
 string RenderStatus{get;}
 string ActiveAdapter{get;}
 string GpuDetails{get;}
 Task StartAsync();
 void Publish(string stateJson);
 void Park();
 void Resume();
 Task SetDevourHoleHidden(bool hidden);
 Task<string?> TakeDevourRocks();
 Task<string?> TakeDevourDisc();
 Task<string?> TakeDevourMatter();
 Task ReturnDevourRocks(string? state);
 Task UnpinDevourRocks();
}