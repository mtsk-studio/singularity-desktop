cbuffer DiscParams:register(b0){
 float2 screen;float extent;float span;
 float2 offset;float angle;float opacity;
 float brightness;float contrast;float saturation;float hue;
 float palette;float temperature;float glow;float kind;
 float2 eye;float amount;float edge;
};
Texture2D<float4> image:register(t0);
Texture2D<float4> mask:register(t1);
SamplerState linearClamp:register(s0);
struct Varying{float4 pos:SV_Position;float2 uv:TEXCOORD0;float nearLip:TEXCOORD1;float farLip:TEXCOORD2;};
float4 VSMain(uint id:SV_VertexID):SV_Position{float2 p=float2((id<<1)&2,id&2);return float4(p*float2(2,-2)+float2(-1,1),0,1);}
float3 satFilter(float3 c,float s){
 return mul(float3x3(.213+.787*s,.715-.715*s,.072-.072*s,.213-.213*s,.715+.285*s,.072-.072*s,.213-.213*s,.715-.715*s,.072+.928*s),c);
}
float3 hueFilter(float3 c,float degrees){
 float r=radians(degrees),a=cos(r),b=sin(r);
 return mul(float3x3(.213+.787*a-.213*b,.715-.715*a-.715*b,.072-.072*a+.928*b,.213-.213*a+.143*b,.715+.285*a+.140*b,.072-.072*a-.283*b,.213-.213*a-.787*b,.715-.715*a+.715*b,.072+.928*a+.072*b),c);
}
float3 colorFilter(float3 c){
 if(kind>1.5)return saturate(c*brightness);
 float p=palette==2?172:palette==3?225:palette==5?-32:palette==6?115:0;
 float shift=p+clamp((temperature-5500)/6500,-1,1)*38;
 if(abs(shift)>.1)c=saturate(hueFilter(c,shift));
 if(palette==4)c=saturate(satFilter(c,.08));
 c=saturate(c*brightness*(glow<100?.65+.35*glow/100:1+.10*(glow-100)/100));
 c=saturate((c-.5)*contrast+.5);c=saturate(satFilter(c,saturation));return saturate(hueFilter(c,hue));
}
float4 PSMain(float4 pos:SV_Position):SV_Target{
 if(opacity<=0||extent<=.01)return 0;
 float2 p=pos.xy-screen*.5-offset;
 float co=cos(angle),si=sin(angle);p=float2(p.x*co+p.y*si,-p.x*si+p.y*co);p.x/=max(.01,span);
 float2 uv=p/extent+.5;if(any(uv<0)||any(uv>1))return 0;
 float4 c=image.Sample(linearClamp,uv);float a=(kind>1.5?c.a:kind>.5?mask.Sample(linearClamp,uv).a:1)*opacity;
 return float4(colorFilter(c.rgb)*a,a);
}
Varying VSDepth(float2 vertexPoint:POSITION){
 Varying o;o.uv=vertexPoint*.5+.5;float r=length(vertexPoint),h=edge>.5?.197:.203;
 float inner=exp(-pow((r-h)/.075,2.)),outer=exp(-pow((r-.53)/.28,2.)),front=clamp(vertexPoint.y/max(r,.001),-1.,1.);
 float z=(inner*.67+outer*.22)*front+inner*.13;if(edge>.5)z*=.72;
 o.nearLip=inner*max(front,0.);o.farLip=inner*max(-front,0.);
 float perspective=1./(1.-z*.035*amount);float2 p=(vertexPoint+eye*z*.021*amount)*extent*.5*perspective;
 float co=cos(angle),si=sin(angle);p=float2(co*p.x-si*p.y,si*p.x+co*p.y);
 o.pos=float4(p.x/screen.x*2.,-p.y/screen.y*2.,.5-z*.125,1.);return o;
}
float4 PSDepth(Varying i):SV_Target{
 float3 c=image.Sample(linearClamp,i.uv).rgb;float l=max(c.r,max(c.g,c.b)),m=smoothstep(.008,.045,l);
 c*=smoothstep(.006,.026,l)*(1.+amount*m*(i.nearLip*.24-i.farLip*.16));return float4(colorFilter(c)*opacity,opacity);
}