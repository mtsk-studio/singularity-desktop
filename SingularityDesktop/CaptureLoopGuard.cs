namespace SingularityDesktop;
// Tracks only completed capture chains, not general icon movement. A deliberate
// drag always starts a new chain. No third automatic animation at a failed slot.
internal sealed class CaptureLoopGuard{
 sealed record Entry(Point Position,string Geometry,double Time,int Count,bool Blocked);
 readonly Dictionary<string,Entry> recent=new(StringComparer.OrdinalIgnoreCase);
 const double Window=30;
 internal bool Suppressed(string path,Point pos,string geometry){
  if(!recent.TryGetValue(path,out var e))return false;
  if(e.Position!=pos||e.Geometry!=geometry){recent.Remove(path);return false;}
  return e.Blocked||e.Count>=2;
 }
 internal int Begin(string path,Point pos,string geometry,double now,bool automatic){
  if(!automatic){recent.Remove(path);return 1;}
  if(Suppressed(path,pos,geometry))return 0;
  if(recent.TryGetValue(path,out var e)&&e.Position==pos&&e.Geometry==geometry&&now-e.Time<=Window)return e.Count+1;
  return 1;
 }
 internal void Record(string path,Point pos,string geometry,double now,int count){recent[path]=new(pos,geometry,now,count,false);Trim();}
 internal void Block(string path,Point pos,string geometry,double now){recent[path]=new(pos,geometry,now,2,true);Trim();}
 void Trim(){if(recent.Count>2048)foreach(var k in recent.OrderBy(v=>v.Value.Time).Take(512).Select(v=>v.Key).ToArray())recent.Remove(k);}
}
