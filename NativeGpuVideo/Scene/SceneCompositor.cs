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
    public float Width,
        Height,
        Disk,
        Span;
    public float AnchorX,
        AnchorY,
        Angle,
        TopView;
    public float Brightness,
        Contrast,
        Saturation,
        Hue;
    public float Palette,
        Temperature,
        Glow,
        StarBrightness;
    public float HoleVisible,
        Procedural,
        OrbitX,
        OrbitY;
    public float OrbitW,
        OrbitH,
        Dust,
        PadY;
    public float OffsetX,
        OffsetY,
        PadZ,
        PadW;
}

internal sealed partial class SceneCompositor : IDisposable
{
    readonly ID3D11Device device;
    readonly ID3D11DeviceContext context;
    readonly ID3D11VertexShader vertex;
    readonly ID3D11PixelShader backgroundShader,
        holeShader;
    readonly ID3D11BlendState opaque,
        alpha;
    NativeEffectBatch? distant;
    ID3D11Texture2D? bloomX,
        bloomY;
    ID3D11ShaderResourceView? bloomXView,
        bloomYView;
    ID3D11RenderTargetView? bloomXTarget,
        bloomYTarget;
    ID3D11PixelShader? blurX,
        blurY,
        detailShader;
    RockLayer? rocks;
    RockLayer Rocks => rocks ??= new RockLayer(device, context, shaderRoot, width, height);
    readonly ID3D11Texture2D nebula,
        source,
        mask,
        background;
    readonly ID3D11ShaderResourceView nebulaView,
        sourceView,
        maskView,
        backgroundView;
    readonly ID3D11Buffer constants;
    readonly ID3D11SamplerState sampler;
    readonly NativeStarRaster raster;
    readonly byte[] backgroundPixels;
    ID3D11Texture2D? orbit;
    ID3D11ShaderResourceView? orbitView;
    byte[]? orbitPixels,
        orbitMask;
    Rectangle orbitBounds;
    readonly int width,
        height;
    readonly string assets,
        shaderRoot;
    readonly Action<long>? arrival;
    readonly Action<string>? log;
    NativeEffectBatch? effects;
    NativeIconLayer? icons;
    NativeIconAudio? audio;
    double effectLast = -1,
        trailClock;
    SceneSettings settings = new();
    SceneParams state;
    bool configured,
        hidden;
    (int Count, double Disk, bool Top, double Angle, double Span, bool Hole, bool Motion)? starKey;
    double lastOrbit = -1,
        lastTime = -1,
        orbitPhase;

    internal SceneCompositor(
        ID3D11Device device,
        ID3D11DeviceContext context,
        string assetRoot,
        string shaderRoot,
        int width,
        int height,
        bool top,
        bool motion = true
    )
        : this(
            device,
            context,
            assetRoot,
            shaderRoot,
            width,
            height,
            SceneSettings.Benchmark(top, motion)
        ) { }

