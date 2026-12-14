const {test}=require('node:test');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');
const html=fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper/index-v18-devour.html'),'utf8').replace(/\r\n/g,'\n');
const watchdog=html.slice(html.indexOf('// Classic media watchdog:'),html.indexOf('// End classic media watchdog.'));
function fixture(){
 let now=100,video;
 const context=vm.createContext({
  performance:{now:()=>now},document:{createElement:()=>({getContext:()=>({drawImage:v=>video=v,getImageData:()=>({data:new Uint8ClampedArray(4096).fill(video.dark?0:128)})})})},
  V:{},motionFailed:new Set(),dirty:false,renderPolicyKey:'',renderMode:()=>{}
 });
 const make=(extra={})=>({readyState:4,videoWidth:1440,currentTime:0,paused:false,error:null,dataset:{motion:'half'},dark:false,loads:0,playbackRate:1,load(){this.loads++},play(){this.paused=false;return Promise.resolve()},pause(){this.paused=true},addEventListener(){},...extra});
 context.V.edge=make();
 vm.runInContext(watchdog,context);
 return {context,v:context.V.edge,watch:(t,play=true)=>{now=t;return vm.runInContext('watchMedia("edge",'+play+')',context)},state:()=>vm.runInContext('videoHealth(V.edge)',context),make};
}
test('all inline and external renderer scripts parse',()=>{
 for(const m of html.matchAll(/<script(?:\s[^>]*)?>([\s\S]*?)<\/script>/gi))if(m[1].trim())new vm.Script(m[1]);
 for(const file of ['gravity-renderer.js','space-environment.js','singularity-audio.js','void-depth.js'])new vm.Script(fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper',file),'utf8'));
});
test('undecoded and black frames stay on poster; valid frame activates video',()=>{
 const f=fixture();f.v.readyState=1;assert.equal(f.watch(100),false);f.v.readyState=4;f.v.dark=true;assert.equal(f.watch(1200),false);f.v.dark=false;f.v.currentTime=1;assert.equal(f.watch(2300),true);
});
test('playback stall selects poster and reloads; later good frame recovers',()=>{
 const f=fixture();assert.equal(f.watch(100),true);assert.equal(f.watch(5200),false);assert.equal(f.watch(6300),false);assert.equal(f.v.loads,1);f.v.currentTime=2;assert.equal(f.watch(7400),true);
});
test('repeated decode errors eventually use original WebM and remain on poster',()=>{
 const f=fixture();f.v.error={code:3};assert.equal(f.watch(100),false);f.watch(1200);f.watch(6300);f.watch(11400);f.watch(16500);assert.equal(f.v.loads,3);assert.equal(f.v.src,'edge-fast.webm');assert.equal(f.context.motionFailed.has('edge:half'),true);assert.equal(f.watch(22000),false);
});
test('intentional fullscreen pause does not trigger a reload and resume resets progress',()=>{
 const f=fixture();assert.equal(f.watch(100),true);assert.equal(f.watch(6100,false),true);assert.equal(f.watch(40000,false),true);assert.equal(f.v.loads,0);assert.equal(f.watch(41000,true),true);assert.equal(f.v.loads,0);
});
test('media health belongs to individual video elements',()=>{
 const f=fixture();assert.equal(f.watch(100),true);f.context.V.edge=f.make({dark:true});assert.equal(f.watch(200),false);
});
test('render and devour fallback policies consult media health',()=>{
 assert.match(html,/P\[k\]\.classList\.toggle\("active",selected&&\(mode==="static"\|\|mode==="video"&&!mediaDrawable\(V\[k\]\)\)\)/);
 assert.match(html,/mediaDrawable\(V\[k\]\)&&frameHasLight\(V\[k\]\)/);
 assert.match(html,/observeMedia\(k,next\)/);
 assert.match(html,/setTimeout\(reject,12000\)/);
});
test('star worker timeout falls back to CPU, including postMessage error',()=>{
 const end=html.indexOf('try{\n const src=',html.indexOf('let starWorker=null'));
 const source=html.slice(html.indexOf('let starWorker=null'),end);
 let draws=0,terminated=0,now=0;
 const ctx=vm.createContext({performance:{now:()=>now},URL:{revokeObjectURL(){}},s:{holeEnabled:true},innerWidth:1920,innerHeight:1080,displayDisk:()=>700,drawStarsCPU:()=>draws++,starKey:'',worker:{terminate:()=>terminated++,postMessage(){}}});
 vm.runInContext(source,ctx);
 vm.runInContext('starWorker=worker;sendStars({})',ctx);vm.runInContext('checkStarWorker(4999)',ctx);assert.equal(draws,0);
 vm.runInContext('checkStarWorker(5001)',ctx);assert.equal(draws,1);assert.equal(terminated,1);
 ctx.worker.postMessage=()=>{throw new Error('worker failure')};
 vm.runInContext('starWorker=worker;sendStars({})',ctx);assert.equal(draws,2);
});
test('third successful reload may play despite capped reload attempts',async()=>{
 const f=fixture();f.v.error={code:3};f.v.load=function(){this.loads++;this.paused=true;};
 for(const t of [100,1200,6300,11400]){f.watch(t);await new Promise(resolve=>setImmediate(resolve));}
 assert.equal(f.v.loads,3);
 f.v.error=null;f.v.readyState=4;f.v.currentTime=0;f.v.paused=true;
 assert.equal(f.watch(12500),true);assert.equal(f.v.paused,false);
 f.v.currentTime=1;assert.equal(f.watch(13600),true);
});
test('shutdown reuses Classic restoration and only changes scatter and final blackout',()=>{
 const cinematic=fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper/devour-cinematic.html'),'utf8');
 for(const m of cinematic.matchAll(/<script(?:\s[^>]*)?>([\s\S]*?)<\/script>/gi))if(m[1].trim())new vm.Script(m[1]);
 assert.match(cinematic,/shutdownExit>\.5\)farR\*=3\.5/);
 assert.match(cinematic,/if\(shutdownExit<\.5\)pos=clamp/);
 assert.match(cinematic,/config\.shutdown\?3\.5:1/);
 assert.match(cinematic,/state==='shutdown-final'[^\n]*renderRestore\(t\)/);
 assert.match(cinematic,/shade\.style\.opacity=String\(smooth\(clamp\(\(t-5\.15\)\/\.85\)\)\)/);
 assert.doesNotMatch(cinematic,/function shutdownFinal\(/);
});
test('silent star loss checks one raster sample and skips inactive scenes',()=>{
 const src=html.slice(html.indexOf('let starProbe='),html.indexOf('let starBuffer='));
 let reads=0,recoveries=0,alpha=110;
 const ctx=vm.createContext({
  innerWidth:800,innerHeight:600,starsCanvas:{width:800,height:600},starCtx:{},
  starInFlight:false,starScheduled:false,environmentRestorePending:false,
  s:{stars:100,renderer:"video",holeEnabled:true},SingularitySpace:{invalidateEnvironment(){}},
  restoreEnvironment(){recoveries++},
  document:{hidden:false,documentElement:{classList:{contains:()=>false}},
   createElement:()=>({getContext:()=>({
    drawImage:(surface,x,y,w,h)=>{assert.equal(surface,ctx.starsCanvas);assert.deepEqual([x,y,w,h],[10,1,1,1])},
    getImageData(){reads++;return {data:[0,0,0,alpha]}}
   })})}
 });
 vm.runInContext(src+';starProbe=810',ctx);
 const check=now=>vm.runInContext('checkStarSurface('+now+')',ctx);
 check(0);assert.equal(reads,1);assert.equal(recoveries,0);
 alpha=0;check(4999);assert.equal(reads,1);
 check(5000);assert.equal(recoveries,1);
 ctx.s.batteryRestricted=true;check(10000);
 ctx.s.batteryRestricted=false;ctx.s.stars=0;check(15000);
 ctx.s.stars=100;ctx.s.renderer='static';check(20000);
 ctx.s.renderer='video';ctx.starInFlight=true;check(25000);
 assert.equal(reads,2);assert.equal(recoveries,1);
});
