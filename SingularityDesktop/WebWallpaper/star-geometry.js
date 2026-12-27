"use strict";
// Boundaries traced from the user's blue outlines, normalized to visible disc width.
 // Top view is nearly circular; edge view follows the two thin wings and curved lens lobes.
function buildStarRegion(style){
 const N=720,rad=new Float64Array(N+1),length=new Float64Array(N+1);
 const polygon=[[-.549,.002],[-.506,.011],[-.426,-.007],[-.337,-.045],[-.249,-.066],[-.207,-.084],[-.145,-.153],[-.065,-.187],[.007,-.209],[.08,-.185],[.141,-.152],[.198,-.098],[.237,-.048],[.295,-.037],[.367,-.023],[.441,-.011],[.468,.006],[.489,.039],[.416,.029],[.338,.024],[.255,.032],[.23,.04],[.22,.098],[.185,.145],[.134,.187],[.072,.215],[-.014,.224],[-.076,.219],[-.126,.199],[-.177,.153],[-.216,.103],[-.245,.067],[-.244,.037],[-.29,.036],[-.358,.035],[-.434,.029],[-.504,.024]];
 for(let i=0;i<N;i++){
  if(style==='top'){rad[i]=.535;continue;}
  const a=i*2*Math.PI/N,dx=Math.cos(a),dy=Math.sin(a);let max=0;
  for(let j=0;j<polygon.length;j++){const [x,y]=polygon[j],[ex,ey]=polygon[(j+1)%polygon.length],vx=ex-x,vy=ey-y,den=dx*vy-dy*vx;if(Math.abs(den)<1e-9)continue;const t=(x*vy-y*vx)/den,u=(x*dy-y*dx)/den;if(t>=0&&u>=-1e-7&&u<=1+1e-7)max=Math.max(max,t);}
  rad[i]=max||.16;
 }
 rad[N]=rad[0];for(let i=1;i<=N;i++){const a=i*2*Math.PI/N,b=(i-1)*2*Math.PI/N;length[i]=length[i-1]+Math.hypot(rad[i]*Math.cos(a)-rad[i-1]*Math.cos(b),rad[i]*Math.sin(a)-rad[i-1]*Math.sin(b));}
 return {N,rad,length,total:length[N]};
}
const starRegions={top:buildStarRegion('top'),edge:buildStarRegion('edge')};
const stretchedRegions=new Map();
function stretchedRegion(span){
 if(span===1)return starRegions.edge;if(stretchedRegions.has(span))return stretchedRegions.get(span);
 const base=starRegions.edge,N=base.N,rad=new Float32Array(N+1),length=new Float32Array(N+1);
 for(let i=0;i<=N;i++){const a=i*2*Math.PI/N,dx=Math.cos(a)/span,dy=Math.sin(a),u=((Math.atan2(dy,dx)+2*Math.PI)%(2*Math.PI))*N/(2*Math.PI),j=Math.min(N-1,Math.floor(u)),f=u-j;rad[i]=(base.rad[j]+(base.rad[j+1]-base.rad[j])*f)/Math.hypot(dx,dy);
 if(i>0){const b=(i-1)*2*Math.PI/N;length[i]=length[i-1]+Math.hypot(rad[i]*Math.cos(a)-rad[i-1]*Math.cos(b),rad[i]*Math.sin(a)-rad[i-1]*Math.sin(b));}}
 const result={N,rad,length,total:length[N]};stretchedRegions.set(span,result);return result;
}
function regionSample(q,angle){
 const {N,rad,length}=q.region,u=((angle-q.angle)%(2*Math.PI)+2*Math.PI)%(2*Math.PI)*N/(2*Math.PI),i=Math.min(N-1,Math.floor(u)),f=u-i;
 return {radius:rad[i]+(rad[i+1]-rad[i])*f,distance:length[i]+(length[i+1]-length[i])*f};
}
function regionContains(q,px,py){
 const dx=px-q.W/2,dy=py-q.H/2,r=Math.hypot(dx,dy)/q.disk;
 // Cheap rejection keeps all distant screen stars on the original static path.
 if(r>.551*Math.max(1,q.span??1))return false;if(r<.145*Math.min(1,q.span??1))return true;
 return r<=regionSample(q,Math.atan2(dy,dx)).radius;
}
function projectStar(positions,i,q){
 const j=i*4,x=q.W/2,y=q.H/2,disk=q.disk,top=q.style==='top',E=disk*(top?.127:.111),dx=positions[j]-x,dy=positions[j+1]-y,b=Math.max(.001,Math.hypot(dx,dy)),theta=Math.atan2(dy,dx);
 const smooth=v=>{v=Math.max(0,Math.min(1,v));return v*v*(3-2*v);};
 const strength=1-smooth((b-disk*.63)/(disk*.72)),rad=b+(.5*(b+Math.sqrt(b*b+4*E*E))-b)*strength;
 const mag=rad/b,band=1-smooth(Math.abs(rad/disk-(top?.50:.20))/(top?.28:.30)),stretch=Math.min(10,Math.max(0,(mag-1)*12*strength+band*2.5)),alpha=Math.min(220,positions[j+2]*(1+.18*Math.min(1,stretch/4)));
 return {i,theta,rad,stretch,alpha,big:positions[j+3]};
}
function moveMarkedStar(v,q,seconds){
 const base=regionSample(q,v.theta),ratio=v.rad/(q.disk*base.radius),reg=q.region;
 // Independent slow physical speeds; no synchronized orbit and no motion outside the outline.
 const seed=((Math.sin((v.i+17)*78.233)*43758.5453)%1+1)%1,speed=(.7+2.2*seed)*q.disk/760;
 let distance=base.distance-seconds*speed/(q.disk*Math.max(.12,ratio));distance=(distance%reg.total+reg.total)%reg.total;
 let lo=0,hi=reg.N;while(hi-lo>1){const m=(lo+hi)>>1;if(reg.length[m]<=distance)lo=m;else hi=m;}
 const f=(distance-reg.length[lo])/Math.max(1e-9,reg.length[lo+1]-reg.length[lo]),a=(lo+f)*2*Math.PI/reg.N+q.angle,r=(reg.rad[lo]+(reg.rad[lo+1]-reg.rad[lo])*f)*ratio*q.disk;
 return {...v,theta:a,rad:r};
}
function rasterLensedStars(pixels,positions,q){
 const {W,H,disk,n,motion,animated,bounds}=q,x=W/2,y=H/2,ox=bounds?.x??0,oy=bounds?.y??0,bw=bounds?.w??W,bh=bounds?.h??H;
 pixels.fill(0);
 function put(px,py,a){
  if(px<ox||py<oy||px>=ox+bw||py>=oy+bh)return;
  // Exact same pixel predicate for both layers: the outside field is byte-identical.
  const j=(py-oy)*bw+px-ox;
  if(motion){let inside;if(q.pixelMask){let hit=q.pixelMask[j];if(!hit){hit=regionContains(q,px+.5,py+.5)?1:2;q.pixelMask[j]=hit;}inside=hit===1;}else inside=regionContains(q,px+.5,py+.5);if(inside!==!!animated)return;}
  a=Math.round(a);if(a<=0)return;if(a>(pixels[j]>>>24))pixels[j]=((a<<24)|0xF6E9E1)>>>0;
 }
 function draw(v){
  const {rad,theta,stretch,alpha,big}=v,px=x+Math.cos(theta)*rad,py=y+Math.sin(theta)*rad;
  if(stretch<.45){let ix=Math.floor(px),iy=Math.floor(py);put(ix,iy,alpha);if(big){put(ix+1,iy,alpha*.65);put(ix,iy+1,alpha*.65);put(ix+1,iy+1,alpha*.3);}return;}
  const len=1+stretch*(big?1.35:1),steps=Math.ceil(len*1.7);
  for(let k=0;k<=steps;k++){const f=k/steps-.5,a=theta+f*len/Math.max(rad,1),sx=x+Math.cos(a)*rad,sy=y+Math.sin(a)*rad;
   const fade=.22+.78*Math.pow(Math.cos(f*Math.PI),.7),ix=Math.floor(sx),iy=Math.floor(sy),fx=sx-ix,fy=sy-iy;
   put(ix,iy,alpha*fade*(1-fx)*(1-fy));put(ix+1,iy,alpha*fade*fx*(1-fy));put(ix,iy+1,alpha*fade*(1-fx)*fy);put(ix+1,iy+1,alpha*fade*fx*fy);
  }
 }
 if(animated){for(const v of q.candidates)draw(moveMarkedStar(v,q,q.seconds));}
 else for(let i=0;i<n;i++)draw(projectStar(positions,i,q));
}
function makeStarPositions(W,H){const positions=new Float32Array(10000*4);for(let i=0;i<10000;i++){const j=i*4;positions[j]=random(j+1)*W;positions[j+1]=random(j+2)*H;positions[j+2]=Math.round((.14+random(j+3)*.61)*255);positions[j+3]=random(j+4)>.975?1:0;}return positions;}
// The browser can silently clear a static backing store while the independent
// video and orbit passes keep presenting. Remember one opaque-enough source
// pixel from each raster. Probe only this canvas, never the user's desktop.
let starProbe=-1, nextStarProbe=0, probeContext=null;
function checkStarSurface(now){
 if(now<nextStarProbe)return;
 nextStarProbe=now+5000;
 if(starProbe<0||starInFlight||starScheduled||environmentRestorePending||
    s.holeEnabled===false||!s.stars||s.batteryRestricted||s.renderer==='static'||
    document.hidden||document.documentElement.classList.contains('devour-clean-capture'))return;
 if(starsCanvas.width!==innerWidth||starsCanvas.height!==innerHeight){restoreEnvironment();return;}
 if(starCtx.isContextLost?.())return;
 if(!probeContext){
  const sample=document.createElement('canvas');sample.width=sample.height=1;
  probeContext=sample.getContext('2d',{willReadFrequently:true});
 }
 if(!probeContext||probeContext.isContextLost?.())return;
 try{
  const x=starProbe%innerWidth,y=Math.floor(starProbe/innerWidth);
  probeContext.globalCompositeOperation='copy';
  probeContext.drawImage(starsCanvas,x,y,1,1,0,0,1,1);
  if(probeContext.getImageData(0,0,1,1).data[3]===0){
   SingularitySpace.invalidateEnvironment();
   restoreEnvironment();
  }
 }catch{probeContext=null;}
}