    internal SceneCompositor(
        ID3D11Device device,
        ID3D11DeviceContext context,
        string assetRoot,
        string shaderRoot,
        int width,
        int height,
        SceneSettings initial,
        Action<long>? arrival = null,
        Action<string>? log = null
    )
    {
        this.device = device;
        this.context = context;
        this.width = width;
        this.height = height;
        assets = assetRoot;
        this.shaderRoot = shaderRoot;
        this.arrival = arrival;
        this.log = log;
        if (Marshal.SizeOf<SceneParams>() != 112)
            throw new InvalidOperationException("Scene constants packing");
        vertex = device.CreateVertexShader(
            File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.vs.cso"))
        );
        backgroundShader = device.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.bg.cso"))
        );
        holeShader = device.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.hole.cso"))
        );
        opaque = device.CreateBlendState(BlendDescription.Opaque);
        alpha = device.CreateBlendState(BlendDescription.NonPremultiplied);
        constants = device.CreateBuffer(112, BindFlags.ConstantBuffer);
        sampler = device.CreateSamplerState(
            new SamplerDescription(
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp
            )
        );
        source = device.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                1440,
                1440,
                1,
                1,
                BindFlags.RenderTarget | BindFlags.ShaderResource
            )
        );
        sourceView = device.CreateShaderResourceView(source);
        mask = device.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                384,
                384,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        maskView = device.CreateShaderResourceView(mask);
        background = device.CreateTexture2D(
            new Texture2DDescription(
                Format.R8_UNorm,
                (uint)width,
                (uint)height,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        backgroundView = device.CreateShaderResourceView(background);
        raster = new NativeStarRaster(width, height);
        backgroundPixels = new byte[width * height];
        nebula = device.CreateTexture2D(
            new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                384,
                216,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        context.UpdateSubresource(NativeSpaceAssets.Nebula(), nebula, 0, 384 * 4);
        nebulaView = device.CreateShaderResourceView(nebula);

        Apply(initial);
    }

    internal SceneSettings Settings => settings;

    internal void Apply(SceneSettings next)
    {
        bloomDirty = true;
        bool styleChanged = !configured || next.Top != settings.Top;
        if (styleChanged)
        {
            context.PSSetShaderResource(1, null!);
            using var m = new Bitmap(
                Path.Combine(assets, (next.Top ? "top" : "edge") + "-star-mask.png")
            );
            UploadBitmap(m, mask);
        }
        settings = next;
        configured = true;
        float disk = (float)next.Disk(width, height);
        state.Width = width;
        state.Height = height;
        state.Disk = disk;
        state.Span = (float)next.Span;
        state.Angle = (float)next.Angle;
        state.TopView = next.Top ? 1 : 0;
        state.AnchorX = next.Top ? .50025f : .5145f;
        state.AnchorY = next.Top ? .49733f : .5015f;
        state.Palette = next.PaletteId;
        state.Temperature = next.Temperature;
        state.Brightness = Math.Clamp(next.Brightness, 25, 160) / 100f;
        state.Glow = Math.Clamp(next.Glow, 0, 200);
        state.Contrast = Math.Clamp(next.Contrast, 50, 180) / 100f;
        state.Saturation = Math.Clamp(next.Saturation, 0, 200) / 100f;
        state.Hue = Math.Clamp(next.HueShift, -180, 180);
        state.StarBrightness = Math.Clamp(next.StarBrightness, 0, 200) / 100f;
        state.Dust = next.RealisticSpace
            ? (float)(
                Math.Sqrt(Math.Clamp(next.Stars, 0, 10000) / 10000d)
                * Math.Clamp(next.SpaceDust, 0, 100)
                / 100d
                * .9
                * .85
            )
            : 0;
        state.HoleVisible = next.HoleEnabled && !hidden ? 1 : 0;
        if (next.SpaceDebris || rocks != null)
            Rocks.Apply(next.Rocks);
        RefreshStars();
        ApplyEffects(next);
    }

    internal void ApplyEffects(SceneSettings next)
    {
        settings = next;
        bool active = next.Active || next.Hold || next.GravityStrength > 0;
        if (active)
        {
            effects ??= new NativeEffectBatch(device, context, shaderRoot, width, height);
            icons ??= new NativeIconLayer(effects, width, height, arrival, PlayIcon, StopIcon);
            icons.Apply(next);
            audio?.Configure(next.SoundEnabled, next.SoundVolume);
        }
        else
        {
            icons?.Clear();
        }
    }

    void PlayIcon(string key, string asset, double age, double pan)
    {
        if (log == null)
            return;
        audio ??= new NativeIconAudio(assets, log);
        audio.Configure(settings.SoundEnabled, settings.SoundVolume);
        audio.Play(key, asset, age, pan);
    }

    void StopIcon(string prefix) => audio?.Stop(prefix);

    internal void TrimEffects(double seconds)
    {
        if (settings.Active || settings.Hold || settings.GravityStrength > 0)
        {
            effectLast = seconds;
            return;
        }
        if (effects != null && seconds - effectLast >= 5)
        {
            icons?.Dispose();
            icons = null;
            audio?.Dispose();
            audio = null;
            effects.Dispose();
            effects = null;
        }
    }

    internal void SetHidden(bool value)
    {
        if (hidden == value)
            return;
        hidden = value;
        state.HoleVisible = settings.HoleEnabled && !hidden ? 1 : 0;
        RefreshStars();
    }
}
