using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
namespace SingularityDesktop;
internal sealed class CloseFrameStore:IDisposable {
 internal const int Width=656,Height=288,Count=144;
 readonly FileStream file;
 readonly long[] offsets=new long[Count];
 readonly int[] lengths=new int[Count];
 readonly byte[] pixels=new byte[Width*Height*4],packed;
 readonly Bitmap frame=new(Width,Height,PixelFormat.Format32bppPArgb);
 int current=-1;
 internal CloseFrameStore(string path){
  file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,FileOptions.RandomAccess);
  try{
   using var reader=new BinaryReader(file,System.Text.Encoding.UTF8,true);
   if(reader.ReadInt32()!=0x31464353||reader.ReadInt32()!=Width||reader.ReadInt32()!=Height||reader.ReadInt32()!=Count)throw new InvalidDataException("Invalid window-close frame archive.");
   for(int i=0;i<Count;i++){int n=reader.ReadInt32();if(n<=0||n>pixels.Length+65536||n>file.Length-file.Position)throw new InvalidDataException("Invalid frame length.");lengths[i]=n;offsets[i]=file.Position;file.Position+=n;}
   if(file.Position!=file.Length)throw new InvalidDataException("Unexpected frame archive trailing data.");
   packed=new byte[lengths.Max()];
  }catch{file.Dispose();frame.Dispose();throw;}
 }
 internal Bitmap Get(int index){
  if(index==current)return frame;
  if((uint)index>=Count)throw new ArgumentOutOfRangeException(nameof(index));
  file.Position=offsets[index];file.ReadExactly(packed.AsSpan(0,lengths[index]));
  using(var mem=new MemoryStream(packed,0,lengths[index],false))
  using(var zip=new DeflateStream(mem,CompressionMode.Decompress)){zip.ReadExactly(pixels);if(zip.ReadByte()!=-1)throw new InvalidDataException("Unexpected decoded frame size.");}
  var data=frame.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
  try{for(int y=0;y<Height;y++)Marshal.Copy(pixels,y*Width*4,IntPtr.Add(data.Scan0,y*data.Stride),Width*4);}
  finally{frame.UnlockBits(data);}
  current=index;return frame;
 }
 public void Dispose(){file.Dispose();frame.Dispose();}
}