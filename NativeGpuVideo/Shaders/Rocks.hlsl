// Rotated sprite quads, instanced; the CPU sends at most 32 rock records.
cbuffer RockParams:register(b0) {
 float2 viewport; float horizon; float unused;
 float4 positionSizeAngle[32];
 float4 spriteOpacityScale[32];
};
Texture2D<float4> atlas:register(t0);
SamplerState linearClamp:register(s0);
struct Varyings {float4 position:SV_Position;float2 uv:TEXCOORD0;nointerpolation float opacity:TEXCOORD1;nointerpolation uint sprite:TEXCOORD2;};
Varyings VSMain(uint id:SV_VertexID,uint instance:SV_InstanceID) {
 static const float2 corners[6]={float2(-.5,-.5),float2(.5,-.5),float2(-.5,.5),float2(-.5,.5),float2(.5,-.5),float2(.5,.5)};
 float2 corner=corners[id],p=corner*positionSizeAngle[instance].z*spriteOpacityScale[instance].zw;
 float a=positionSizeAngle[instance].w,c=cos(a),s=sin(a);
 p=float2(p.x*c-p.y*s,p.x*s+p.y*c)+positionSizeAngle[instance].xy;
 Varyings v;v.position=float4(p/viewport*float2(2,-2)+float2(-1,1),0,1);v.uv=corner+.5;v.opacity=spriteOpacityScale[instance].x;v.sprite=(uint)spriteOpacityScale[instance].y;return v;
}
float4 PSMain(Varyings v):SV_Target {
 if(length(v.position.xy-viewport*.5)<horizon)discard;
 float2 tile=float2(v.sprite%4,v.sprite/4);
 float2 uv=(tile*128+clamp(v.uv*128,.5,127.5))/512;
 float4 sample=atlas.Sample(linearClamp,uv);return float4(sample.rgb,sample.a*v.opacity);
}