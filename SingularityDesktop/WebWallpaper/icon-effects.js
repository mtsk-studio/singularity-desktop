"use strict";
function bezier(a,b,c,d,t){let k=1-t;return k*k*k*a+3*k*k*t*b+3*k*t*t*c+t*t*t*d}
function topPath(x,y,sx,sy,u,ring,j,reverse){let a=Math.atan2(sy-y,sx-x),r=Math.hypot(sx-x,sy-y),t=clamp(u),v=smooth(t),seed=random(j+11),angle=a+Math.PI*(.62+seed*.35)*Math.pow(v,1.7);if(reverse)angle=a-Math.PI*(.58+seed*.32)*Math.pow(1-v,3);let rr=reverse?mix(ring,r,v):mix(r,ring,v),off=(random(j+23)-.5)*Math.sin(Math.PI*t)*(8+22*seed);return [x+Math.cos(angle)*(rr+off),y+Math.sin(angle)*(rr+off),angle]}
function edgePath(x,y,sx,sy,u,ring,j,reverse,disk){
 const t=clamp(u),v=smooth(t),seed=random(j+11),sign=sx>=x?1:-1,vertical=sy>=y?1:-1,rr=Math.hypot(sx-x,sy-y);
 const wing=Math.min(disk*.48,Math.max(ring*1.5,rr*.63)),coreX=x+sign*ring*.65,coreY=y+vertical*ring*.13;
 const w=(random(j+23)-.5)*Math.sin(Math.PI*t)*(8+18*seed);
 if(!reverse){const p=[bezier(sx,mix(sx,x+sign*wing,.60),x+sign*wing,coreX,v),bezier(sy,mix(sy,y,.48),y+vertical*ring*.16,coreY,v)];return [p[0],p[1]+w,Math.atan2(p[1]-y,p[0]-x)]}
 const q=[bezier(coreX,x+sign*wing,x+sign*Math.max(wing,rr*.58),sx,v),bezier(coreY,y+vertical*ring*.11,mix(y,sy,.55),sy,v)];return [q[0],q[1]+w,Math.atan2(q[1]-y,q[0]-x)];
}
function edgeAngle(){return style==='edge'?((Number(s.rotation)||0)%360)*Math.PI/180:0}
function rotatePoint(px,py,x,y,a){const dx=px-x,dy=py-y,co=Math.cos(a),si=Math.sin(a);return [x+dx*co-dy*si,y+dx*si+dy*co]}
function path(x,y,sx,sy,u,ring,j,reverse,disk){if(style==='top')return topPath(x,y,sx,sy,u,ring,j,reverse);const a=edgeAngle(),q=rotatePoint(sx,sy,x,y,-a),p=edgePath(x,y,q[0],q[1],u,ring,j,reverse,disk),r=rotatePoint(p[0],p[1],x,y,a);return [r[0],r[1],p[2]+a]}
function pulse(px,py,sz,a){if(a<=0)return;const r=Math.max(.65,sz*.085);g.save();g.globalAlpha=clamp(a);g.fillStyle=color(activeParticleColor,.14);g.beginPath();g.arc(px,py,r*2.4,0,tau);g.fill();g.fillStyle=color(activeParticleColor,.8);g.beginPath();g.arc(px,py,r*.75,0,tau);g.fill();g.restore();}
function tile(px,py,sz,j,rot,alpha){if(!icon.complete||!icon.naturalWidth||alpha<=0)return;const n=8,col=j%n,row=Math.floor(j/n)%n,w=icon.naturalWidth/n,h=icon.naturalHeight/n;g.save();g.translate(px,py);g.rotate(rot);g.globalAlpha=clamp(alpha);g.drawImage(icon,col*w,row*h,w,h,-sz/2,-sz/2,sz,sz);g.restore()}
function whole(px,py,sz,a){if(icon.complete&&icon.naturalWidth){g.globalAlpha=clamp(a);g.drawImage(icon,px-sz/2,py-sz/2,sz,sz);g.globalAlpha=1}}
function trail(points,col,alpha,width){if(points.length<2||alpha<=0)return;
 g.save();g.lineCap='round';g.lineJoin='round';g.beginPath();g.moveTo(...points[0]);for(let i=1;i<points.length-1;i++){const p=points[i],q=points[i+1];g.quadraticCurveTo(p[0],p[1],(p[0]+q[0])*.5,(p[1]+q[1])*.5);}g.lineTo(...points[points.length-1]);
 g.strokeStyle=color(col,alpha*.075);g.lineWidth=width*3.0;g.stroke();g.strokeStyle=color(col,alpha*.24);g.lineWidth=width*1.6;g.stroke();g.strokeStyle=color(col,alpha*.92);g.lineWidth=Math.max(.75,width*.60);g.stroke();g.restore();
}
function stream(x,y,sx,sy,ring,u,reverse,col,sz,disk){
 g.globalCompositeOperation='lighter';g.lineCap='round';
 const N=Math.max(12,Math.round((style==='edge'?112:96)*quality));
 for(let j=0;j<N;j++){
  const delay=random(j+73)*.26,f=clamp((u-delay)/(1-delay)),a=Math.sin(Math.PI*f)*.85;
  if(f<=0||f>=1)continue;
  const p=path(x,y,sx,sy,f,ring,j,reverse,disk),p0=path(x,y,sx,sy,Math.max(0,f-.04-random(j+3)*.08),ring,j,reverse,disk);
  g.strokeStyle=color(col,a*(.25+random(j+21)*.5));g.lineWidth=.7+random(j+55)*1.8;g.beginPath();g.moveTo(p0[0],p0[1]);g.lineTo(p[0],p[1]);g.stroke();pulse(p[0],p[1],(7+random(j+77)*19)*(.6+.5*Math.sin(Math.PI*f)),a*.66);
 }
 for(let j=0;j<Math.max(2,Math.ceil(9*quality));j++){let f=clamp(u-random(j+90)*.15),points=[];for(let k=0;k<=12;k++){let p=path(x,y,sx,sy,clamp(f-.23+k*.23/12),ring,j*9,reverse,disk);points.push(p.slice(0,2))}trail(points,col,Math.sin(Math.PI*f)*.7,1.3+random(j+7)*2)}
 g.globalCompositeOperation='source-over';
 for(let j=0;j<64;j+=Math.max(1,Math.floor(1/quality))){let delay=random(j+7)*.15,f=clamp((u-delay)/(1-delay)),p=path(x,y,sx,sy,f,ring,j,reverse,disk),r=random(j+44),scale=reverse?mix(.12,1,f):mix(1,.12,f),ox=(j%8-3.5)*sz/8,oy=(Math.floor(j/8)-3.5)*sz/8,amount=reverse?1-f:f,op=reverse?smooth(f):1-smooth(f);if(reverse&&u>.87)op*=1-smooth((u-.87)/.13);tile(p[0]+ox*scale,p[1]+oy*scale,sz/8*scale,j,(r-.5)*3*amount,op)}
}
function powerRing(x,y,ring,t,col,edge){
 const u=clamp(t),env=smooth(clamp(u/.18))*smooth(clamp((1-u)/.23));if(env<=0)return;
 const angle=edge?edgeAngle():0,r=ring*(edge?1.025:1.12),ry=r*(edge?.91:1);
 const spin=tau*(1.35*u+2.5*u*u),w=clamp(r*.023,1.6,3.8);
 const hot=edge?[255,255,255]:col,halo=col;
 g.save();g.translate(x,y);g.rotate(angle);g.globalCompositeOperation='lighter';g.lineCap='round';g.lineJoin='round';
 function arc(rr,ratio,a,b,width,opacity,tint){g.beginPath();g.ellipse(0,0,rr,rr*ratio,0,a,b);g.lineWidth=width;g.strokeStyle=color(tint,opacity*env);g.stroke();}
 const aspect=ry/r;
 // A confined, energized annulus with a soft underlying halo, not expanding sound waves.
 arc(r,aspect,0,tau,w*5,.075,halo);arc(r,aspect,0,tau,w*1.8,.25,hot);arc(r,aspect,0,tau,w*.72,.46,hot);
 for(let j=0;j<4;j++){
  const a=spin+j*tau/4,rr=r*(.975+j*.022),length=.80+j*.13;
  for(let k=0;k<8;k++){const f=k/8,b=a-length*(1-f),op=smooth(f)*(.48+.14*Math.cos(b));const depth=edge?(Math.sin(b)>0?1:.55):.88;arc(rr,aspect,b,b+length/8+.02,w*2.5,op*.13*depth,halo);arc(rr,aspect,b,b+length/8+.02,w*.75,op*1.35*depth,hot);}
 }
 // Fast-moving short hot knots remain on the same ring, reinforcing rotation and depth.
 for(let j=0;j<Math.max(5,Math.round(14*quality));j++){let a=spin*(1.04+j*.006)+random(j+26)*tau,rr=r*(.95+random(j+13)*.095),depth=edge?(Math.sin(a)>0?1:.45):.8;arc(rr,aspect,a-.055-random(j+4)*.10,a,w*.66,.65*depth,hot);}
 g.restore();
}
function topOrbit(x,y,ring,t,col,disk){powerRing(x,y,ring,t,col,false);}
function edgeOrbit(x,y,ring,t,col,disk,W,H,sourceX){powerRing(x,y,ring,t,col,true);}
const TURN=-1; // measured counterclockwise in the Top View source footage.
// Destination-aligned counterclockwise orbit. The exit has zero radial
// velocity at release and matches the incoming angular velocity exactly.
// Coordinates are computed in the local lensed-disc plane, then rotated.
const SLING_RELEASE=3.56,SLING_END=7.35,SLING_TAIL=7.80;
const wrapTurn=v=>((v%tau)+tau)%tau;
// Smooth ray-to-screen boundary. A high-order superellipse avoids a
// sharp change where two screen edges meet. The final target is exact.
function slingBoundary(p,a){
 const co=Math.cos(p.angle),si=Math.sin(p.angle),dx=Math.cos(a)*p.span,dy=Math.sin(a)*p.aspect;
 const bx=Math.max(1,p.x-3)/Math.max(1e-9,Math.abs(dx*co-dy*si));
 const by=Math.max(1,p.y-3)/Math.max(1e-9,Math.abs(dx*si+dy*co));
 const lo=Math.min(bx,by),hi=Math.max(bx,by);
 return lo/Math.pow(1+Math.pow(lo/hi,64),1/64);
}
function slingPlan(x,y,sx,sy,ex,ey,disk,edge){
 const angle=edge?edgeAngle():0,aspect=edge?.94:1,span=edge?discSpan():1;
 const q=rotatePoint(sx,sy,x,y,-angle),z=rotatePoint(ex,ey,x,y,-angle);
 const ax=(q[0]-x)/span,ay=(q[1]-y)/aspect,bx=(z[0]-x)/span,by=(z[1]-y)/aspect;
 const r0=Math.hypot(ax,ay),destR=Math.hypot(bx,by),a0=Math.atan2(ay,ax),destA=Math.atan2(by,bx);
 // Fit a complete orbit in the viewport, even for stretched/rotated Edge
 // artwork. The final quarter-turn can expand toward an off-axis corner.
 const co=Math.cos(angle),si=Math.sin(angle);
 const limitX=Math.max(1,x-12)/Math.hypot(span*co,aspect*si),limitY=Math.max(1,y-12)/Math.hypot(span*si,aspect*co),cap=Math.min(limitX,limitY);
 const rim=Math.min(disk*(edge?.147:.156),cap*.62);
 const outer=Math.min(cap,Math.max(rim+disk*.09,destR));
 const sweep=tau*1.25,launchBase=destA-TURN*sweep,travel=wrapTurn(TURN*(launchBase-a0))+tau;
 const launch=a0+TURN*travel,duration=SLING_END-SLING_RELEASE,omega=TURN*sweep/duration;
 return {x,y,angle,aspect,span,r0,destR,a0,destA,rim,outer,sweep,launch,omega,travel};

}
const smoother=u=>{u=clamp(u);return u*u*u*(10+u*(-15+6*u));};
function slingPoint(p,t,disk,j,eject){
 let a,r;const release=SLING_RELEASE,end=SLING_END,approach=1.82;
 if(!eject){ // Keep the original absorption-only duration.
  const u=clamp(t/3.35),f=smooth(u);r=mix(p.r0,0,f);a=p.a0+TURN*tau*1.12*f;
 }else if(t<=release){
  const u=clamp(t/release),u2=u*u,u3=u2*u;
  // Quintic Hermite: zero initial acceleration; matches release velocity
  // AND acceleration. The radial component is already at a constant rim.
  a=p.a0+TURN*p.travel*smoother(u)+p.omega*release*u3*(-4+7*u-3*u2);
  r=mix(p.r0,p.rim,smoother(clamp(t/approach)));
 }else{
  const u=clamp((t-release)/(end-release)),u2=u*u,u3=u2*u;
  const q=u+u3*(4-7*u+3*u2);
  a=p.launch+TURN*p.sweep*q;
  const base=p.rim+(p.outer-p.rim)*smoother(q),correction=smoother((q-.80)/.20);
  if(p.destR>p.outer){
   const finalLimit=slingBoundary(p,p.destA),fraction=(p.destR-p.outer)/Math.max(.0001,finalLimit-p.outer);
   // Grow in the available radial room while turning toward the corner.
   // Unlike a radial clamp, this stays smooth as the ray approaches an edge.
   r=base+(slingBoundary(p,a)-base)*fraction*correction;
  }else r=base+(p.destR-p.outer)*correction;
 }
 // Spread is a smooth envelope, zero at release and landing; the
 // individual trails retain a single continuous tangent.
 const phase=t<=release?clamp(t/release):clamp((t-release)/(end-release));
 const envelope=Math.pow(Math.sin(Math.PI*phase),4),spread=(random(j+17)-.5)*Math.min(r*.10,disk*.015)*envelope;
 const px=p.x+Math.cos(a)*(r+spread)*p.span,py=p.y+Math.sin(a)*(r+spread)*p.aspect;
 const q=rotatePoint(px,py,p.x,p.y,p.angle);return [q[0],q[1],a+p.angle,r];
}
function legacyAbsorptionPath(x,y,sx,sy,ex,ey,t,disk,j,edge,eject){
 const ang=edge?edgeAngle():0,aspect=edge?.94:1,q=rotatePoint(sx,sy,x,y,-ang),z=rotatePoint(ex,ey,x,y,-ang);
 const ax=q[0]-x,ay=(q[1]-y)/aspect,bx=z[0]-x,by=(z[1]-y)/aspect,r0=Math.hypot(ax,ay),r1=Math.hypot(bx,by),a0=Math.atan2(ay,ax),dest=Math.atan2(by,bx),seed=random(j+17);
 // All phases share the same continuously unwrapped angular coordinate.
 const rOuter=disk*(edge?.179:.32),rInner=disk*(edge?.137:.14),rHorizon=disk*(edge?.104:.102),sign=TURN;
 const A=1.82,B=3.35,C=5.5;
 const aA=a0+sign*(edge?1.8:2.05),aB=aA+sign*(edge?tau:tau*.73);
 const delta=((sign*(dest-aB))%tau+tau)%tau, aC=aB+sign*(delta+(delta<.55?tau:0));
 const speedA=(aA-a0)/A*.85,speedB=(aC-aB)/(C-B)*.85;const hermite=(a,b,va,vb,d,u)=>{const u2=u*u,u3=u2*u;return (2*u3-3*u2+1)*a+(u3-2*u2+u)*d*va+(-2*u3+3*u2)*b+(u3-u2)*d*vb;};let a,r;if(t<=A){const u=clamp(t/A),f=smooth(u),rApproach=Math.min(Math.max(r0,rInner),rOuter);r=mix(r0,rInner,f)+Math.max(0,rApproach-rInner)*Math.sin(Math.PI*f)*.24;a=hermite(a0,aA,0,speedA,A,u);}
 else if(t<=B){const u=clamp((t-A)/(B-A)),f=smooth(u);a=hermite(aA,aB,speedA,speedB,B-A,u);r=mix(rInner,rHorizon,f)+Math.sin(Math.PI*f)*(rOuter-rInner)*.85;}
 else {const u=clamp((t-B)/(C-B)),f=smooth(u);a=hermite(aB,aC,speedB,0,C-B,u);r=mix(rHorizon,eject?r1:0,f);}
 // Tidal spread disappears at entry and exit, guaranteeing exact coordinates.
 const spread=(seed-.5)*disk*.024*Math.sin(Math.PI*clamp(t/C)),jitter=(Math.sin(t*35+j*.5)+Math.sin(t*51+j))*.52*Math.sin(Math.PI*clamp(t/B))*clamp(disk/538,.8,2.3)*(t<B?1:0);
 const p=rotatePoint(x+Math.cos(a)*(r+spread+jitter),y+Math.sin(a)*(r+spread+jitter)*aspect,x,y,ang);
 return [p[0],p[1],a+ang,r];
}
function continuousPath(x,y,sx,sy,ex,ey,t,disk,j,edge,eject){
 return eject?slingPoint(slingPlan(x,y,sx,sy,ex,ey,disk,edge),t,disk,j,true):legacyAbsorptionPath(x,y,sx,sy,ex,ey,t,disk,j,edge,false);
}
// Preserve the past trail on a native destination change. Blend only the
// future path over a bounded interval, matching position and velocity at
// both ends. The final native placement always takes precedence.
function slingSampler(asset,x,y,sx,sy,ex,ey,t,disk,edge,landed){
 const key=[x,y,sx,sy,ex,ey,disk,edge,edgeAngle(),discSpan()].join(":");
 if(asset.pathKey===key||landed&&asset.pathSample)return asset.pathSample;
 const plan=slingPlan(x,y,sx,sy,ex,ey,disk,edge),fresh=(time,j)=>slingPoint(plan,time,disk,j,true);
 const prior=asset.pathSample;
 if(!prior||t<.02)asset.pathSample=fresh;
 else{
  const start=t,finish=Math.max(start+.001,Math.min(SLING_END,start+.65));
  asset.pathSample=(time,j)=>{
   if(time<=start)return prior(time,j);
   if(time>=finish)return fresh(time,j);
   const a=prior(time,j),b=fresh(time,j),f=smooth(clamp((time-start)/(finish-start)));
   return [mix(a[0],b[0],f),mix(a[1],b[1],f),mix(a[2],b[2],f),mix(a[3],b[3],f)];
  };
 }
 asset.pathKey=key;return asset.pathSample;
}
function continuousCapture(x,y,sx,sy,ex,ey,t,col,sz,disk,edge,eject,landed=false,sample=null){
 const end=eject?SLING_END:3.35,age=clamp(t,0,end),env=smooth(clamp(age/.32))*smooth(clamp(((eject?SLING_TAIL:end)-t)/(eject?.72:.62)));
 if(t>=(eject?SLING_TAIL:end))return;
 const point=sample??((time,j)=>continuousPath(x,y,sx,sy,ex,ey,time,disk,j,edge,eject));
 const hot=col.map(v=>Math.round(v*.74+255*.26)),N=Math.max(12,Math.round(36*quality)),w=clamp(disk/538,.85,2.0);
 // A coherent, luminous tidal stream follows the same trajectory as the fragments.
 g.save();g.globalCompositeOperation='lighter';g.lineCap='round';
 if(eject&&t>SLING_RELEASE){
  const head=Math.min(t,SLING_END),start=SLING_RELEASE-.32;
  const steps=Math.max(64,Math.ceil((head-start)*32)),pts=[];
  for(let i=0;i<=steps;i++)pts.push(point(mix(start,head,i/steps),0).slice(0,2));
  // Long persistent, fading spiral behind brighter moving matter.
  trail(pts,col,env*.37,w*2.2);
 }
 for(let j=0;j<Math.max(3,Math.round(7*quality));j++){
  const lag=.045+j*.047,head=clamp(t-lag,0,end),len=(eject&&age>SLING_RELEASE?1.12+j*.065:.32+j*.045)*(age>1.25&&age<3.5?1.35:1),points=[];
  const samples=eject&&age>SLING_RELEASE?40:16;for(let k=0;k<=samples;k++)points.push(point(Math.max(0,head-len+len*k/samples),j*7).slice(0,2));
  trail(points,j%3===0?hot:col,env*(.50+.25*random(j+81)),w*(1.6+j*.18));
 }
 for(let j=0;j<N;j++){let f=clamp(t-random(j+29)*.35,0,end),p=point(f,j);if(f<=0)continue;const op=env*(.35+.55*random(j+11));g.fillStyle=color(hot,op);g.beginPath();g.arc(p[0],p[1],w*(.7+random(j+7)*1.2),0,tau);g.fill();}
 // Accretion band builds up as matter approaches, accelerates along the bending light, then fades into the outgoing stream.
 // Draw the luminous release arc from the very same path as the fragments.
 // No independent ellipse phase or mismatched radius can cut across it.
 if(eject&&age>.62){
  const aEnv=smooth(clamp((age-.62)/.9))*env;
  for(let j=0;j<3;j++){
   const head=clamp(t-j*.045,0,end),length=(age>SLING_RELEASE?1.10:.64)+j*.14,pts=[];
   for(let k=0;k<=36;k++)pts.push(point(Math.max(0,head-length+length*k/36),j*7).slice(0,2));
   trail(pts,j===0?hot:col,aEnv*(.46-j*.09),w*(2.6+j*.65));
  }
 }else if(!eject){
 if(age>.62&&age<Math.min(end,4.3)){const aEnv=smooth(clamp((age-.62)/1.12))*smooth(clamp((4.3-age)/.92))*env,rotation=edge?edgeAngle():0,rr=disk*(edge?.174:.224),aspect=edge?.94:1,phase=TURN*tau*(age*.48+age*age*.17);
  g.save();g.translate(x,y);g.rotate(rotation);
  for(let j=0;j<5;j++){const r=rr*(.84+j*.047),a=phase+j*.82,len=1.15+j*.14;g.beginPath();g.ellipse(0,0,r,r*aspect,0,a,a+len);g.strokeStyle=color(col,aEnv*.10);g.lineWidth=w*6;g.stroke();g.strokeStyle=color(hot,aEnv*(edge&&Math.sin(a)<0?.36:.69));g.lineWidth=w*(1.2+j*.22);g.stroke();}
  g.restore();
 }
 }g.restore();
 // Real icon fragments remain visible during intake and re-form at the destination.
 const inFade=1-smooth(clamp(age/1.92)),outFade=eject?smooth(clamp((age-SLING_RELEASE)/(SLING_END-SLING_RELEASE))):0;
 if(age<.2)whole(sx,sy,sz,1-smooth(age/.2));
 for(let j=0;j<64;j+=Math.max(1,Math.floor(1/quality))){const tt=Math.max(0,age-random(j+7)*.14*Math.sin(Math.PI*age/end)),p=point(tt,j),f=age<SLING_RELEASE?mix(1,.07,smooth(clamp(age/1.92))):mix(.07,1,smooth(clamp((age-SLING_RELEASE)/(SLING_END-SLING_RELEASE)))),ox=(j%8-3.5)*sz/8,oy=(Math.floor(j/8)-3.5)*sz/8,opacity=age<SLING_RELEASE?inFade:outFade*(1-smooth(clamp((age-(SLING_END-.31))/.31)));if(!landed)tile(p[0]+ox*f,p[1]+oy*f,sz/8*f,j,(random(j+44)-.5)*1.8*Math.sin(Math.PI*age/end),opacity);}
 if(eject&&!landed&&age>SLING_END-.35){const p=point(age,0);whole(p[0],p[1],sz,smooth(clamp((age-(SLING_END-.35))/.35)));}
}
const TOP_IN=2.45,TOP_CENTER=3.12,TOP_EXIT=3.56,TOP_END=6.10,TOP_TAIL=6.50;
function topSpiralPath(x,y,sx,sy,ex,ey,t,disk,j,eject){
 if(eject)return continuousPath(x,y,sx,sy,ex,ey,t,disk,j,false,true);
 const dx=sx-x,dy=sy-y,startR=Math.hypot(dx,dy),a0=Math.atan2(dy,dx),destR=Math.hypot(ex-x,ey-y),destA=Math.atan2(ey-y,ex-x),horizon=disk*.132;
 const near=clamp(startR/(horizon*.92)),direct=near<.15,turns=(1.15+.55*clamp((startR-horizon)/(disk*.30)))*near;
 const inner=Math.min(startR,horizon*.94),orbitR=Math.max(inner,Math.min(startR,horizon*1.19)),endIn=direct?.72:TOP_CENTER;
 let r,a;
 if(t<endIn){
  const u=clamp(t/endIn),f=smooth(u),orbitEnd=TOP_IN/endIn;
  if(direct){r=startR*(1-f);a=a0-tau*.12*f*near;}
  else if(t<TOP_IN){const v=clamp(t/TOP_IN),w=smooth(v);r=mix(startR,orbitR,w);a=a0-tau*turns*(v*v*(2-v));}
  else{const v=clamp((t-TOP_IN)/(TOP_CENTER-TOP_IN));r=orbitR*(1-smooth(v));a=a0-tau*turns-tau*.24*(v-v*v*.5)*near;}
 }else if(!eject||t<=TOP_EXIT){return [x,y,0,0];}
 else{
  const u=clamp((t-TOP_EXIT)/(TOP_END-TOP_EXIT)),split=.59,turns=1.15+.30*clamp((destR-horizon)/(disk*.45)),rim=Math.min(destR*.82,horizon*1.18);
  // The material spirals out from the center, orbits the inner disk, then peels away towards the reserved desktop position.
  // Unwrapped angle is anchored at the destination and decreases counterclockwise throughout.
  if(u<=split){const v=u/split;r=rim*smooth(v);a=destA+tau*turns*Math.pow(1-u,2.15);}
  else{const v=(u-split)/(1-split);r=mix(rim,destR,smooth(v));a=destA+tau*turns*Math.pow(1-u,2.15);}
 }
 const spread=(random(j+17)-.5)*Math.min(r*.15,disk*.014)*Math.sin(Math.PI*clamp(t/(t<=TOP_CENTER?5.5:TOP_END)));
 return [x+Math.cos(a)*(r+spread),y+Math.sin(a)*(r+spread),a,r];
}
function topCenterCapture(x,y,sx,sy,ex,ey,t,col,sz,disk,eject,landed=false){
 const horizon=disk*.132,startR=Math.hypot(sx-x,sy-y),direct=startR<horizon*.92*.15,arrival=direct?.72:TOP_CENTER,hot=col.map(v=>Math.round(v*.75+255*.25)),w=clamp(disk/538,.9,2.2);
 if(t>=TOP_TAIL||(!eject&&t>=arrival+.45))return;
 const outgoing=t>TOP_EXIT;if(t>=arrival&&!outgoing)return;
 // A single material stream, no separate decorative ring. All its pieces use the exact same center-crossing path.
 const age=outgoing?Math.min(t,TOP_END):Math.min(t,arrival),phaseStart=outgoing?TOP_EXIT:0,phaseEnd=outgoing?TOP_END:arrival;
 const startFade=smooth(clamp((age-phaseStart)/.19)),finishFade=smooth(clamp((phaseEnd-age)/(outgoing?.42:.32)));
 const env=outgoing?startFade*smooth(clamp((TOP_TAIL-t)/.62)):startFade*finishFade;
 const point=(v,j)=>topSpiralPath(x,y,sx,sy,ex,ey,v,disk,j,eject);
 g.save();g.globalCompositeOperation='lighter';g.lineCap='round';
 for(let j=0;j<Math.max(3,Math.round(7*quality));j++){
  const lag=.035*j,head=clamp(age-lag,phaseStart,phaseEnd),len=(outgoing?.35:.25)+j*.039,pts=[];
  for(let k=0;k<=24;k++){let v=Math.max(phaseStart,head-len+len*k/24);pts.push(point(v,j*7).slice(0,2));}
  trail(pts,j%3===0?hot:col,env*(.64+.25*random(j+81)),w*(1.6+j*.22)*(outgoing?1.16:1));
 }
 for(let j=0;j<Math.max(12,Math.round(36*quality));j++){
  let v=clamp(age-random(j+29)*.24,phaseStart,phaseEnd),p=point(v,j);if(v<=phaseStart)continue;
  g.fillStyle=color(hot,env*(.35+.55*random(j+11)));g.beginPath();g.arc(p[0],p[1],w*(.65+random(j+7)*1.1),0,tau);g.fill();
 }
 g.restore();
 // Keep identifiable icon fragments until they shrink into the dark center, then rebuild on the outward path.
 const u=clamp((age-phaseStart)/(phaseEnd-phaseStart)),fragFade=outgoing?smooth(clamp(u/.30))*(1-smooth(clamp((u-.83)/.17))):1-smooth(clamp((u-.46)/.54));
 const sizeScale=outgoing?mix(.04,1,smooth(u)):mix(1,.025,smooth(u));
 if(!outgoing&&age<.18)whole(sx,sy,sz,1-smooth(age/.18));
 for(let j=0;j<64;j+=Math.max(1,Math.floor(1/quality))){
  let p=point(clamp(age-random(j+7)*.12*Math.sin(Math.PI*u),phaseStart,phaseEnd),j),ox=(j%8-3.5)*sz/8,oy=(Math.floor(j/8)-3.5)*sz/8;
  if(!landed)tile(p[0]+ox*sizeScale,p[1]+oy*sizeScale,sz/8*sizeScale,j,(random(j+44)-.5)*1.8*Math.sin(Math.PI*u),fragFade*(outgoing?1:smooth(clamp(age/.18))));
 }
 if(outgoing&&!landed&&age>TOP_END-.32){const p=point(age,0);whole(p[0],p[1],sz,smooth(clamp((age-(TOP_END-.32))/.32)));}
}
