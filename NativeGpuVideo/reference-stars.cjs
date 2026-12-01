const fs=require('fs'),vm=require('vm'),crypto=require('crypto'),path=require('path');
const h=fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper/index-v18-devour.html'),'utf8');
const geometry=h.slice(h.indexOf('function buildStarRegion('),h.indexOf('let starBuffer=null'));
const context=vm.createContext({console});
vm.runInContext("const random=i=>{let x=Math.sin(i*127.1+311.7)*43758.5453;return x-Math.floor(x)};"+geometry,context);
const configs=[{W:1920,H:1080,n:10000,disk:752.64,style:'edge',span:1,angle:0,motion:false},{W:1920,H:1080,n:10000,disk:752.64,style:'top',span:1,angle:0,motion:true},{W:1920,H:1080,n:10000,disk:700,style:'edge',span:1.3,angle:.32,motion:true}];
for(let i=0;i<configs.length;i++){
 const q=configs[i];context.q=q;const pixels=vm.runInContext("q.region=q.style==='edge'?stretchedRegion(q.span):starRegions.top;var p=new Uint32Array(q.W*q.H);rasterLensedStars(p,makeStarPositions(q.W,q.H),q);p",context);
 const b=Buffer.from(pixels.buffer);console.log(i,crypto.createHash('sha256').update(b).digest('hex'));fs.writeFileSync(path.join(process.argv[2],i+'.rgba'),b);
 // Separate context variable declarations for the next case.
 vm.runInContext("p=null",context);
}