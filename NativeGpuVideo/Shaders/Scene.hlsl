// D3D11 scene compositor. Exact CSS geometry, original alpha masks, and
// sRGB CSS filter matrices. Textures use straight alpha; output is opaque.
cbuffer SceneParameters : register(b0) {
 float2 screenSize; float disk; float span;
 float2 anchor; float angle; float topView;
 float brightness; float contrast; float saturation; float hue;
 float palette; float temperature; float glow; float starBrightness;
 float holeVisible; float procedural; float2 orbitOrigin;
 float2 orbitSize; float dust; float unused;
};
Texture2D<float4> sourceImage:register(t0);
Texture2D<float4> mediaMask:register(t1);
Texture2D<float> stars:register(t2);
Texture2D<float> orbitStars:register(t3);
Texture2D<float4> nebula:register(t4);
SamplerState linearClamp:register(s0);
float4 VSMain(uint id:SV_VertexID):SV_Position {
 float2 p=float2((id<<1)&2,id&2);
 return float4(p*float2(2,-2)+float2(-1,1),0,1);
}
float3 saturateFilter(float3 c,float s) {
 return mul(float3x3(.213+.787*s,.715-.715*s,.072-.072*s,
 .213-.213*s,.715+.285*s,.072-.072*s,
 .213-.213*s,.715-.715*s,.072+.928*s),c);
}
float3 hueFilter(float3 c,float degrees) {
 float r=radians(degrees),a=cos(r),b=sin(r);
 return mul(float3x3(
 .213+.787*a-.213*b,.715-.715*a-.715*b,.072-.072*a+.928*b,
 .213-.213*a+.143*b,.715+.285*a+.140*b,.072-.072*a-.283*b,
 .213-.213*a-.787*b,.715-.715*a+.715*b,.072+.928*a+.072*b),c);
}
float3 beforeBloom(float3 c) {
 if(palette==5) {
  c=dot(c,float3(.2126,.7152,.0722)).xxx;
  c=saturate(mul(float3x3(.393,.769,.189,.349,.686,.168,.272,.534,.131),c));
  c=saturate(saturateFilter(c,3.2));c=saturate(hueFilter(c,-39));
 } else {
  float p=palette==2?172:palette==3?225:0;
  float shift=p+clamp((temperature-5500)/6500,-1,1)*38;
  if(abs(shift)>.1)c=saturate(hueFilter(c,shift));
 }
 if(palette==4)c=saturate(saturateFilter(c,.08));
 return saturate(c*brightness*(glow<100? .65+.35*glow/100:1));
}
float3 detail(float3 c){
 c=saturate((c-.5)*contrast+.5);c=saturate(saturateFilter(c,saturation));return saturate(hueFilter(c,hue));
}
float4 PSBackground(float4 pos:SV_Position):SV_Target {
 float star=stars.Load(int3(int2(pos.xy),0));
 float3 starColor=saturate(float3(225,233,246)/255*starBrightness);
 float3 background=starColor*star;
 float2 orbit=pos.xy-orbitOrigin;
 if(all(orbit>=0)&&all(orbit<orbitSize)){float o=orbitStars.Load(int3(int2(orbit),0));background=lerp(background,starColor,o);}
 float4 space=nebula.Sample(linearClamp,pos.xy/screenSize);
 return float4(lerp(background,space.rgb,space.a*dust),1);
}
float4 PSHole(float4 pos:SV_Position):SV_Target {
 if(holeVisible<.5)return float4(0,0,0,0);
 float2 p=pos.xy-screenSize*.5;
 float ca=cos(angle),sa=sin(angle);
 float2 local=float2(p.x*ca+p.y*sa,-p.x*sa+p.y*ca);
 local.x/=max(span,.01);
 float extent=procedural>.5?ceil(disk*50/44):disk/(topView>.5?.77:.82);
 float2 uv=local/extent+anchor;
 if(any(uv<0)||any(uv>1))return float4(0,0,0,0);
 float4 src=sourceImage.Sample(linearClamp,uv);
 float alpha=procedural>.5?src.a:mediaMask.Sample(linearClamp,uv).a;
 float3 c=procedural>.5?detail(src.rgb):detail(beforeBloom(src.rgb));
 return float4(c,alpha);
}