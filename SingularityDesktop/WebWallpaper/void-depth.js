/* Void-only textured depth mesh. One source video, no second hole or star field. */
window.VoidDepth=(()=>{
 const cv=document.getElementById('void-depth');let gl=null,p=null,b=null,idx=null,tex=null,U={},count=0,ready=false;
 function init(){
  if(gl)return ready;
  try{
   gl=cv.getContext('webgl',{alpha:false,antialias:true,depth:true,preserveDrawingBuffer:false});
   if(!gl)return false;
   function shader(type,source){const h=gl.createShader(type);gl.shaderSource(h,source);gl.compileShader(h);if(!gl.getShaderParameter(h,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(h));return h;}
   const vs='attribute vec2 point;uniform vec2 screen,eye;uniform float extent,angle,edge,amount;varying vec2 uv;varying float nearLip,farLip;void main(){uv=point*.5+.5;float r=length(point),h=edge>.5?.197:.203;float inner=exp(-pow((r-h)/.075,2.));float outer=exp(-pow((r-.53)/.28,2.));float front=clamp(point.y/max(r,.001),-1.,1.);float z=(inner*.67+outer*.22)*front+inner*.13; if(edge>.5)z*=.72;nearLip=inner*max(front,0.);farLip=inner*max(-front,0.);float perspective=1./(1.-z*.035*amount);vec2 pos=(point+eye*z*.021*amount)*extent*perspective;float c=cos(angle),s=sin(angle);pos=vec2(c*pos.x-s*pos.y,s*pos.x+c*pos.y);gl_Position=vec4(pos.x/screen.x*2.,-pos.y/screen.y*2.,-z*.25,1.);}';
   const fs='precision highp float;uniform sampler2D image;uniform float amount;varying vec2 uv;varying float nearLip,farLip;void main(){vec3 c=texture2D(image,uv).rgb;float l=max(c.r,max(c.g,c.b));float mask=smoothstep(.008,.045,l);c*=smoothstep(.006,.026,l)*(1.+amount*mask*(nearLip*.24-farLip*.16));gl_FragColor=vec4(c,1.);}';
   p=gl.createProgram();gl.attachShader(p,shader(gl.VERTEX_SHADER,vs));gl.attachShader(p,shader(gl.FRAGMENT_SHADER,fs));gl.linkProgram(p);if(!gl.getProgramParameter(p,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(p));gl.useProgram(p);
   for(const n of ['screen','eye','extent','angle','edge','amount','image'])U[n]=gl.getUniformLocation(p,n);
   const n=96,v=[],i=[];for(let y=0;y<=n;y++)for(let x=0;x<=n;x++)v.push(2*x/n-1,2*y/n-1);
   for(let y=0;y<n;y++)for(let x=0;x<n;x++){const a=y*(n+1)+x;i.push(a,a+1,a+n+1,a+1,a+n+2,a+n+1);}
   b=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,b);gl.bufferData(gl.ARRAY_BUFFER,new Float32Array(v),gl.STATIC_DRAW);
   const loc=gl.getAttribLocation(p,'point');gl.enableVertexAttribArray(loc);gl.vertexAttribPointer(loc,2,gl.FLOAT,false,0,0);
   idx=gl.createBuffer();gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER,idx);gl.bufferData(gl.ELEMENT_ARRAY_BUFFER,new Uint16Array(i),gl.STATIC_DRAW);count=i.length;
   tex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,tex);for(const [a,b] of [[gl.TEXTURE_MIN_FILTER,gl.LINEAR],[gl.TEXTURE_MAG_FILTER,gl.LINEAR],[gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE],[gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE]])gl.texParameteri(gl.TEXTURE_2D,a,b);
   gl.uniform1i(U.image,0);gl.enable(gl.DEPTH_TEST);gl.depthFunc(gl.LEQUAL);gl.clearColor(0,0,0,1);ready=true;return true;
  }catch(e){console.warn('Void depth unavailable',e);return false;}
 }
 function draw(video,w,h,extent,angle,edge,t,amount){
  if(!init()||video.readyState<2||gl.isContextLost())return false;
  try{
   if(cv.width!==w||cv.height!==h){cv.width=w;cv.height=h;}
   gl.viewport(0,0,w,h);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);gl.useProgram(p);
   gl.uniform2f(U.screen,w,h);gl.uniform2f(U.eye,Math.sin(t*.55),Math.sin(t*.37+.4)*.65);gl.uniform1f(U.extent,extent);gl.uniform1f(U.angle,angle);gl.uniform1f(U.edge,edge?1:0);gl.uniform1f(U.amount,amount);
   gl.bindTexture(gl.TEXTURE_2D,tex);gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,video);
   gl.drawElements(gl.TRIANGLES,count,gl.UNSIGNED_SHORT,0);
   return gl.getError()===gl.NO_ERROR;
  }catch(e){return false;}
 }
 function hide(){cv.style.display='none';cv.style.opacity='0';}
 return {draw,hide,status:()=>({ready,triangles:count/3})};
})();


