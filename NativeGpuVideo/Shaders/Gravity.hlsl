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
float3 heat(float k){
 float t=clamp((k-2500.)/9500.,0.,1.);
 return lerp(float3(1.,.42,.10),float3(.55,.76,1.),smoothstep(.08,.9,t));
}
float3 tint(float k){
 if(palette==1)return float3(1.,.61,.21);
 if(palette==2)return float3(.20,.57,1.);
 if(palette==3)return float3(.70,.29,1.);
 if(palette==4)return float3(.94,.97,1.);
 if(palette==5)return float3(1.,.21,.12);
 return heat(k);
}
float hash(float2 p){p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y);}
float discNoise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1.),f.x),f.y);}
float flow(float r,float ang){
 // One continuous signed angular phase. In Edge view the visible pattern is
 // advected along the projected disc, avoiding a mirrored center-outward drift
 // across the near and lensed far images. Top retains circular orbital motion.
 float phase=clock*.85;
 float a=ang-phase*pow(8./max(r,6.),.85);
 float2 orbital=float2(cos(a),sin(a))*r*.43;
 float2 projected=float2(r*cos(ang)*.43-phase,r*.25+sin(ang)*.42);
 float2 p=lerp(projected,orbital,top);
 float v=.56+.25*discNoise(p*1.4)+.13*discNoise(p*3.7)+.07*discNoise(p*8.3);
 float filament=.85+.15*sin(r*3.3+discNoise(p*.9)*6.+lerp(p.x*.7,a*2.,top));
 if(discStyle==2){v=.39+.44*discNoise(p*2.)+.16*discNoise(p*6.5);filament=.76+.24*sin(r*4.+discNoise(p)*9.);}
 return v*filament;
}
float2 deriv(float2 z){return float2(z.y,-z.x+3.*z.x*z.x);}
float3 pos(float3 e0,float3 e1,float phi,float u){return (e0*cos(phi)+e1*sin(phi))/max(u,.00001);}
float4 PSMain(float4 pixel:SV_Position):SV_Target{
 float2 uv=(float2(pixel.x,resolution.y-pixel.y)-.5*resolution)/resolution.x*50.;
 float impact=length(uv);
 if(impact>24.8){return ((float4)0.0);}
 float3 cam=normalize(lerp(float3(0.,.085,1.),float3(0.,1.,.04),top));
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
  if(r>5.7&&r<22.){
    float ang=atan2(hit.z,hit.x);
    float outerLimit=discStyle==1?16.:discStyle==3?11.7:22.;
    float inner=smoothstep(5.7,6.8,r),outer=1.-smoothstep(outerLimit*.78,outerLimit,r);
    float emiss=pow(6.5/max(r,6.5),.75);
    float bands=flow(r,ang);float turbulent=discStyle==3?.70:1.;
    if(palette==5){
     // Keep the entire lensed silhouette, including its upper/lower arcs,
     // stationary. Only the interior of the actual disc carries moving texture.
     float radialInterior=smoothstep(7.4,9.5,r)*(1.-smoothstep(outerLimit*.58,outerLimit*.79,r));
     float screenInterior=lerp(1.-smoothstep(.38,1.10,abs(uv.y)),smoothstep(8.0,10.0,impact),top);
     float motion=radialInterior*screenInterior*smoothstep(7.3,9.5,impact)*(i==0?1.:0.);
     bands=lerp(.73,bands,motion*.40);
    }
    float velocity=sqrt(1./max(r-2.,1.));
    float lineOfSight=dot(normalize(float3(-hit.z,0.,hit.x)),cam);
    float doppler=pow(clamp(1./(1.-velocity*lineOfSight),.64,1.8),2.4);
    float energy=inner*outer*emiss*bands*turbulent*doppler;
    float a=clamp(inner*outer*(.75+.23*emiss),0.,.96);
    float3 c=tint(temperature*pow(8./max(r,6.),.16))*energy*brightness*(1.+.12*activity);
    c+=(palette==5?float3(1.,.34,.23):float3(1.,.83,.60))*pow(max(energy-.45,0.),2.)*.55;
    col+=(1.-alpha)*a*c;alpha+=(1.-alpha)*a;
  }
 }
 // Narrow photon-ring enhancement; keep a sharply defined central shadow.
 float ringDistance=(impact-5.24)/.22;
 float ring=exp(-ringDistance*ringDistance)*(discStyle==3?.52:.25)*glow;
 float haloDistance=(impact-5.38)/.92;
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