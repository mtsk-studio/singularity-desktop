struct Vertex {float2 pos:POSITION;float2 uv:TEXCOORD0;float4 tint:COLOR;};
struct Pixel {float4 pos:SV_Position;float2 uv:TEXCOORD0;float4 tint:COLOR;};
Texture2D<float4> image:register(t0);
SamplerState linearClamp:register(s0);
Pixel VSMain(Vertex i){Pixel o;o.pos=float4(i.pos,0,1);o.uv=i.uv;o.tint=i.tint;return o;}
float4 PSMain(Pixel i):SV_Target {float4 c=image.Sample(linearClamp,i.uv)*i.tint;return float4(c.rgb*c.a,c.a);}