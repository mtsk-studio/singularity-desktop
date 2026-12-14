/* Original procedural space environment and fictional singularity rupture.
   All art generated locally; no external assets, pixel reads during animation, or media changes. */
window.SingularitySpace=(()=>{
 const tau=Math.PI*2,clamp=(x,a=0,b=1)=>Math.max(a,Math.min(b,x)),smooth=x=>{x=clamp(x);return x*x*(3-2*x)},rnd=(i)=>{const x=Math.sin(i*127.1+311.7)*43758.5453123;return x-Math.floor(x)};
 const canvas=(w,h)=>{const c=document.createElement('canvas');c.width=w;c.height=h;return c};
 const palette={original:[255,196,111],amber:[255,177,85],blue:[130,198,255],aurora:[109,255,184],violet:[191,142,255],white:[230,235,255],red:[255,115,91]};
 const rgba=(c,a)=>'rgba('+c.map(Math.round).join(',')+','+clamp(a)+')';
 let atlas=null,cloud=null,cloudPalette="",volume=null,ember=null,volumeBlend=null;
 function rocks(){
  if(atlas)return atlas;atlas=[];
  for(let j=0;j<16;j++){
   const c=canvas(128,128),g=c.getContext('2d'),im=g.createImageData(128,128),craters=Array.from({length:9},(_,i)=>[rnd(j*300+i*5+41)*1.4-.7,rnd(j*300+i*5+42)*1.4-.7,.04+.23*rnd(j*300+i*5+43)]);
   // Rough ellipsoidal surface with deterministic irregular silhouette, crater relief and mineral grain.
   const hash=(x,y)=>rnd(x*71+y*179+j*911),noise=(x,y)=>{const i=Math.floor(x),k=Math.floor(y),u=smooth(x-i),v=smooth(y-k);return (hash(i,k)*(1-u)+hash(i+1,k)*u)*(1-v)+(hash(i,k+1)*(1-u)+hash(i+1,k+1)*u)*v};
   function h(x,y){let f=0;for(const [freq,amp] of [[3,.10],[7,.055],[15,.025],[35,.010]])f+=(noise(x*freq+10,y*freq+10)-.5)*amp;
    for(const [cx,cy,r] of craters){const d=Math.hypot(x-cx,y-cy)/r;if(d<1.4)f+=-.045*(1-smooth(d))+.019*Math.exp(-Math.pow((d-.94)*8,2));}return f}
   for(let py=0;py<128;py++)for(let px=0;px<128;px++){const x=(px-64)/(48+7*rnd(j+233)),y=(py-64)/(41+10*rnd(j+255)),a=Math.atan2(y,x),rr=Math.hypot(x,y),radius=1+.115*Math.sin(a*3+j)+.067*Math.sin(a*7+j*2)+.036*Math.cos(a*11-j);
    if(rr>radius+.025)continue;
    const z=Math.sqrt(Math.max(.001,1-Math.pow(rr/radius,2))),e=.009,dx=(h(x+e,y)-h(x-e,y))/(2*e),dy=(h(x,y+e)-h(x,y-e))/(2*e);
    let nx=x/radius-dx*.9,ny=y/radius-dy*.9,nz=z,nn=Math.hypot(nx,ny,nz);nx/=nn;ny/=nn;nz/=nn;
    const sun=Math.max(0,-nx*.58-ny*.55+nz*.60),bounce=Math.max(0,nx*.25+ny*.25+nz*.12),grain=noise(x*27+40,y*27+40),mineral=noise(x*8+10,y*8+10),l=(.12+.81*sun+.09*bounce)*(.66+.32*mineral+.16*grain),v=20+142*l,k=(py*128+px)*4;
    im.data[k]=v*1.06;im.data[k+1]=v*.99;im.data[k+2]=v*.93;im.data[k+3]=Math.round(255*(1-smooth((rr-radius+.018)/.043)));
   }g.putImageData(im,0,0);atlas.push(c);
  }return atlas;
 }
 function nebula(palette="original"){
  if(cloud&&cloudPalette===palette)return cloud;
  cloudPalette=palette;const w=384,h=216;cloud=canvas(w,h);const g=cloud.getContext('2d'),im=g.createImageData(w,h);
  const noise=(x,y,k)=>{const a=Math.floor(x),b=Math.floor(y),u=smooth(x-a),v=smooth(y-b),n=(i,j)=>rnd(i*217+j*379+k*101);return (n(a,b)*(1-u)+n(a+1,b)*u)*(1-v)+(n(a,b+1)*(1-u)+n(a+1,b+1)*u)*v};
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){const u=x/w,v=y/h,a=u*9,b=v*6;let f=0,amp=.57,scale=1;for(let o=0;o<5;o++){f+=amp*noise(a*scale,b*scale,o+7);amp*=.49;scale*=2.03;}const band=Math.exp(-Math.pow((v-.57+.27*Math.sin(u*4.9+1.2))*3.7,2)),core=1-Math.exp(-Math.pow((u-.5)*4,2)-Math.pow((v-.5)*4,2)),m=clamp((f-.30)*2.3)*band*core;const k=(y*w+x)*4;im.data[k]=52+54*f;im.data[k+1]=52+42*f;im.data[k+2]=87+63*f;im.data[k+3]=Math.round(164*m);
   if(palette==="violet"||palette==="aurora"){
    const t=smooth(((palette==="violet"?u:1-u)-.18)/.64);
    im.data[k]*=1.28-1.06*t;im.data[k+1]*=.50+.93*t;im.data[k+2]*=1.65-.63*t;
   }else if(palette==="blue"){im.data[k]*=.5;im.data[k+1]*=1.12;im.data[k+2]*=1.34;}
   else if(palette==="red"){im.data[k]*=1.75;im.data[k+1]*=.44;im.data[k+2]*=.65;}
  }
  g.putImageData(im,0,0);return cloud;
 }
 function stats(s){
  const d=Math.sqrt(clamp(Number(s.stars)||0,0,10000)/10000),amount=clamp(Number(s.debrisDensity??65)/100,0,1),battery=!!s.batteryRestricted;
  return {density:d,rocks:s.spaceDebris?Math.floor(32*d*amount*(battery?.42:1)):0,dust:s.realisticSpace?d*clamp(Number(s.spaceDust??55)/100)*(.9):0,static:!!s.batteryRestricted||s.renderer==='static'};
 }
 // Original v1.2.2 orbital velocities and rotation; only rare eccentricity
 // excursions and committed capture are new. Positions are in viewport CSS pixels.
 function createField(seed=18731){
  let rng=seed>>>0;const random=()=>{rng=(Math.imul(rng,1664525)+1013904223)>>>0;return rng/4294967296};
  const range=(a,b)=>a+(b-a)*random(),field={items:[],W:0,H:0,clock:0,next:0,nextGraze:35,serial:0,spawned:0,captured:0,absorbed:0,departed:0,lastSpawn:null,seeded:false};
  function geometry(W,H,s,disk){
   const h=Math.max(5,Math.min(Math.min(W,H)*.19,disk*.118)),user=Number(s.radiusRatio??(Number(s.radius??78)/1080))*H;
   return {cx:W/2,cy:H/2,h,trigger:Math.max(0,Number.isFinite(user)?user:0)};
  }
  function sizeOf(o,W,H,s){return (3+Math.pow(o.z,2.2)*37)*(.42+clamp(Number(s.debrisSize??50)/100)*1.2)*clamp(Math.min(W,H)/850,.65,1.5)}
  function orbit(o,W,H,s,disk){
   const a=o.a,rx=W*(.28+.20*o.rx),ry=H*(.31+.15*o.ry),x=Math.cos(a)*rx,y=Math.sin(a)*ry,r=Math.max(.001,Math.hypot(x,y)),v=geometry(W,H,s,disk);
   let rr=Math.max(r,Math.min(Math.min(W,H)*.46,disk*.58));
   // Normal rocks stay outside the chosen radius wherever the viewport permits.
   // Only a rare slowly varying eccentricity may cross that boundary.
   rr=Math.max(rr,Math.min(v.trigger+o.size*.55+12,Math.max(r,Math.min(W,H)*.46)));
   if(o.graze){const u=clamp(o.graze.t/o.graze.duration);const f=Math.sin(Math.PI*u)**2;rr=rr*(1-f)+o.graze.perigee*f;}
   return {x:W/2+x/r*rr,y:H/2+y/r*rr};
  }
  function spawn(W,H,s,disk,initial=false,quickEntry=false){
   const i=field.serial++,z=rnd(i+420),o={id:i,z,rx:rnd(i+95),ry:rnd(i+154),a:rnd(i+22)*tau,dir:i%3===0?-1:1,theta:rnd(i+290)*tau,sprite:i%16,state:'drift',scale:1,age:0};
   o.size=sizeOf(o,W,H,s);const target=orbit(o,W,H,s,disk);o.x=target.x;o.y=target.y;
   if(!initial){
    const margin=o.size+12,side=[target.x,W-target.x,target.y,H-target.y].indexOf(Math.min(target.x,W-target.x,target.y,H-target.y)),x=side===0?-margin:side===1?W+margin:clamp(target.x,0,W),y=side===2?-margin:side===3?H+margin:clamp(target.y,0,H);
    o.state='entry';o.x=x;o.y=y;o.entry={x,y,t:0,duration:quickEntry?Math.max(3,Math.min(12,Math.hypot(target.x-x,target.y-y)/65)):Math.max(18,Math.hypot(target.x-x,target.y-y)/8)};
    field.lastSpawn={x,y,size:o.size,W,H};field.spawned++;
   }return o;
  }
  function beginCapture(o,v,duration){
   if(o.state==='capture')return;
   const dx=o.x-v.cx,dy=o.y-v.cy,r=Math.max(.001,Math.hypot(dx,dy));
   o.state='capture';o.capture={t:0,r,angle:Math.atan2(dy,dx),theta:o.theta,dir:o.dir,duration:duration??range(3.5,5.5)};delete o.entry;delete o.graze;field.captured++;
  }
  function initialize(W,H,s,disk){
   field.W=W;field.H=H;field.items=[];field.next=field.clock;field.nextGraze=field.clock+range(28,55);
   const count=stats(s).rocks;field.seeded=count>0;for(let i=0;i<count;i++)field.items.push(spawn(W,H,s,disk,true));
  }
  function advance(W,H,s,disk,dt,mode='normal',progress=0){
   const max=stats(s).rocks,v=geometry(W,H,s,disk),speed=clamp(Number(s.debrisDrift??35)/100);
   // A visibility switch is not a reset: retain the complete field and stop its clock while hidden.
   if(!s.spaceDebris){if(!field.W||!field.H)initialize(W,H,s,disk);return;}
   if(W!==field.W||H!==field.H)initialize(W,H,s,disk);
   if(field.items.length>max)field.items.length=max;
   if(!max){field.items=[];field.seeded=false;return;}
   if(!field.seeded){
    const still=stats(s).static||speed===0;
    for(let i=0;i<max;i++)field.items.push(spawn(W,H,s,disk,still||i%2===0,!still));
    field.seeded=true;field.next=field.clock+range(5,11);
   }
   if(mode==='normal'&&(stats(s).static||speed===0))return;
   dt=clamp(dt,0,.1);field.clock+=dt;
   if(mode==='normal'&&field.clock>=field.nextGraze){
    const pool=field.items.filter(o=>o.state==='drift'&&!o.graze);
    if(pool.length&&v.trigger>0&&!field.items.some(o=>o.state==='capture'||o.graze)){
     const o=pool[Math.floor(random()*pool.length)],r=Math.hypot(o.x-v.cx,o.y-v.cy);
     // A slow eccentric orbit excursion, not a targeted launch or high-speed attraction.
     const perigee=Math.max(0,v.trigger-Math.min(6,v.trigger*.1)),depth=Math.max(0,Math.max(r,W*(.28+.20*o.rx),H*(.31+.15*o.ry))-perigee);
     o.graze={t:0,duration:Math.max(45,depth*.48),perigee};
    }field.nextGraze=field.clock+range(42,85);
   }
   if((mode==='normal'||mode==='restore')&&field.items.length<max&&field.clock>=field.next){
    field.items.push(spawn(W,H,s,disk));field.next=field.clock+range(5,11);
   }
   for(let i=field.items.length-1;i>=0;i--){
    const o=field.items[i];if(o.pinned&&mode==='normal')continue;o.size=sizeOf(o,W,H,s);o.age+=dt;
    if(mode==='normal'&&o.state!=='capture'&&Math.hypot(o.x-v.cx,o.y-v.cy)<=v.trigger)beginCapture(o,v);
    if(mode==='absorb'&&o.state!=='capture'&&progress>=.12+(o.id%7)*.045)beginCapture(o,v,Math.max(.12,Math.min(3.8-progress*2,(1-progress)*12/(Number(s.devourSpeed)||100)*100-.08)));
    if(o.state==='capture'){
     const c=o.capture;c.t+=dt;const u=clamp(c.t/c.duration),r=c.r*(1-u*u*(2-u)),a=c.angle+c.dir*(.16*u+tau*.85*u*u);
     o.x=v.cx+Math.cos(a)*r;o.y=v.cy+Math.sin(a)*r;o.theta=c.theta+c.dir*u*.7;o.scale=1-.94*smooth((u-.45)/.55);
     if(u>=1||mode==='absorb'&&progress>=.995){field.items.splice(i,1);field.absorbed++;field.next=Math.max(field.next,field.clock+range(3,7));}continue;
    }
    o.a+=dt*speed*(.009+.025*o.z)*o.dir;o.theta+=dt*speed*(o.z-.5)*.14;
    if(o.graze){o.graze.t+=dt;if(o.graze.t>=o.graze.duration)delete o.graze;}
    const pos=orbit(o,W,H,s,disk);
    if(o.state==='entry'){
     const e=o.entry;e.t+=dt*(e.reform?1:clamp(speed/.35,.2,2));const u=clamp(e.t/e.duration),f=smooth(u);
     if(e.reform){const cx=W/2,cy=H/2,dx=pos.x-cx,dy=pos.y-cy,angle=Math.atan2(dy,dx)+o.dir*1.7*(1-f),rad=Math.hypot(dx,dy)*f; o.x=cx+Math.cos(angle)*rad;o.y=cy+Math.sin(angle)*rad;}
     else{o.x=e.x+(pos.x-e.x)*f;o.y=e.y+(pos.y-e.y)*f;}
     if(u>=1){o.state='drift';delete o.entry;}
    }else{o.x=pos.x;o.y=pos.y;}
    // Crossing the selected radius is unconditional, even during a radius change.
    // During restoration, let the newly formed hole finish fixing the desktop first.
    if(mode==='normal'&&Math.hypot(o.x-v.cx,o.y-v.cy)<=v.trigger)beginCapture(o,v);
   }
  }
  function draw(g,W,H,s,disk,occlude=true,only=null){
   if(!field.items.length)return;const sprites=rocks(),v=geometry(W,H,s,disk);
   g.save();if(occlude){g.beginPath();g.rect(0,0,W,H);g.arc(v.cx,v.cy,v.h,0,tau,true);g.clip('evenodd');}
   for(const o of field.items){if(only&&!only.has(o.id))continue;const d=o.size*(o.scale??1);if(d<.6)continue;g.save();g.globalAlpha=.42+.54*o.z;g.translate(o.x,o.y);
    if(o.state==='capture'){const u=clamp(o.capture.t/o.capture.duration),stretch=1+1.6*smooth((u-.22)/.6);g.rotate(Math.atan2(v.cy-o.y,v.cx-o.x));g.scale(stretch,1/Math.sqrt(stretch));}
    else g.rotate(o.theta);
    g.drawImage(sprites[o.sprite%sprites.length],-d/2,-d/2,d,d);g.restore();}
   g.restore();
  }
  function snapshot(){return JSON.parse(JSON.stringify({W:field.W,H:field.H,clock:field.clock,next:field.next,nextGraze:field.nextGraze,serial:field.serial,rng,items:field.items.slice(0,32)}))}
  function restore(q,W,H){
   if(!q||!Array.isArray(q.items)||q.items.length>32||!(q.W>0&&q.H>0))return false;
   const sx=W/q.W,sy=H/q.H;field.W=W;field.H=H;field.clock=Number(q.clock)||0;field.next=Number(q.next)||field.clock;field.nextGraze=Number(q.nextGraze)||field.clock+40;field.serial=Number(q.serial)||0;rng=Number(q.rng)>>>0;
   field.seeded=true;field.items=JSON.parse(JSON.stringify(q.items)).filter(o=>Number.isFinite(o.x)&&Number.isFinite(o.y)&&Number.isFinite(o.a)&&Number.isFinite(o.z)&&['entry','drift','capture'].includes(o.state)).map(o=>{o.x*=sx;o.y*=sy;if(o.entry){o.entry.x*=sx;o.entry.y*=sy;}if(o.capture)o.capture.r*=Math.min(sx,sy);return o});return true;
  }
  function reform(W,H,s,disk,previous){
   // The blast releases whole rocks into their old slow orbit; no screen tile
   // contains a rock. They move out from the old horizon as individual sprites.
   const v=geometry(W,H,s,disk);field.items=[];field.seeded=true;field.W=W;field.H=H;field.next=field.clock+5;field.nextGraze=field.clock+45;
   for(const old of (previous?.items??[]).slice(0,stats(s).rocks)){
    const o={...old,state:'drift',scale:1};delete o.capture;delete o.graze;delete o.entry;delete o.pinned;
    o.size=sizeOf(o,W,H,s);o.x=v.cx;o.y=v.cy;field.items.push(o);
   }
  }
  // Match the screenshot fragments' burst, circular settling and final lock,
 // using independent seeds and unbroken rock sprites instead of texture tiles.
 function restorePath(W,H,s,disk,t,exit=false){
  const v=geometry(W,H,s,disk);
  for(const o of field.items){
   const dest=orbit(o,W,H,s,disk),dx=dest.x-v.cx,dy=dest.y-v.cy,a=Math.atan2(dy,dx);
   const n=rnd(o.id+910),m=rnd(o.id+911),z=rnd(o.id+912),u=clamp((t-2.35-.1-.36*n)/(2.35+.2*m)),b=1-Math.pow(1-u,3),spread=a+Math.PI+(m-.5)*.65;
   const far=(exit?3.5:1)*Math.min(W*.47/Math.max(.035,Math.abs(Math.cos(spread))),H*.47/Math.max(.035,Math.abs(Math.sin(spread))))*(.78+.22*z);
   const sx=Math.cos(spread)*far*b,sy=Math.sin(spread)*far*b,ex=W*.43,ey=H*.43;
   const settle=exit?0:smooth(clamp((t-5.15-.65*z)/(14.15-.65*z))),phase=Math.atan2(sy/ey,sx/ex),radius=clamp(Math.hypot(sx/ex,sy/ey),.18,.95)*(.66+.34*z);
   const angle=phase+tau*(.72+.90*n)*settle+Math.sin(Math.PI*settle)*(m-.5)*1.35,enter=smooth(clamp(settle/.12)),lock=smooth(clamp((settle-.12)/.88));
   o.x=v.cx+(sx*(1-enter)+Math.cos(angle)*radius*ex*enter)*(1-lock)+dx*lock;
   o.y=v.cy+(sy*(1-enter)+Math.sin(angle)*radius*ey*enter)*(1-lock)+dy*lock;
   o.scale=t>=19.3?1:smooth(clamp(u/.12))*(.24+.76*smooth(u))*(exit?1-smooth(clamp((t-4.3)/1.3)):1);
   if(t>=19.3){o.x=dest.x;o.y=dest.y;}
  }
 }
 field.restorePath=restorePath;field.advance=advance;field.draw=draw;field.geometry=geometry;field.snapshot=snapshot;field.restore=restore;field.reform=reform;return field;
 }
 function ambient(g,W,H,s,seconds,disk,field=null,dt=0,backgroundOnly=false){
  const q=stats(s);if(field&&!q.rocks)field.advance(W,H,s,disk,0);if(!q.rocks&&!q.dust&&!s.realisticSpace)return q;
  if(q.static)seconds=0;
  g.save();
  if(q.dust>0){g.globalAlpha=q.dust*.85;g.drawImage(nebula(s.palette),0,0,W,H);}
  if(s.realisticSpace&&q.density>0){
   // Sparse, thermally tinted distant highlights; the existing star count remains the master density.
   const n=Math.floor(44*q.density),colors=[[133,175,255],[255,211,162],[210,224,255]];
   for(let i=0;i<n;i++){const x=rnd(i+500)*W,y=rnd(i+700)*H;if(Math.hypot(x-W/2,y-H/2)<disk*.53)continue;const c=colors[i%3],r=.7+rnd(i+900)*1.15;g.globalAlpha=.22+.25*rnd(i+1000);g.fillStyle=rgba(c,1);g.beginPath();g.arc(x,y,r,0,tau);g.fill();if(i%7===0){g.globalAlpha=.11;g.fillRect(x-3,y-.35,6,.7);g.fillRect(x-.35,y-3,.7,6);}}
  }
  if(backgroundOnly){g.restore();return q;}
  if(field&&(!q.static&&Number(s.debrisDrift??35)>0||field.items.length>0)){field.advance(W,H,s,disk,dt);if(q.rocks)field.draw(g,W,H,s,disk);}
  else if(q.rocks){const sprites=rocks(),speed=clamp(Number(s.debrisDrift??35)/100,0,1),size=.42+clamp(Number(s.debrisSize??50)/100)*1.2,short=Math.min(W,H),cx=W/2,cy=H/2;
   for(let i=0;i<q.rocks;i++){const z=rnd(i+420),a=rnd(i+22)*tau+seconds*speed*(.009+.025*z)*(i%3===0?-1:1),rx=W*(.28+.20*rnd(i+95)),ry=H*(.31+.15*rnd(i+154));let x=cx+Math.cos(a)*rx,y=cy+Math.sin(a)*ry;const r=Math.hypot(x-cx,y-cy),limit=Math.min(short*.46,disk*.58);if(r<limit){const f=limit/Math.max(1,r);x=cx+(x-cx)*f;y=cy+(y-cy)*f;}
    const d=(3+Math.pow(z,2.2)*37)*size*clamp(short/850,.65,1.5);g.globalAlpha=(.42+.54*z);g.save();g.translate(x,y);g.rotate(rnd(i+290)*tau+seconds*speed*(z-.5)*.14);g.drawImage(sprites[i%sprites.length],-d/2,-d/2,d,d);g.restore();
   }
  }
  g.restore();return q;
 }
 function loadVolume(){
  if(volume)return volume;volume=new Image();volume.src='rupture-volume-atlas.png';return volume;
 }
 function glow(g,x,y,r,stops){if(r<1)return;const z=g.createRadialGradient(x,y,0,x,y,r);for(const [p,c] of stops)z.addColorStop(p,c);g.fillStyle=z;g.fillRect(x-r,y-r,r*2,r*2)}
 // Time-derived, no event state: skipped frames never replay a flash. The old
 // fragment geometry and 2.35/5.15/19.3-second timing remain untouched.
 function emberSprite(){
  if(ember)return ember;ember=canvas(32,32);const g=ember.getContext('2d');
  glow(g,16,16,16,[[0,'rgba(255,249,227,1)'],[.18,'rgba(255,213,145,.85)'],[.40,'rgba(255,149,58,.36)'],[1,'rgba(255,90,20,0)']]);return ember;
 }
 function rupture(g,t,W,H,disk,cfg){
  const a=t-2.35,short=Math.min(W,H),col=palette[cfg.palette]||palette.original,rot=(cfg.style==='edge'?Number(cfg.rotation)||0:0)*Math.PI/180;
  if(t>=5.15||t<0)return;
  g.save();g.translate(W/2,H/2);
  if(a<0){
   // A soft, asymmetric accretion glow builds around the original media.
   const f=smooth((t-.6)/1.75),r=Math.min(short*.34,disk*.51);
   g.globalCompositeOperation='lighter';glow(g,0,0,r,[[0,rgba(col,0)],[.23,rgba(col,0)],[.42,rgba(col,f*.15)],[.68,rgba([185,213,255],f*.06)],[1,rgba(col,0)]]);
   g.restore();return;
  }
  const u=clamp(a/2.8),fade=1-smooth((a-1.22)/1.58),img=loadVolume();
  // Baked radiative transfer: 48 transparent frames, each integrated through
  // 44 depth slices of a turbulent 3D density field. Source-over preserves folds.
  const size=Math.min(Math.hypot(W,H)*1.16,Math.max(disk*.66,short*.26)+Math.hypot(W,H)*.75*(1-Math.exp(-a*1.65))),aspect=cfg.style==='edge'?.88:.98;
  const flash=Math.exp(-a*7.5);
  g.globalCompositeOperation='lighter';glow(g,0,0,Math.min(short*.55,Math.max(2,size*.39)),[[0,rgba([255,252,238],flash*.95)],[.13,rgba([255,225,188],flash*.88)],[.43,rgba(col,flash*.32)],[1,rgba(col,0)]]);
  g.globalCompositeOperation='source-over';
  if(img.complete&&img.naturalWidth===3072&&img.naturalHeight===2304){
   const f=u*47,i=Math.floor(f),j=Math.min(47,i+1),mix=f-i;
   // Blend premultiplied samples in a small scratch surface so interpolated
   // frames do not pulse in opacity. Composite the resulting volume once.
   if(!volumeBlend)volumeBlend=canvas(384,384);
   const vg=volumeBlend.getContext('2d');vg.clearRect(0,0,384,384);vg.globalCompositeOperation='lighter';
   vg.globalAlpha=1-mix;vg.drawImage(img,(i%8)*384,Math.floor(i/8)*384,384,384,0,0,384,384);
   if(mix>0){vg.globalAlpha=mix;vg.drawImage(img,(j%8)*384,Math.floor(j/8)*384,384,384,0,0,384,384);}
   vg.globalAlpha=1;vg.globalCompositeOperation='source-over';
   g.save();g.rotate(rot*.28+u*.13);g.globalAlpha=fade;g.drawImage(volumeBlend,-size/2,-size*aspect/2,size,size*aspect);g.restore();
  }else{
   // Failure-safe soft cloud; no line-based substitute.
   for(let i=0;i<9;i++){const th=i*tau/9+rot,r=size*.16*(1-Math.exp(-a*3)),d=size*(.14+.10*rnd(i+71));glow(g,Math.cos(th)*r,Math.sin(th)*r,d,[[0,rgba(col,fade*.34)],[.42,rgba([123,171,240],fade*.18)],[1,rgba(col,0)]]);}
  }
  // A restrained secondary population of hot particles and dark rock ejecta.
  // No SVG-like spokes, thin streaks or concentric line rings.
  g.globalCompositeOperation='lighter';
  for(let i=0;i<72;i++){
   const z=rnd(i+120),th=i*2.399963+.33*rnd(i+125),p=clamp((a-.14*rnd(i+128))/(1.1+1.6*z));if(p<=0||p>=1)continue;
   const edge=Math.min(W*.49/Math.max(.05,Math.abs(Math.cos(th))),H*.49/Math.max(.05,Math.abs(Math.sin(th)))),r=edge*(.32+.65*z)*(1-Math.pow(1-p,2.4)),f=fade*Math.pow(1-p,1.25)*smooth(p/.045),d=(1.3+z*4.5)*(1-p*.7);
   const x=Math.cos(th)*r,y=Math.sin(th)*r;g.globalAlpha=f;g.drawImage(emberSprite(),x-d*2.4,y-d*2.4,d*4.8,d*4.8);
  }
  g.globalAlpha=1;g.globalCompositeOperation='source-over';const sprites=rocks();
  for(let i=0;i<(cfg.separateRocks||cfg.suppressRocks?0:12);i++){const z=rnd(i+814),th=i*2.399963+rot,p=clamp((a-.08*z)/(2.1+.6*z));if(p<=0||p>=1)continue;const edge=Math.min(W*.47/Math.max(.05,Math.abs(Math.cos(th))),H*.47/Math.max(.05,Math.abs(Math.sin(th)))),r=edge*(.36+.55*z)*(1-Math.pow(1-p,2.3)),sz=(4+z*16)*(1-.3*p)*clamp(short/800,.7,1.6);g.save();g.translate(Math.cos(th)*r,Math.sin(th)*r);g.rotate(th+a*(1+z*1.4));g.globalAlpha=fade*smooth(p/.07)*Math.pow(1-p,.8);g.drawImage(sprites[i%sprites.length],-sz/2,-sz/2,sz,sz);g.restore();}
  g.restore();
 }
 function warmBlast(){rocks();emberSprite();return loadVolume().decode().catch(()=>{});}
 function invalidateEnvironment(){cloud=null;atlas=null;}
 return {ambient,stats,rupture,warmBlast,createField,invalidateEnvironment};
})();