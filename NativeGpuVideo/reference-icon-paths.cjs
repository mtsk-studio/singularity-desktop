const fs=require("fs"),vm=require("vm"),path=require("path");
const src=fs.readFileSync(path.join(__dirname,"../SingularityDesktop/WebWallpaper/index-v18-devour.html"),"utf8");
const p=src.slice(src.indexOf("const TURN=-1"),src.indexOf("function continuousCapture("));
const top=src.slice(src.indexOf("const TOP_IN="),src.indexOf("function topCenterCapture("));
const c=vm.createContext({});
vm.runInContext("const tau=Math.PI*2,clamp=(v,a=0,b=1)=>Math.min(b,Math.max(a,v)),mix=(a,b,t)=>a+(b-a)*t,smooth=t=>t*t*(3-2*t),random=i=>{let x=Math.sin(i*127.1+311.7)*43758.5453;return x-Math.floor(x)};let rot=0,span=1;const edgeAngle=()=>rot,discSpan=()=>span;function rotatePoint(px,py,x,y,a){const dx=px-x,dy=py-y;return [x+dx*Math.cos(a)-dy*Math.sin(a),y+dx*Math.sin(a)+dy*Math.cos(a)]}"+p+top,c);
const cases=[];
for(const edge of [false,true])for(const eject of [false,true])for(const j of [0,17,63])for(const t of [0,.13,.72,1.82,2.45,3.12,3.35,3.56,4.17,5.5,6.5,7.35,7.8]){
 c.q={edge,eject,j,t};const values=vm.runInContext("rot=.32;span=1.3;q.edge?continuousPath(960,540,200,300,1770,960,q.t,752.64,q.j,true,q.eject):topSpiralPath(960,540,200,300,1770,960,q.t,752.64,q.j,q.eject)",c);cases.push({...c.q,values});
}
fs.writeFileSync(process.argv[2],JSON.stringify(cases));console.log(cases.length+" reference icon paths");