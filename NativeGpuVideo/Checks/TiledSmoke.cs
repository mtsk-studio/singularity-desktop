using System.Diagnostics;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;
namespace Singularity.NativeGpuVideo;
internal static class TiledSmoke{
 internal static int Run(string root,int size){
  D3D11CreateDevice(IntPtr.Zero,DriverType.Hardware,DeviceCreationFlags.BgraSupport,new[]{FeatureLevel.Level_11_1,FeatureLevel.Level_11_0},out ID3D11Device d,out _,out ID3D11DeviceContext c).CheckError();
  using(d)using(c)using(var layer=new NativeTiledGravity(d,c,root,size,224,720)){
   var s=SceneSettings.Benchmark(false,false) with{Renderer="procedural"};var clock=Stopwatch.StartNew();ID3D11ShaderResourceView? view=null;
   while(layer.Completed==0&&clock.Elapsed.TotalSeconds<90){view=layer.Render(s,clock.Elapsed.TotalSeconds,1);Thread.Sleep(8);}
   if(layer.Completed==0||view==null)throw new TimeoutException("Tiled frame incomplete at "+size);
   using var r=view.Resource;using var texture=r.QueryInterface<ID3D11Texture2D>();var png=NativeGpuReadback.Png(d,c,texture,true);using var ms=new MemoryStream(png);using var b=new Bitmap(ms);
   int lit=0;for(int y=0;y<b.Height;y+=8)for(int x=0;x<b.Width;x+=8){var p=b.GetPixel(x,y);if(p.A>0&&p.R+p.G+p.B>0)lit++;}
   if(lit<100)throw new InvalidOperationException("Tiled output blank");
   Console.WriteLine($"PASS: {size}x{size} tiled native frame downsampled to {b.Width}x{b.Height}, {clock.Elapsed.TotalSeconds:F2}s, {lit} lit samples.");
  }return 0;
 }
}
