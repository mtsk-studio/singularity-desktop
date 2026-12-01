using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
namespace Singularity.NativeGpuVideo;

[StructLayout(LayoutKind.Sequential)]
internal struct SceneParams
{
    public float Width,Height,Disk,Span;
    public float AnchorX,AnchorY,Angle,TopView;
    public float Brightness,Contrast,Saturation,Hue;
    public float Palette,Temperature,Glow,StarBrightness;
    public float HoleVisible,Procedural,OrbitX,OrbitY;
    public float OrbitW,OrbitH,Dust,PadY;
}

// One D3D draw for the composited scene. Static stars are uploaded only on
// settings changes. Orbit updates use only their cropped region, never 4K readback.
internal sealed class SceneCompositor:IDisposable
{
    readonly ID3D11Device device;
    readonly ID3D11DeviceContext context;
    readonly ID3D11VertexShader vertex;
    readonly ID3D11PixelShader backgroundShader,holeShader;readonly ID3D11BlendState opaque,alpha;readonly RockLayer rocks;readonly ID3D11Texture2D nebula;readonly ID3D11ShaderResourceView nebulaView;
    readonly ID3D11Buffer constants;
    readonly ID3D11SamplerState sampler;
    readonly ID3D11Texture2D source,mask,background,orbit;
    readonly ID3D11ShaderResourceView sourceView,maskView,backgroundView,orbitView;
    readonly NativeStarRaster raster;
    readonly byte[] orbitPixels;
    readonly byte[] orbitMask;
    readonly Rectangle orbitBounds;
    readonly int width,height;
    readonly bool top,orbitEnabled;
    double lastOrbit=-1;
    SceneParams state;
    internal SceneCompositor(ID3D11Device device,ID3D11DeviceContext context,string assetRoot,string shaderRoot,int width,int height,bool top,bool motion=true)
    {
        this.device=device;this.context=context;this.width=width;this.height=height;this.top=top;orbitEnabled=motion;
        if(Marshal.SizeOf<SceneParams>()!=96)throw new InvalidOperationException("Scene constants packing");
        vertex=device.CreateVertexShader(File.ReadAllBytes(Path.Combine(shaderRoot,"Scene.vs.cso")));
        backgroundShader=device.CreatePixelShader(File.ReadAllBytes(Path.Combine(shaderRoot,"Scene.bg.cso")));holeShader=device.CreatePixelShader(File.ReadAllBytes(Path.Combine(shaderRoot,"Scene.hole.cso")));opaque=device.CreateBlendState(BlendDescription.Opaque);alpha=device.CreateBlendState(BlendDescription.NonPremultiplied);
        constants=device.CreateBuffer(96,BindFlags.ConstantBuffer);
        sampler=device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear,TextureAddressMode.Clamp,TextureAddressMode.Clamp,TextureAddressMode.Clamp));
        source=device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,1440,1440,1,1,BindFlags.RenderTarget|BindFlags.ShaderResource));
        sourceView=device.CreateShaderResourceView(source);
        string style=top?"top":"edge";
        using(var image=new Bitmap(Path.Combine(assetRoot,style+"-star-mask.png"))){
            mask=device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm,(uint)image.Width,(uint)image.Height,1,1,BindFlags.ShaderResource));
            UploadBitmap(image,mask);
        }
        maskView=device.CreateShaderResourceView(mask);
        background=device.CreateTexture2D(new Texture2DDescription(Format.R8_UNorm,(uint)width,(uint)height,1,1,BindFlags.ShaderResource));
        backgroundView=device.CreateShaderResourceView(background);
        var disk=(float)Math.Min(width*.392,Math.Min(width*.96,height*.96/(top?1:.62)));
        state=new SceneParams{Width=width,Height=height,Disk=disk,Span=1,TopView=top?1:0,AnchorX=top?.50025f:.5145f,AnchorY=top?.49733f:.5015f,Brightness=1,Contrast=1,Saturation=1,Temperature=5500,Glow=100,StarBrightness=1,HoleVisible=1};
        raster=new NativeStarRaster(width,height);state.Dust=.55f*.9f*.85f;nebula=device.CreateTexture2D(new Texture2DDescription(Format.R8G8B8A8_UNorm,384,216,1,1,BindFlags.ShaderResource));context.UpdateSubresource(NativeSpaceAssets.Nebula(),nebula,0,384*4);nebulaView=device.CreateShaderResourceView(nebula);rocks=new RockLayer(device,context,shaderRoot,width,height);
        var pixels=new byte[width*height];
        raster.DrawAlpha(pixels,10000,disk,top,0,1,true,motion);
        context.UpdateSubresource(pixels,background,0,(uint)width);
        int margin=(int)Math.Ceiling(disk*.552+4),x=Math.Max(0,width/2-margin),y=Math.Max(0,height/2-margin);
        orbitBounds=motion?new Rectangle(x,y,Math.Min(width-x,margin*2),Math.Min(height-y,margin*2)):new Rectangle(0,0,1,1);
        orbitPixels=new byte[orbitBounds.Width*orbitBounds.Height];orbitMask=new byte[orbitPixels.Length];
        orbit=device.CreateTexture2D(new Texture2DDescription(Format.R8_UNorm,(uint)orbitBounds.Width,(uint)orbitBounds.Height,1,1,BindFlags.ShaderResource));
        orbitView=device.CreateShaderResourceView(orbit);
        if(motion){state.OrbitX=orbitBounds.X;state.OrbitY=orbitBounds.Y;state.OrbitW=orbitBounds.Width;state.OrbitH=orbitBounds.Height;}
        UpdateOrbit(0);
    }
    void UploadBitmap(Bitmap image,ID3D11Texture2D texture)
    {
        using var copy=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(copy)){g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;g.DrawImageUnscaled(image,0,0);}
        var bits=copy.LockBits(new Rectangle(0,0,copy.Width,copy.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{context.UpdateSubresource(texture,0,null,bits.Scan0,(uint)bits.Stride,0);}finally{copy.UnlockBits(bits);}
    }
    internal IDXGISurface MediaSurface()=>source.QueryInterface<IDXGISurface>();
    void UpdateOrbit(double seconds)
    {
        if(!orbitEnabled||lastOrbit>=0&&seconds-lastOrbit<1d/30)return;
        lastOrbit=seconds;
        raster.DrawAlpha(orbitPixels,10000,state.Disk,top,state.Angle,state.Span,true,true,true,seconds,orbitBounds,orbitMask);
        context.PSSetShaderResource(3,null!);
        context.UpdateSubresource(orbitPixels,orbit,0,(uint)orbitBounds.Width);
    }
    internal void Draw(ID3D11RenderTargetView target,double seconds)
    {
        UpdateOrbit(seconds);
        context.UpdateSubresource(in state,constants);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);context.PSSetShader(backgroundShader);context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0,constants);
        context.PSSetShaderResource(0,sourceView);context.PSSetShaderResource(1,maskView);context.PSSetShaderResource(2,backgroundView);context.PSSetShaderResource(3,orbitView);context.PSSetShaderResource(4,nebulaView);
        context.PSSetSampler(0,sampler);
        context.OMSetRenderTargets(target);context.RSSetViewport(new Viewport(0,0,width,height));
        context.Draw(3,0);
        context.OMSetBlendState(alpha);
        rocks.Draw(state.Disk,seconds);
        context.VSSetShader(vertex);context.PSSetShader(holeShader);
        context.PSSetConstantBuffer(0,constants);context.PSSetShaderResource(0,sourceView);
        context.PSSetShaderResource(1,maskView);context.PSSetSampler(0,sampler);
        context.Draw(3,0);
        context.OMSetBlendState(opaque);
        // Media Foundation is about to write this resource again.
        context.PSSetShaderResource(0,null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
    }
    public void Dispose(){orbitView.Dispose();backgroundView.Dispose();maskView.Dispose();sourceView.Dispose();orbit.Dispose();background.Dispose();mask.Dispose();source.Dispose();sampler.Dispose();constants.Dispose();rocks.Dispose();nebulaView.Dispose();nebula.Dispose();opaque.Dispose();alpha.Dispose();backgroundShader.Dispose();holeShader.Dispose();vertex.Dispose();}
}