// Native port of Singularity's existing bounded Schwarzschild visualization.
// Texture dimensions: (steps + 1) x orbitRows, DXGI_FORMAT_R32_FLOAT.
cbuffer GravityParameters : register(b0) {
 float2 resolution;
 float top, clock;
 float temperature, brightness, glow, activity;
 int steps, palette, discStyle;
 float orbitRows;
};
Texture2D<float> orbitTable : register(t0);
float4 VSMain(uint id:SV_VertexID):SV_Position {
 float2 p=float2((id << 1) & 2, id & 2);
 return float4(p*float2(2,-2)+float2(-1,1),0,1);
}
static const float PI=3.14159265359;
// Temperature is an artistic visible-light scale. Keep a white-hot inner
// surface and progressively redder outer material before applying a palette.
float3 heat(float k){
 float3 warm=lerp(float3(1.,.22,.045),float3(1.,.76,.43),smoothstep(1600.,4900.,k));
 float3 white=lerp(warm,float3(1.,.965,.915),smoothstep(4400.,6800.,k));
 return lerp(white,float3(.63,.80,1.),smoothstep(6900.,12000.,k));
}
float3 tint(float k){
 float f=smoothstep(.38,1.28,k/max(temperature,1.));
 if(palette==1)return lerp(float3(.95,.25,.055),float3(1.,.84,.49),f);
 if(palette==2)return lerp(float3(.095,.28,.90),float3(.81,.97,1.),f);
 if(palette==3)return lerp(float3(.27,.075,.74),float3(.96,.62,1.),f);
 if(palette==4)return float3(.94,.97,1.);
 if(palette==5)return float3(1.,.21,.12);
 if(palette==6)return lerp(float3(.025,.47,.40),float3(.68,1.,.75),f);
 return heat(k);
}
float hash(float2 p){p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y);}
float discNoise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1.),f.x),f.y);}
// Differential rotation in the disc plane, shared by direct and lensed
// images. Two overlapping ages limit shear without a visible clock reset.
float eddies(float radius,float angle,float omega,float age){
 float a=angle-omega*age;
 float2 unit=float2(cos(a),sin(a));
 float2 p=unit*(radius*.36);
 float warp=discNoise(p*1.65);
 float r=radius+.53*(warp-.5);
 float grain=discNoise(float2(r*4.8+unit.y*1.7,p.x*.8+unit.y*2.));
 float streak=discNoise(float2(r*12.7+unit.x*2.8,p.y*1.3+unit.x));
 return .38*warp+.41*grain+.21*streak;
}
float flow(float r,float ang){
 float omega=.64*pow(8./r,1.5);
 float t=frac(clock/12.);
 float blend=smoothstep(0.,.5,abs(t-.5));
 float v=lerp(eddies(r,ang,omega,t*12.),eddies(r,ang,omega,frac(t+.5)*12.),blend);
 float rings=discNoise(float2(r*6.8,3.));
 return max(.18,.91+(v-.5)*(discStyle==2?2.15:1.52)+.26*(rings-.5));
}
float2 deriv(float2 z){return float2(z.y,-z.x+3.*z.x*z.x);}
float3 pos(float3 e0,float3 e1,float phi,float u){return (e0*cos(phi)+e1*sin(phi))/max(u,.00001);}
float4 PSMain(float4 pixel:SV_Position):SV_Target{
 float2 uv=(float2(pixel.x,resolution.y-pixel.y)-.5*resolution)/resolution.x*50.;
 float impact=length(uv);
 if(impact>24.8){return ((float4)0.0);}
 float3 cam=normalize(lerp(float3(0.,.085,1.),float3(0.,1.,0.),top));
 float3 right=float3(1.,0.,0.),up=normalize(cross(cam,right));
 float3 start=cam*64.+right*uv.x+up*uv.y,dir=-cam;
 float3 e0=normalize(start),tangent=dir-e0*dot(dir,e0);
 float tangentLength=length(tangent);
 if(tangentLength<.000001){return float4(0.,0.,0.,1.);}
 float3 e1=tangent/tangentLength;
 float u=1./length(start),p=-dot(dir,e0)*u/tangentLength;
 float dphi=5.9/float(steps);
 float3 col=((float3)0.0);float alpha=0.,shadow=1.-smoothstep(5.05,5.27,impact);
 // Plane crossings are analytic in the fixed orbital plane. The lookup stores
 // the same RK2 integration at discrete angular steps for every impact radius.
 float first=(frac((atan2(-e0.y,e1.y)+PI)/PI)*PI);
 for(int i=0;i<2;i++){
  float phi=first+float(i)*PI;
  if(phi>=5.9||alpha>.98)break;
  float sampleIndex=phi/dphi;
  int j=min(steps-1,int(floor(sampleIndex)));
  float row=clamp(impact/24.8*(orbitRows-1.),0.,orbitRows-1.);
  int lo=int(floor(row)),hi=min(int(orbitRows)-1,lo+1);
  float a0=orbitTable.Load(int3(j,lo,0)),a1=orbitTable.Load(int3(j,hi,0));
  float b0=orbitTable.Load(int3(j+1,lo,0)),b1=orbitTable.Load(int3(j+1,hi,0));
  float u0,u1;
  if(min(min(a0,a1),min(b0,b1))>0.){u0=lerp(a0,a1,frac(row));u1=lerp(b0,b1,frac(row));}
  else if(frac(row)<.5){u0=a0;u1=b0;}else{u0=a1;u1=b1;}
  if(u0<=0.||u1<=0.)continue;
  float phi0=float(j)*dphi,phi1=phi0+dphi;
  float3 previous=pos(e0,e1,phi0,u0),q=pos(e0,e1,phi1,u1);
  float t=clamp(previous.y/(previous.y-q.y),0.,1.);
  if(abs(previous.y-q.y)<.0000001)t=frac(sampleIndex);
  float3 hit=lerp(previous,q,t);float r=length(hit.xz);
  if(r>6.&&r<22.){
    float ang=atan2(hit.z,hit.x);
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
     float screenInterior=lerp(1.-smoothstep(.38,1.10,abs(uv.y)),smoothstep(8.0,10.0,impact),top);
     float motion=radialInterior*screenInterior*smoothstep(7.3,9.5,impact)*(i==0?1.:0.);
     bands=lerp(.73,bands,motion*.40);
    }
    // Frequency shift for circular emitters, approximating the camera at
    // infinity. Projected angular momentum vanishes exactly in Top view.
    float omega=1./(r*sqrt(r));
    float shift=sqrt(1.-3./r)/max(.35,1.-uv.x*cam.z*omega);
    float beam=shift*shift*shift;
    float energy=inner*outer*emiss*bands*turbulent*beam*1.55;
    float a=clamp(inner*outer*(.74+.25*emiss),0.,.99);
    float3 c=tint(temperature*profile*shift*1.30)*energy*brightness*(1.+.12*activity);
    c+=float3(1.,.91,.78)*max(energy-1.1,0.)*.12;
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
  col=lerp(tint(temperature)*rim*brightness,col,fade);
  alpha=lerp(max(shadow,clamp(rim,0.,.9)),alpha,fade);
    // Opaque emitting contours prevent fast background stars from blinking
    // through the lensed arcs. A smooth static coverage ramp avoids hard edges.
    alpha=max(alpha,smoothstep(.001,.035,alpha));
    // Single-hue luminance mapping: no animated RGB hue shifts in crimson.
    col=((float3)max(col.r,0.))*float3(1.,.205,.115);
 }
 if(alpha<.002){return ((float4)0.0);}
 // Tone mapping, output non-premultiplied for the WebGL canvas.
 float3 rgb=((float3)1.0)-exp(-max(col,((float3)0.0))*1.55);
 return float4(rgb/max(alpha,.001),alpha);
}