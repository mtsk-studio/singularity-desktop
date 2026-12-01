const fs=require('fs'),vm=require('vm'),path=require('path');
const h=fs.readFileSync(path.join(__dirname,'../SingularityDesktop/WebWallpaper/space-environment.js'),'utf8');
const src=h.slice(h.indexOf('const tau='),h.indexOf(' function stats('));
const canvases=[];
const document={createElement(){const c={width:0,height:0,data:null,getContext(){return {createImageData(w,h){return {data:new Uint8ClampedArray(w*h*4)}},putImageData(im){c.data=im.data}}}};canvases.push(c);return c}};
const context=vm.createContext({document});
vm.runInContext(src+";globalThis.out=[...rocks(),nebula()].map(c=>c.data)",context);
context.out.forEach((a,i)=>fs.writeFileSync(path.join(process.argv[2],i+'.rgba'),Buffer.from(a.buffer)));
console.log('Generated 16 original rock sprites and original nebula pixels.');