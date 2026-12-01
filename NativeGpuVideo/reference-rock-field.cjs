const fs=require('fs'),vm=require('vm'),path=require('path');
const source=fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper/space-environment.js'),'utf8');
const c=vm.createContext({window:{}});
vm.runInContext(source,c);
const out=vm.runInContext(`(()=>{
const field=window.SingularitySpace.createField(18731),s={stars:10000,spaceDebris:true,debrisDensity:65,debrisSize:50,debrisDrift:35,radiusRatio:220/1080,batteryRestricted:false,renderer:'video',devourSpeed:100},W=1920,H=1080,disk=752.64,states=[];
field.advance(W,H,s,disk,0);states.push(field.snapshot());
for(let i=0;i<1200;i++)field.advance(W,H,s,disk,.05);states.push(field.snapshot());
const previous=field.snapshot();
for(let i=0;i<240;i++)field.advance(W,H,s,disk,.05,'absorb',(i+1)/240);states.push(field.snapshot());
field.reform(W,H,s,disk,previous);field.restorePath(W,H,s,disk,4.2,false);states.push(field.snapshot());
field.restorePath(W,H,s,disk,6.4,true);states.push(field.snapshot());
field.restore(previous,W,H);states.push(field.snapshot());
return states;})()`,c);
fs.writeFileSync(process.argv[2],JSON.stringify(out));
console.log('JavaScript reference: '+out.map(s=>s.items.length).join(', ')+' rocks across six checkpoints');