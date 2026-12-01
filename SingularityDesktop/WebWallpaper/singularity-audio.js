/* Original, local sound effects. No network or microphone access. */
window.SingularityAudio=(()=>{
 const names=['devour','rebirth','void','icon-edge-in','icon-top-in','icon-direct-in','icon-edge-out','icon-top-out'];
 let ctx=null,master=null,compressor=null,volume=.65,enabled=true,failed=false;
 const buffers=new Map(),voices=new Map(),pendingLoads=new Map();
 function ensure(n){if(buffers.has(n))return Promise.resolve(buffers.get(n));if(pendingLoads.has(n))return pendingLoads.get(n);init();const p=fetch("audio/"+n+".wav").then(r=>{if(!r.ok)throw Error(n+" "+r.status);return r.arrayBuffer()}).then(a=>ctx.decodeAudioData(a)).then(b=>{buffers.delete(n);buffers.set(n,b);while(buffers.size>8||[...buffers.values()].reduce((sum,v)=>sum+v.length*v.numberOfChannels*4,0)>24*1024*1024){const oldest=buffers.keys().next().value;if(oldest===n)break;buffers.delete(oldest);}return b;}).finally(()=>pendingLoads.delete(n));pendingLoads.set(n,p);return p;}
 function init(){
  if(ctx)return;
  ctx=new (window.AudioContext||window.webkitAudioContext)();
  master=ctx.createGain();master.gain.value=enabled?volume:0;
  compressor=ctx.createDynamicsCompressor();compressor.threshold.value=-13;compressor.knee.value=20;compressor.ratio.value=5;compressor.attack.value=.004;compressor.release.value=.24;master.connect(compressor);compressor.connect(ctx.destination);
 }
 function preload(selection=names){
  try{init();return Promise.all(selection.map(n=>ensure(n).catch(e=>console.warn('Sound asset:',e)))).then(a=>a.some(Boolean));}
  catch(e){failed=true;return Promise.resolve(false);}
 }
 function configure(on,v){enabled=on!==false;volume=Math.max(0,Math.min(1,Number(v??65)/100));if(master)master.gain.setTargetAtTime(enabled?volume:0,ctx.currentTime,.025);if(!enabled)stopAll();}
 function stop(key){const voice=voices.get(key);if(!voice)return;voices.delete(key);voice.cancelled=true;if(voice.node){try{voice.node.stop();}catch{}}}
 function stopAll(){for(const k of [...voices.keys()])stop(k);}
 function stopPrefix(prefix){for(const k of [...voices.keys()])if(k.startsWith(prefix))stop(k);}
 function play(key,name,age=0,level=1,pan=0,loop=false){
  if(!enabled||voices.has(key)||failed)return;
  const stamp=performance.now(),v={cancelled:false,node:null,name,offset:Math.max(0,age)};voices.set(key,v);
  void (async()=>{try{
   if(v.cancelled||!enabled)return;
   const b=await ensure(name);await ctx.resume();if(v.cancelled||!enabled||ctx.state!=='running')return;
   let offset=v.offset+(performance.now()-stamp)/1000;if(!b)return;if(loop)offset%=b.duration;else if(offset>=b.duration)return;
   const node=ctx.createBufferSource(),gain=ctx.createGain();node.buffer=b;node.loop=loop;gain.gain.value=Math.max(0,Math.min(1,level));
   const p=ctx.createStereoPanner();p.pan.value=Math.max(-1,Math.min(1,pan));node.connect(gain);gain.connect(p);p.connect(master);v.node=node;v.offset=offset;
   node.onended=()=>{try{node.disconnect();gain.disconnect();p.disconnect();}catch{}if(voices.get(key)===v){voices.delete(key);}};
   node.start(0,offset);
  }catch(e){console.warn('Sound playback:',e);}finally{if(!v.node&&voices.get(key)===v)voices.delete(key);}})();
 }
 function releaseLong(){for(const name of buffers.keys())if(!name.startsWith("icon-"))buffers.delete(name);}
 function status(){return {state:ctx?.state??'none',loaded:buffers.size,enabled,volume,voices:[...voices.entries()].map(([key,v])=>({key,name:v.name,started:!!v.node,offset:v.offset})),durations:Object.fromEntries([...buffers].map(([n,b])=>[n,b.duration]))};}
 return {preload,ensure,configure,play,stop,stopAll,stopPrefix,releaseLong,status};
})();
