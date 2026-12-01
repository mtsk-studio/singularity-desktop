param([string]$Root=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
Add-Type -ReferencedAssemblies System.Drawing,System.IO.Compression -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
public static class PackCloseFrames{
 public static void Run(string input,string output){
 using(var atlas=new Bitmap(input))
 using(var f=File.Create(output))
 using(var writer=new BinaryWriter(f)){
 const int w=656,h=288,n=144;
 if(atlas.Width!=8*w||atlas.Height!=18*h)throw new InvalidDataException();
 writer.Write(0x31464353);writer.Write(w);writer.Write(h);writer.Write(n);
 var d=atlas.LockBits(new Rectangle(0,0,atlas.Width,atlas.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
 try{var raw=new byte[w*h*4];for(int i=0;i<n;i++){
 for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(d.Scan0,((i/8)*h+y)*d.Stride+(i%8)*w*4),raw,y*w*4,w*4);
 using(var m=new MemoryStream()){using(var zip=new DeflateStream(m,CompressionLevel.Optimal,true))zip.Write(raw,0,raw.Length);var b=m.ToArray();writer.Write(b.Length);writer.Write(b);}
 }}finally{atlas.UnlockBits(d);}
 }
 }
}
"@
[PackCloseFrames]::Run((Join-Path $Root 'SingularityDesktop\WebWallpaper\close-hole-atlas.png'),(Join-Path $Root 'SingularityDesktop\WebWallpaper\close-hole-frames.bin'))