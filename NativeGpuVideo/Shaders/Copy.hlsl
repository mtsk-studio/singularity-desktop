Texture2D<float4> sourceImage:register(t0);
SamplerState linearClamp:register(s0);
struct V {float4 pos:SV_Position;float2 uv:TEXCOORD0;};
V VSMain(uint id:SV_VertexID){V o;float2 p=float2((id<<1)&2,id&2);o.pos=float4(p*float2(2,-2)+float2(-1,1),0,1);o.uv=p;return o;}
float4 PSMain(V i):SV_Target{return sourceImage.Sample(linearClamp,i.uv);}
