cbuffer Burst:register(b0){float2 screen;float size;float aspect;float angle;float fade;float f;float unused;};
Texture2D<float4> atlas:register(t0);SamplerState linearClamp:register(s0);
float4 VSMain(uint id:SV_VertexID):SV_Position{float2 p=float2((id<<1)&2,id&2);return float4(p*float2(2,-2)+float2(-1,1),0,1);}
float4 readFrame(uint i,float2 uv){float2 p=float2(i%8,i/8)*384+clamp(uv*384,.5,383.5);float4 c=atlas.Sample(linearClamp,p/float2(3072,2304));return float4(c.rgb*c.a,c.a);}
float4 PSMain(float4 pos:SV_Position):SV_Target{float2 p=pos.xy-screen*.5;float c=cos(angle),s=sin(angle);p=float2(p.x*c+p.y*s,-p.x*s+p.y*c);float2 uv=p/float2(size,size*aspect)+.5;if(any(uv<0)||any(uv>1))return 0;uint i=(uint)floor(f);return lerp(readFrame(i,uv),readFrame(min(47,i+1),uv),frac(f))*fade;}