namespace Singularity.NativeGpuVideo;
internal static class NativeGravityTrails{
 static double Rnd(int i){double x=Math.Sin(i*127.1+311.7)*43758.5453;return x-Math.Floor(x);}
 internal readonly record struct Stroke(double X,double Y,double EndX,double EndY,double Alpha);
 internal static IEnumerable<Stroke> Sample(int w,int h,double disk,SceneSettings s,double clock,NativeStarRaster raster){
  if(!s.DynamicGravity||s.BatteryRestricted||s.RenderPaused||s.GravityStrength<=0)yield break;
  double strength=Math.Clamp(s.GravityStrength,0,1),angle=Math.Atan2((s.GravityY-.5)*h,(s.GravityX-.5)*w);
  int count=s.GpuQuality is "4k" or "8k" or "16k"?72:36;
  for(int i=0;i<count;i++){
   double t=(clock*.18*(.7+Rnd(i+1200))+Rnd(i+2000))%1,a=angle-clock*(.32+.18*Rnd(i+1200))+Rnd(i+5000)*2*Math.PI;
   double region=raster.RegionRadius(s.Top,s.Span,a,s.Angle),r=region*disk*(.56+.38*(1-t)),x=w/2d+Math.Cos(a)*r,y=h/2d+Math.Sin(a)*r;
   if(r/disk>.551*Math.Max(1,s.Span))continue;
   yield return new(x,y,x-Math.Sin(a)*4,y+Math.Cos(a)*4,Math.Round(strength*(.10+.40*Math.Sin(t*Math.PI)),3,MidpointRounding.AwayFromZero));
  }
 }
 internal static void Draw(NativeEffectBatch batch,int w,int h,double disk,SceneSettings s,double clock,NativeStarRaster raster){
  Color c=s.Palette switch{"aurora"=>Color.FromArgb(109,255,184),"blue"=>Color.FromArgb(130,185,255),"violet"=>Color.FromArgb(200,140,255),"red"=>Color.FromArgb(255,130,100),_=>Color.FromArgb(255,218,155)};
  foreach(var p in Sample(w,h,disk,s,clock,raster))batch.Line(p.X,p.Y,p.EndX,p.EndY,1,c,p.Alpha,false);
  batch.Flush();
 }
}