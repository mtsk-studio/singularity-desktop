// D3D11 scene compositor. Exact CSS geometry, original alpha masks, and
// sRGB CSS filter matrices. Textures use straight alpha; output is opaque.
cbuffer SceneParameters : register(b0) {
 float2 screenSize; float disk; float span;
 float2 anchor; float angle; float topView;
 float brightness; float contrast; float saturation; float hue;
 float palette; float temperature; float glow; float starBrightness;
 float holeVisible; float procedural; float2 orbitOrigin;
 float2 orbitSize; float dust; float unused;
 float2 holeOffset; float2 reserved;
};
Texture2D<float4> sourceImage:register(t0);
Texture2D<float4> mediaMask:register(t1);
Texture2D<float> stars:register(t2);
Texture2D<float> orbitStars:register(t3);
Texture2D<float4> nebula:register(t4);
Texture2D<float4> bloomImage:register(t5);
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
  float p=palette==2?172:palette==3?225:palette==6?115:0;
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
 if(dust<=0.)return float4(background,1);
 float4 space=nebula.SampleLevel(linearClamp,pos.xy/screenSize,0);
 float t=smoothstep(.18,.82,pos.x/screenSize.x);
 if(palette==3||palette==6){
  float3 violet=float3(1.28,.50,1.65),green=float3(.22,1.43,1.02);
  space.rgb*=lerp(violet,green,palette==3?t:1.-t);
 }else if(palette==2)space.rgb*=float3(.5,1.12,1.34);
 else if(palette==5)space.rgb*=float3(1.75,.44,.65);
 return float4(lerp(background,space.rgb,space.a*dust),1);
}
float4 PSHole(float4 pos:SV_Position):SV_Target {
 if(holeVisible<.5)return float4(0,0,0,0);
 float2 p=pos.xy-screenSize*.5-holeOffset;
 float ca=cos(angle),sa=sin(angle);
 float2 local=float2(p.x*ca+p.y*sa,-p.x*sa+p.y*ca);
 local.x/=max(span,.01);
 float extent=procedural>.5?ceil(disk*50/44):disk/(topView>.5?.77:.82);
 float2 uv=local/extent+anchor;
 if(any(uv<0)||any(uv>1))return float4(0,0,0,0);
 float4 src=sourceImage.Sample(linearClamp,uv);
 float alpha=procedural>.5?src.a:mediaMask.Sample(linearClamp,uv).a;
 float3 base=procedural>.5?src.rgb:beforeBloom(src.rgb);if(procedural<.5&&glow>100)base=1-(1-base)*(1-saturate(bloomImage.Sample(linearClamp,uv).rgb*(glow-100)*.0085));float3 c=detail(base);
 return float4(c,alpha);
}float3 sampleBloom(float2 uv,bool filter){float3 c=sourceImage.SampleLevel(linearClamp,uv,0).rgb;return filter?beforeBloom(c):c;}
float4 blur(float4 pos,float2 axis,bool filter){
 // Keep the original blur radius in 1440-source texels.
 float2 uv=pos.xy/720;float3 c=sampleBloom(uv,filter)*0.057112365;
 c+=(sampleBloom(uv+axis*1.49234754,filter)+sampleBloom(uv-axis*1.49234754,filter))*0.111360729;
 c+=(sampleBloom(uv+axis*3.48215045,filter)+sampleBloom(uv-axis*3.48215045,filter))*0.100610278;
 c+=(sampleBloom(uv+axis*5.47196820,filter)+sampleBloom(uv-axis*5.47196820,filter))*0.083807069;
 c+=(sampleBloom(uv+axis*7.46180923,filter)+sampleBloom(uv-axis*7.46180923,filter))*0.064364537;
 c+=(sampleBloom(uv+axis*9.45168187,filter)+sampleBloom(uv-axis*9.45168187,filter))*0.045576382;
 c+=(sampleBloom(uv+axis*11.44159437,filter)+sampleBloom(uv-axis*11.44159437,filter))*0.029754977;
 c+=(sampleBloom(uv+axis*13.43155485,filter)+sampleBloom(uv-axis*13.43155485,filter))*0.017910395;
 c+=(sampleBloom(uv+axis*15.42157126,filter)+sampleBloom(uv-axis*15.42157126,filter))*0.009939753;
 c+=(sampleBloom(uv+axis*17.41165138,filter)+sampleBloom(uv-axis*17.41165138,filter))*0.005085924;
 c+=(sampleBloom(uv+axis*19.40180277,filter)+sampleBloom(uv-axis*19.40180277,filter))*0.002399312;
 c+=(sampleBloom(uv+axis*21.00000000,filter)+sampleBloom(uv-axis*21.00000000,filter))*0.000634461;
 return float4(c,1);
}
float4 PSBlurX(float4 pos:SV_Position):SV_Target{return blur(pos,float2(1.0/1440,0),true);}
float4 PSBlurY(float4 pos:SV_Position):SV_Target{return blur(pos,float2(0,1.0/1440),false);}
float4 PSDetail(float4 pos:SV_Position):SV_Target{float4 c=sourceImage.Load(int3(int2(pos.xy),0));return float4(detail(c.rgb),c.a);}
