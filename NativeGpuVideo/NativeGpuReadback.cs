using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;
namespace Singularity.NativeGpuVideo;
internal static class NativeGpuReadback{
 internal static byte[] Png(ID3D11Device dev,ID3D11DeviceContext ctx,ID3D11Texture2D source,bool alpha=false,bool premultiplied=false){
  var desc=source.Description;int w=(int)desc.Width,h=(int)desc.Height;
  if(desc.Format is not (Format.B8G8R8A8_UNorm or Format.R8G8B8A8_UNorm))throw new InvalidOperationException("Unsupported readback format");
  using var staging=dev.CreateTexture2D(new Texture2DDescription(desc.Format,desc.Width,desc.Height,1,1,BindFlags.None,ResourceUsage.Staging,CpuAccessFlags.Read));
  ctx.CopyResource(staging,source);
  using var bitmap=new Bitmap(w,h,alpha?PixelFormat.Format32bppArgb:PixelFormat.Format32bppRgb);
  var bits=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,bitmap.PixelFormat);
  try{
   ctx.Map(staging,0,MapMode.Read,Vortice.Direct3D11.MapFlags.None,out var mapped).CheckError();
   try{
    var row=new byte[w*4];
    for(int y=0;y<h;y++){
     Marshal.Copy(IntPtr.Add(mapped.DataPointer,(int)(y*mapped.RowPitch)),row,0,row.Length);
     for(int x=0;x<row.Length;x+=4){
      if(desc.Format==Format.R8G8B8A8_UNorm)(row[x],row[x+2])=(row[x+2],row[x]);
      if(!alpha)row[x+3]=255;else if(premultiplied&&row[x+3]>0&&row[x+3]<255){int a=row[x+3];for(int k=0;k<3;k++)row[x+k]=(byte)Math.Clamp((row[x+k]*255+a/2)/a,0,255);}
     }
     Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
    }
   }finally{ctx.Unmap(staging,0);}
  }finally{bitmap.UnlockBits(bits);}
  using var ms=new MemoryStream();bitmap.Save(ms,ImageFormat.Png);return ms.ToArray();
 }
}