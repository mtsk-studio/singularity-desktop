/* Opt-in, bounded Schwarzschild-inspired GPU ray renderer.
 * Integrates u'' + u = 3u² in the photon orbital plane (G=c=M=1).
 * A finite camera, thin emissive disk, simplified Doppler/thermal colors, no spin or
 * radiative transfer: physically motivated visualization, not a scientific simulation.
 * Default app path remains the original video and never constructs this context.
 */
(function(){
"use strict";
const VS="#version 300 es\nin vec2 p;void main(){gl_Position=vec4(p,0.,1.);}";
const FS=`#version 300 es
precision highp float;
out vec4 frag;
uniform vec2 resolution;
uniform float top,clock,temperature,brightness,glow,activity;
uniform int steps,palette,discStyle;
uniform highp sampler2D orbitTable;
uniform float orbitRows;
const float PI=3.14159265359;
// Temperature is an artistic visible-light scale. Keep a white-hot inner
// surface and progressively redder outer material before applying a palette.
vec3 heat(float k){
 vec3 warm=mix(vec3(1.,.22,.045),vec3(1.,.76,.43),smoothstep(1600.,4900.,k));
 vec3 white=mix(warm,vec3(1.,.965,.915),smoothstep(4400.,6800.,k));
 return mix(white,vec3(.63,.80,1.),smoothstep(6900.,12000.,k));
}
vec3 tint(float k){
 float f=smoothstep(.38,1.28,k/max(temperature,1.));
 if(palette==1)return mix(vec3(.95,.25,.055),vec3(1.,.84,.49),f);
 if(palette==2)return mix(vec3(.095,.28,.90),vec3(.81,.97,1.),f);
 if(palette==3)return mix(vec3(.27,.075,.74),vec3(.96,.62,1.),f);
 if(palette==4)return vec3(.94,.97,1.);
 if(palette==5)return vec3(1.,.21,.12);
 if(palette==6)return mix(vec3(.025,.47,.40),vec3(.68,1.,.75),f);
 return heat(k);
}
float hash(vec2 p){p=fract(p*vec2(123.34,456.21));p+=dot(p,p+45.32);return fract(p.x*p.y);}
float noise(vec2 p){vec2 i=floor(p),f=fract(p);f=f*f*(3.-2.*f);return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+1.),f.x),f.y);}
// Differential rotation in the disc plane, shared by direct and lensed
// images. Two overlapping ages limit shear without a visible clock reset.
float eddies(float radius,float angle,float omega,float age){
 float a=angle-omega*age;
 vec2 unit=vec2(cos(a),sin(a));
 vec2 p=unit*(radius*.36);
 float warp=noise(p*1.65);
 float r=radius+.53*(warp-.5);
 float grain=noise(vec2(r*4.8+unit.y*1.7,p.x*.8+unit.y*2.));
 float streak=noise(vec2(r*12.7+unit.x*2.8,p.y*1.3+unit.x));
 return .38*warp+.41*grain+.21*streak;
}
float flow(float r,float ang){
 float omega=.64*pow(8./r,1.5);
 float t=fract(clock/12.);
 float blend=smoothstep(0.,.5,abs(t-.5));
 float v=mix(eddies(r,ang,omega,t*12.),eddies(r,ang,omega,fract(t+.5)*12.),blend);
 float rings=noise(vec2(r*6.8,3.));
 return max(.18,.91+(v-.5)*(discStyle==2?2.15:1.52)+.26*(rings-.5));
}
vec2 deriv(vec2 z){return vec2(z.y,-z.x+3.*z.x*z.x);}
vec3 pos(vec3 e0,vec3 e1,float phi,float u){return (e0*cos(phi)+e1*sin(phi))/max(u,.00001);}
void main(){
 vec2 uv=(gl_FragCoord.xy-.5*resolution)/resolution.x*50.;
 float impact=length(uv);
 if(impact>24.8){frag=vec4(0.);return;}
 vec3 cam=normalize(mix(vec3(0.,.085,1.),vec3(0.,1.,0.),top));
 vec3 right=vec3(1.,0.,0.),up=normalize(cross(cam,right));
 vec3 start=cam*64.+right*uv.x+up*uv.y,dir=-cam;
 vec3 e0=normalize(start),tangent=dir-e0*dot(dir,e0);
 float tangentLength=length(tangent);
 if(tangentLength<.000001){frag=vec4(0.,0.,0.,1.);return;}
 vec3 e1=tangent/tangentLength;
 float u=1./length(start),p=-dot(dir,e0)*u/tangentLength;
 float dphi=5.9/float(steps);
 vec3 col=vec3(0.);float alpha=0.,shadow=1.-smoothstep(5.05,5.27,impact);
 // Plane crossings are analytic in the fixed orbital plane. The lookup stores
 // the same RK2 integration at discrete angular steps for every impact radius.
 float first=mod(atan(-e0.y,e1.y)+PI,PI);
 for(int i=0;i<2;i++){
  float phi=first+float(i)*PI;
  if(phi>=5.9||alpha>.98)break;
  float sampleIndex=phi/dphi;
  int j=min(steps-1,int(floor(sampleIndex)));
  float row=clamp(impact/24.8*(orbitRows-1.),0.,orbitRows-1.);
  int lo=int(floor(row)),hi=min(int(orbitRows)-1,lo+1);
  float a0=texelFetch(orbitTable,ivec2(j,lo),0).r,a1=texelFetch(orbitTable,ivec2(j,hi),0).r;
  float b0=texelFetch(orbitTable,ivec2(j+1,lo),0).r,b1=texelFetch(orbitTable,ivec2(j+1,hi),0).r;
  float u0,u1;
  if(min(min(a0,a1),min(b0,b1))>0.){u0=mix(a0,a1,fract(row));u1=mix(b0,b1,fract(row));}
  else if(fract(row)<.5){u0=a0;u1=b0;}else{u0=a1;u1=b1;}
  if(u0<=0.||u1<=0.)continue;
  float phi0=float(j)*dphi,phi1=phi0+dphi;
  vec3 previous=pos(e0,e1,phi0,u0),q=pos(e0,e1,phi1,u1);
  float t=clamp(previous.y/(previous.y-q.y),0.,1.);
  if(abs(previous.y-q.y)<.0000001)t=fract(sampleIndex);
  vec3 hit=mix(previous,q,t);float r=length(hit.xz);
  if(r>6.&&r<22.){
    float ang=atan(hit.z,hit.x);
    float outerLimit=discStyle==1?16.:discStyle==3?11.7:22.;
    float inner=smoothstep(6.,6.68,r),outer=1.-smoothstep(outerLimit*.78,outerLimit,r);
    // Thin-disc profile with the inner boundary at the Schwarzschild ISCO.
    float profile=pow(8./r,.75)*pow(max(.00001,(1.-sqrt(6./r))/.134),.25);
    float emiss=profile*profile;
    float bands=flow(r,ang);float turbulent=discStyle==3?.70:1.;
    if(palette==5){
     // Keep the entire lensed silhouette, including its upper/lower arcs,
     // stationary. Only the interior of the actual disc carries moving texture.
     float radialInterior=smoothstep(7.4,9.5,r)*(1.-smoothstep(outerLimit*.58,outerLimit*.79,r));
     float screenInterior=mix(1.-smoothstep(.38,1.10,abs(uv.y)),smoothstep(8.0,10.0,impact),top);
     float motion=radialInterior*screenInterior*smoothstep(7.3,9.5,impact)*(i==0?1.:0.);
     bands=mix(.73,bands,motion*.40);
    }
    // Frequency shift for circular emitters, approximating the camera at
    // infinity. Projected angular momentum vanishes exactly in Top view.
    float omega=1./(r*sqrt(r));
    float shift=sqrt(1.-3./r)/max(.35,1.-uv.x*cam.z*omega);
    float beam=shift*shift*shift;
    float energy=inner*outer*emiss*bands*turbulent*beam*1.55;
    float a=clamp(inner*outer*(.74+.25*emiss),0.,.99);
    vec3 c=tint(temperature*profile*shift*1.30)*energy*brightness*(1.+.12*activity);
    c+=vec3(1.,.91,.78)*max(energy-1.1,0.)*.12;
    col+=(1.-alpha)*a*c;alpha+=(1.-alpha)*a;
  }
 }
 // Narrow photon-ring enhancement; keep a sharply defined central shadow.
 float ringWidth=max(.079,38./resolution.x);
 float ringDistance=(impact-5.215)/ringWidth;
 float ring=exp(-ringDistance*ringDistance)*(discStyle==3?.68:.33)*glow;
 float haloDistance=(impact-5.30)/.65;
 float halo=exp(-haloDistance*haloDistance)*.06*glow;
 float light=ring+halo;
 col+=tint(temperature)*light*(1.-alpha)*brightness;
 alpha=max(alpha,max(shadow,clamp(light,0.,.9)));
 // Crimson's inner shadow is a stable, opaque black core, with a steady
 // red photon ring. Blend the moving disc in smoothly beyond the ring.
 if(palette==5){
  float fade=smoothstep(5.45,7.30,impact);
  float rim=light*smoothstep(5.02,5.24,impact);
  col=mix(tint(temperature)*rim*brightness,col,fade);
  alpha=mix(max(shadow,clamp(rim,0.,.9)),alpha,fade);
    // Opaque emitting contours prevent fast background stars from blinking
    // through the lensed arcs. A smooth static coverage ramp avoids hard edges.
    alpha=max(alpha,smoothstep(.001,.035,alpha));
    // Single-hue luminance mapping: no animated RGB hue shifts in crimson.
    col=vec3(max(col.r,0.))*vec3(1.,.205,.115);
 }
 if(alpha<.002){frag=vec4(0.);return;}
 // Tone mapping, output non-premultiplied for the WebGL canvas.
 vec3 rgb=vec3(1.)-exp(-max(col,vec3(0.))*1.55);
 frag=vec4(rgb/max(alpha,.001),alpha);
}`;
// The active GPU lookup owns the samples after upload. Do not retain a CPU copy per tier.
function orbitData(steps,rows){

 const stride=steps+1,data=new Float32Array(stride*rows),d=5.9/steps;data.fill(-1);
 for(let i=0;i<rows;i++){
  const impact=Math.max(.00001,24.8*i/(rows-1)),len=Math.hypot(64,impact);
  let u=1/len,p=64/(impact*len);data[i*stride]=u;
  for(let j=1;j<=steps;j++){
   const mu=u+.5*d*p,mp=p+.5*d*(-u+3*u*u);
   u+=d*mp;p+=d*(-mu+3*mu*mu);
   if(u<=0||u>.51)break;
   data[i*stride+j]=u;
   if(u<.015&&p<0)break;
  }
 }
 return data;
}
class GravityRenderer{
 constructor(canvas,onStatus=()=>{},testOptions={}){
  this.canvas=canvas;this.onStatus=onStatus;this.lost=false;this.disposed=false;this.scale=1;this.level=0;this.completedFrames=0;this.frames=0;this.busyFrames=0;
  const gl=canvas.getContext("webgl2",{alpha:true,premultipliedAlpha:false,antialias:false,depth:false,stencil:false,preserveDrawingBuffer:true,failIfMajorPerformanceCaveat:!testOptions.allowSoftware,powerPreference:"high-performance"});
  if(!gl)throw new Error("Hardware WebGL2 is unavailable");
  this.gl=gl;
  const dbg=gl.getExtension("WEBGL_debug_renderer_info");
  this.adapter=dbg?gl.getParameter(dbg.UNMASKED_RENDERER_WEBGL):gl.getParameter(gl.RENDERER);
  if(!testOptions.allowSoftware&&/swiftshader|llvmpipe|software|basic render|warp/i.test(this.adapter)){gl.getExtension("WEBGL_lose_context")?.loseContext();throw new Error("Software WebGL renderer rejected");}
  const compile=(type,src)=>{let sh=gl.createShader(type);gl.shaderSource(sh,src);gl.compileShader(sh);if(!gl.getShaderParameter(sh,gl.COMPILE_STATUS)){const error=gl.getShaderInfoLog(sh);gl.deleteShader(sh);throw new Error(error);}return sh;};
  let v=compile(gl.VERTEX_SHADER,VS),f=compile(gl.FRAGMENT_SHADER,FS),p=gl.createProgram();
  gl.attachShader(p,v);gl.attachShader(p,f);gl.linkProgram(p);gl.deleteShader(v);gl.deleteShader(f);
  if(!gl.getProgramParameter(p,gl.LINK_STATUS)){const err=gl.getProgramInfoLog(p);gl.deleteProgram(p);throw new Error(err);}
  this.program=p;this.buffer=gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,this.buffer);gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,3,-1,-1,3]),gl.STATIC_DRAW);
  this.vao=gl.createVertexArray();gl.bindVertexArray(this.vao);let pos=gl.getAttribLocation(p,"p");gl.enableVertexAttribArray(pos);gl.vertexAttribPointer(pos,2,gl.FLOAT,false,0,0);
  this.locations={};for(const n of ["resolution","top","clock","temperature","brightness","glow","activity","steps","palette","discStyle","orbitTable","orbitRows"])this.locations[n]=gl.getUniformLocation(p,n);
  this.orbits=new Map();this.loss=e=>{e.preventDefault();this.lost=true;this.onStatus("GPU context lost; video fallback");};
  canvas.addEventListener("webglcontextlost",this.loss);
  this.onStatus("Hardware renderer initialized: "+this.adapter);
 }
 // Render in bounded horizontal strips. Large targets use a full-resolution
 // offscreen framebuffer, then present only after the entire image is complete.
 // One outstanding GPU fence prevents a large command backlog.
 render(q,width,height){
  if(this.lost||this.disposed||this.gl.isContextLost())return false;
  const gl=this.gl,c=this.canvas,now=performance.now();
  if(this.fence){
   const result=gl.clientWaitSync(this.fence,0,0);
   if(result===gl.TIMEOUT_EXPIRED){this.busyFrames++;return true;}
   if(result===gl.WAIT_FAILED)return false;
   gl.deleteSync(this.fence);this.fence=null;this.progress=(this.progress||0)+1;
   if(this.presentPending){this.presentPending=false;this.completedFrames++;this.lastFrameMs=Math.max(1,now-this.job.started);this.job=null;return true;}
   if(this.job){
    const ms=now-this.submittedAt;
    if(ms<14)this.tilePixels=Math.min(4194304,this.tilePixels*1.5);
    else if(ms>50)this.tilePixels=Math.max(65536,this.tilePixels*.65);
   }
  }
  const disk=Math.max(1,q.displayDisk||width*(q.size||28)/100),extent=Math.ceil(disk*50/44);
  const tier=Math.max(0,["720p","1080p","1440p","4k","8k","16k"].indexOf(q.quality)),level=Math.max(0,tier-this.level),caps=[720,1080,1440,2160,4320,8640];
  const n=Math.min(caps[level],this.probeSize||caps[level]);
  const max=Math.min(gl.getParameter(gl.MAX_TEXTURE_SIZE),gl.getParameter(gl.MAX_RENDERBUFFER_SIZE),...gl.getParameter(gl.MAX_VIEWPORT_DIMS));
  if(caps[level]>max||n>max)throw new Error("Requested resolution exceeds GPU limits ("+max+" pixels per side)");
  // Keep the inexpensive direct path for small probes. Large targets get tiled;
  // the default drawing buffer is not resized until the new frame is complete.
  if(!this.job){
   this.frames++;this.actualTier=level;
   const tiled=n>=2160;
   if(tiled){
    if(this.targetSize!==n){
     if(this.targetTexture)gl.deleteTexture(this.targetTexture);
     if(this.targetFbo)gl.deleteFramebuffer(this.targetFbo);
     this.targetTexture=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,this.targetTexture);
     gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.LINEAR);
     gl.texStorage2D(gl.TEXTURE_2D,1,gl.RGBA8,n,n);
     this.targetFbo=gl.createFramebuffer();gl.bindFramebuffer(gl.FRAMEBUFFER,this.targetFbo);
     gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,this.targetTexture,0);
     if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE||gl.getError()!==gl.NO_ERROR)throw new Error("GPU framebuffer allocation failed");
     this.targetSize=n;
    }
    this.tilePixels=this.tilePixels||524288;
   }else{
    if(this.targetTexture)gl.deleteTexture(this.targetTexture);if(this.targetFbo)gl.deleteFramebuffer(this.targetFbo);this.targetTexture=this.targetFbo=null;this.targetSize=0;for(const d of this.downsample||[]){gl.deleteTexture(d.tex);gl.deleteFramebuffer(d.fbo);}this.downsample=[];
    if(c.width!==n||c.height!==n){c.width=n;c.height=n;}
   }
   this.job={n,level,q:{...q},y:0,tiled,extent,started:now};
  }
  const j=this.job;
  const span=q.style==="edge"?Math.max(.70,Math.min(1.60,(q.discSpan??100)/100)):1;
  c.style.width=extent+"px";c.style.height=extent+"px";c.style.minWidth=c.style.maxWidth=extent+"px";c.style.minHeight=c.style.maxHeight=extent+"px";c.style.left="50%";c.style.top="50%";c.style.transform="translate(-50%,-50%) rotate("+(q.style==="edge"?(q.rotation||0):0)+"deg) scaleX("+span+")";
  if(j.tiled&&j.y>=j.n){
   gl.disable(gl.SCISSOR_TEST);
   // Supersample the black hole, not the browser surface. Preserve display geometry
   // even at 16K. A staged GPU downsample combines samples rather than magnifying.
   const output=Math.min(j.n,Math.max(1,Math.ceil(extent*Math.min(2,Math.max(1,window.devicePixelRatio||1)))));
   let source=this.targetFbo,src=j.n;
   if(!this.downsample)this.downsample=[];
   let pass=0;
   while(src>output*2){
    const next=Math.max(output,Math.ceil(src/2));let d=this.downsample[pass];
    if(!d||d.size!==next){
     if(d){gl.deleteTexture(d.tex);gl.deleteFramebuffer(d.fbo);}
     const tex=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,tex);gl.texStorage2D(gl.TEXTURE_2D,1,gl.RGBA8,next,next);
     const fbo=gl.createFramebuffer();gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,tex,0);
     if(gl.checkFramebufferStatus(gl.FRAMEBUFFER)!==gl.FRAMEBUFFER_COMPLETE)throw new Error("GPU downsample allocation failed");
     d={tex,fbo,size:next};this.downsample[pass]=d;
    }
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER,source);gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,d.fbo);
    gl.blitFramebuffer(0,0,src,src,0,0,next,next,gl.COLOR_BUFFER_BIT,gl.LINEAR);
    source=d.fbo;src=next;pass++;
   }
   while(this.downsample.length>pass){const d=this.downsample.pop();gl.deleteTexture(d.tex);gl.deleteFramebuffer(d.fbo);}
   if(c.width!==output||c.height!==output){c.width=output;c.height=output;}
   gl.bindFramebuffer(gl.READ_FRAMEBUFFER,source);gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER,null);gl.blitFramebuffer(0,0,src,src,0,0,output,output,gl.COLOR_BUFFER_BIT,gl.LINEAR);gl.bindFramebuffer(gl.FRAMEBUFFER,null);
   this.actualResolution=j.n;this.actualTier=j.level;this.presentPending=true;
  }else{
   gl.bindFramebuffer(gl.FRAMEBUFFER,j.tiled?this.targetFbo:null);gl.viewport(0,0,j.n,j.n);gl.useProgram(this.program);gl.bindVertexArray(this.vao);
   const l=this.locations,v=j.q,steps=[112,144,176,224,224,224][j.level];
   if(!this.orbits)this.orbits=new Map();
   let lookup=this.orbits.get(steps);
   if(!lookup){
    const rows=Math.min(8192,gl.getParameter(gl.MAX_TEXTURE_SIZE)),tex=gl.createTexture();
    gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,tex);
    gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.NEAREST);gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MAG_FILTER,gl.NEAREST);
    gl.texImage2D(gl.TEXTURE_2D,0,gl.R32F,steps+1,rows,0,gl.RED,gl.FLOAT,orbitData(steps,rows));
    if(gl.getError()!==gl.NO_ERROR)throw new Error("GPU orbit lookup allocation failed");
    for(const previous of this.orbits.values())gl.deleteTexture(previous.tex);
    this.orbits.clear();
    lookup={tex,rows};this.orbits.set(steps,lookup);
   }
   gl.activeTexture(gl.TEXTURE0);gl.bindTexture(gl.TEXTURE_2D,lookup.tex);gl.uniform1i(l.orbitTable,0);gl.uniform1f(l.orbitRows,lookup.rows);
   gl.uniform2f(l.resolution,j.n,j.n);gl.uniform1f(l.top,v.style==="top"?1:0);gl.uniform1f(l.clock,(Number(v.time)||0)%12);gl.uniform1f(l.temperature,v.temperature||5500);gl.uniform1f(l.brightness,(v.brightness??100)/100);gl.uniform1f(l.glow,(v.glow??100)/100);gl.uniform1f(l.activity,v.activity||0);gl.uniform1i(l.steps,steps);gl.uniform1i(l.palette,Math.max(0,["original","amber","blue","violet","white","red","aurora"].indexOf(v.palette)));gl.uniform1i(l.discStyle,Math.max(0,["standard","thin","turbulent","photon"].indexOf(v.discStyle)));
   if(j.tiled){const h=Math.min(j.n-j.y,Math.max(1,Math.floor(this.tilePixels/j.n)));gl.enable(gl.SCISSOR_TEST);gl.scissor(0,j.y,j.n,h);j.y+=h;}
   else{gl.disable(gl.SCISSOR_TEST);this.actualResolution=j.n;this.actualTier=j.level;this.presentPending=true;}
   gl.drawArrays(gl.TRIANGLES,0,3);
  }
  this.fence=gl.fenceSync(gl.SYNC_GPU_COMMANDS_COMPLETE,0);this.submittedAt=now;gl.flush();return true;
 }
 resetJob(){
  const gl=this.gl;if(this.fence){gl.deleteSync(this.fence);this.fence=null;}
  this.job=null;this.presentPending=false;gl.disable(gl.SCISSOR_TEST);gl.bindFramebuffer(gl.FRAMEBUFFER,null);
  if(this.targetFbo)gl.deleteFramebuffer(this.targetFbo);if(this.targetTexture)gl.deleteTexture(this.targetTexture);
  this.targetFbo=this.targetTexture=null;this.targetSize=0;
  for(const d of this.downsample||[]){gl.deleteTexture(d.tex);gl.deleteFramebuffer(d.fbo);}this.downsample=[];
 }
 dispose(){if(this.disposed)return;this.disposed=true;this.canvas.removeEventListener("webglcontextlost",this.loss);const g=this.gl;if(this.fence)g.deleteSync(this.fence);if(this.targetFbo)g.deleteFramebuffer(this.targetFbo);if(this.targetTexture)g.deleteTexture(this.targetTexture);for(const d of this.downsample||[]){g.deleteTexture(d.tex);g.deleteFramebuffer(d.fbo);}for(const d of this.orbits?.values()||[])g.deleteTexture(d.tex);g.deleteVertexArray(this.vao);g.deleteBuffer(this.buffer);g.deleteProgram(this.program);g.getExtension("WEBGL_lose_context")?.loseContext();}
}
window.GravityRenderer=GravityRenderer;
})();
