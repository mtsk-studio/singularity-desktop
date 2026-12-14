using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
namespace Singularity.NativeGpuVideo;

internal sealed class RockLayer:IDisposable
{
    readonly ID3D11DeviceContext context;
    readonly ID3D11Texture2D atlas;
    readonly ID3D11ShaderResourceView view;
    readonly ID3D11VertexShader vs;
    readonly ID3D11PixelShader ps;
    readonly ID3D11Buffer cb;
    readonly ID3D11SamplerState sampler;
    readonly NativeRockField field=new(18731);
    readonly float[] constants=new float[4+32*4*2];
    readonly int w,h;
    RockSettings settings=new(10000,true,65,50,35,220/1080d,false,false);bool transferred;
    double lastTime=-1;
    internal RockLayer(ID3D11Device device,ID3D11DeviceContext context,string shaderRoot,int width,int height)
    {
        this.context=context;w=width;h=height;
        vs=device.CreateVertexShader(File.ReadAllBytes(Path.Combine(shaderRoot,"Rocks.vs.cso")));
        ps=device.CreatePixelShader(File.ReadAllBytes(Path.Combine(shaderRoot,"Rocks.ps.cso")));
        cb=device.CreateBuffer((uint)(constants.Length*4),BindFlags.ConstantBuffer);
        sampler=device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear,TextureAddressMode.Clamp,TextureAddressMode.Clamp,TextureAddressMode.Clamp));
        atlas=device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm,512,512,1,1,BindFlags.ShaderResource));
        RestoreAtlas();
        view=device.CreateShaderResourceView(atlas);
    }
    internal void RestoreAtlas(){
        context.PSSetShaderResource(0,null!);
        var sprites=NativeSpaceAssets.Rocks();var pixels=System.Buffers.ArrayPool<uint>.Shared.Rent(512*512);
        try {
        for(int i=0;i<sprites.Length;i++)for(int y=0;y<128;y++)Array.Copy(sprites[i],y*128,pixels,(i/4*128+y)*512+i%4*128,128);
        context.UpdateSubresource(pixels,atlas,0,512*4);
        } finally { System.Buffers.ArrayPool<uint>.Shared.Return(pixels); }
    }
    static double Smooth(double x){x=Math.Clamp(x,0,1);return x*x*(3-2*x);}
    internal void Apply(RockSettings settings)=>this.settings=settings;
    internal string Snapshot(){transferred=true;return field.Snapshot();}
    internal void Return(string? state){try{if(state!=null)field.Restore(state,w,h);}finally{transferred=false;}}
    internal void Unpin(){foreach(var o in field.Items)o.Pinned=false;}
    internal NativeRockField Field=>this.field;
    internal void Draw(double disk,double seconds,bool hidden=false)
    {
        double dt=lastTime<0?0:Math.Clamp(seconds-lastTime,0,.1);lastTime=seconds;
        if(!transferred)field.Advance(w,h,settings,disk,dt);if(hidden||!settings.SpaceDebris)return;DrawCurrent(disk,true);
    }
    internal void DrawCurrent(double disk,bool clipHorizon,HashSet<int>? only=null){
        constants[0]=w;constants[1]=h;constants[2]=clipHorizon?(float)Math.Max(5,Math.Min(Math.Min(w,h)*.19,disk*.118)):0;
        int i=0;
        foreach(var o in field.Items){if(only!=null?!only.Contains(o.Id):o.Pinned)continue;
            double d=o.Size*o.Scale;if(d<.6)continue;
            double angle=o.Theta,stretch=1;
            if(o.State=="capture"&&o.Capture!=null){double u=Math.Clamp(o.Capture.T/o.Capture.Duration,0,1);stretch=1+1.6*Smooth((u-.22)/.6);angle=Math.Atan2(h/2d-o.Y,w/2d-o.X);}
            int p=4+i*4,q=4+32*4+i*4;
            constants[p]=(float)o.X;constants[p+1]=(float)o.Y;constants[p+2]=(float)d;constants[p+3]=(float)angle;
            constants[q]=(float)(.42+.54*o.Z);constants[q+1]=o.Sprite;constants[q+2]=(float)stretch;constants[q+3]=(float)(1/Math.Sqrt(stretch));
            if(++i>=32)break;
        }
        if(i==0)return;
        context.UpdateSubresource(constants,cb);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);context.VSSetShader(vs);context.PSSetShader(ps);
        context.VSSetConstantBuffer(0,cb);context.PSSetConstantBuffer(0,cb);context.PSSetShaderResource(0,view);context.PSSetSampler(0,sampler);
        context.DrawInstanced(6,(uint)i,0,0);context.PSSetShaderResource(0,null!);
    }
    public void Dispose(){view.Dispose();atlas.Dispose();sampler.Dispose();cb.Dispose();ps.Dispose();vs.Dispose();}
}