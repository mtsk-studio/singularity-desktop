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

internal sealed class SceneCompositor : IDisposable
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

    void RefreshStars()
    {
        bool hole = settings.HoleEnabled && !hidden,
            motion = settings.Motion && !hidden;
        var key = (
            Math.Clamp(settings.Stars, 0, 10000),
            (double)state.Disk,
            settings.Top,
            settings.Angle,
            settings.Span,
            hole,
            motion
        );
        if (starKey == key)
            return;
        raster.DrawAlpha(
            backgroundPixels,
            key.Item1,
            key.Item2,
            key.Item3,
            key.Item4,
            key.Item5,
            hole,
            motion
        );
        context.PSSetShaderResource(2, null!);
        context.UpdateSubresource(backgroundPixels, background, 0, (uint)width);
        context.PSSetShaderResource(3, null!);
        orbitView?.Dispose();
        orbit?.Dispose();
        orbitView = null;
        orbit = null;
        starKey = key;
        state.OrbitW = state.OrbitH = 0;
        orbitPhase = 0;
        lastOrbit = -1;
        if (!motion || key.Item1 == 0)
        {
            // Retain only a bounded CPU pair across transient battery changes.
            // Oversized views and permanent opt-outs release their buffers.
            if (!settings.BatteryRestricted || orbitPixels?.Length > 1024 * 1024 || key.Item1 == 0)
                orbitMask = orbitPixels = null;
            return;
        }
        int margin = (int)Math.Ceiling(state.Disk * .552 * Math.Max(1, state.Span) + 4),
            x = Math.Max(0, width / 2 - margin),
            y = Math.Max(0, height / 2 - margin);
        orbitBounds = new Rectangle(
            x,
            y,
            Math.Min(width - x, margin * 2),
            Math.Min(height - y, margin * 2)
        );
        int count = orbitBounds.Width * orbitBounds.Height;
        if (orbitPixels?.Length != count || orbitMask == null)
        {
            orbitPixels = new byte[count];
            orbitMask = new byte[count];
        }
        else
            Array.Clear(orbitMask); // Disk geometry or angle may have changed.
        orbit = device.CreateTexture2D(
            new Texture2DDescription(
                Format.R8_UNorm,
                (uint)orbitBounds.Width,
                (uint)orbitBounds.Height,
                1,
                1,
                BindFlags.ShaderResource
            )
        );
        orbitView = device.CreateShaderResourceView(orbit);
        state.OrbitX = orbitBounds.X;
        state.OrbitY = orbitBounds.Y;
        state.OrbitW = orbitBounds.Width;
        state.OrbitH = orbitBounds.Height;
        UpdateOrbit(0);
    }

    void UploadBitmap(Bitmap image, ID3D11Texture2D texture)
    {
        using var copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
        {
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(image, 0, 0);
        }
        var bits = copy.LockBits(
            new Rectangle(0, 0, copy.Width, copy.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb
        );
        try
        {
            context.UpdateSubresource(texture, 0, null, bits.Scan0, (uint)bits.Stride, 0);
        }
        finally
        {
            copy.UnlockBits(bits);
        }
    }

    internal void ShowPoster()
    {
        bloomDirty = true;
        context.PSSetShaderResource(0, null!);
        using var image = new Bitmap(
            Path.Combine(assets, (settings.Top ? "top" : "edge") + "-preview.jpg")
        );
        UploadBitmap(image, source);
    }

    // Media Foundation writes the texture through its DXGI surface.
    internal void VideoFrameChanged() => bloomDirty = true;

    internal IDXGISurface MediaSurface() => source.QueryInterface<IDXGISurface>();

    internal string TakeRocks() => Rocks.Snapshot();

    internal void ReturnRocks(string? snapshot) => Rocks.Return(snapshot);

    internal void UnpinRocks() => rocks?.Unpin();

    // Retain the same projected field and orbital phase across desktop changes.
    // A resume can invalidate static content without changing any settings.
    internal void RestoreEnvironment()
    {
        bloomDirty = true;
        context.PSSetShaderResource(2, null!);
        context.UpdateSubresource(backgroundPixels, background, 0, (uint)width);
        context.PSSetShaderResource(4, null!);
        context.UpdateSubresource(NativeSpaceAssets.Nebula(), nebula, 0, 384 * 4);
        rocks?.RestoreAtlas();
        lastOrbit = -1;
        lastTime = -1;
    }

    double uploadedPhase = double.NaN;

    void UpdateOrbit(double seconds)
    {
        if (
            orbit == null
            || orbitPixels == null
            || orbitMask == null
            || lastOrbit >= 0 && (uploadedPhase == orbitPhase || seconds - lastOrbit < 1d / 30)
        )
            return;
        lastOrbit = seconds;
        uploadedPhase = orbitPhase;
        raster.DrawAlpha(
            orbitPixels,
            settings.Stars,
            state.Disk,
            settings.Top,
            settings.Angle,
            settings.Span,
            true,
            true,
            true,
            orbitPhase,
            orbitBounds,
            orbitMask
        );
        context.PSSetShaderResource(3, null!);
        context.UpdateSubresource(orbitPixels, orbit, 0, (uint)orbitBounds.Width);
    }

    internal void Draw(
        ID3D11RenderTargetView target,
        double seconds,
        ID3D11ShaderResourceView? procedural = null,
        long? stampOverride = null
    )
    {
        double dt = lastTime < 0 ? 0 : Math.Clamp(seconds - lastTime, 0, .1);
        lastTime = seconds;
        if (!settings.Paused)
            orbitPhase += dt * settings.StarSpeed;
        UpdateOrbit(seconds);
        if (!settings.Paused && !settings.BatteryRestricted)
            trailClock +=
                dt
                * (
                    settings.Renderer is "auto" or "procedural"
                        ? Math.Clamp(settings.LightSpeed, 0, 300) / 100d
                        : 1
                );
        TrimEffects(seconds);
        state.Procedural = procedural == null ? 0 : 1;
        state.AnchorX =
            procedural != null ? .5f
            : settings.Top ? .50025f
            : .5145f;
        state.AnchorY =
            procedural != null ? .5f
            : settings.Top ? .49733f
            : .5015f;
        long stamp = stampOverride ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var vibration = procedural == null && !hidden ? icons?.Vibration(state.Disk, stamp) : null;
        state.OffsetX = vibration?.X ?? 0;
        state.OffsetY = vibration?.Y ?? 0;
        context.UpdateSubresource(in state, constants);
        PrepareBloom(procedural == null && state.Glow > 100 && state.HoleVisible > 0);
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetShader(backgroundShader);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, sourceView);
        context.PSSetShaderResource(1, maskView);
        context.PSSetShaderResource(2, backgroundView);
        context.PSSetShaderResource(3, orbitView!);
        context.PSSetShaderResource(4, nebulaView);
        context.PSSetSampler(0, sampler);
        context.OMSetRenderTargets(target);
        context.RSSetViewport(new Viewport(0, 0, width, height));
        context.Draw(3, 0);
        context.OMSetBlendState(alpha);
        DrawDistant();
        context.OMSetBlendState(alpha);
        rocks?.Draw(state.Disk, seconds, hidden);
        context.IASetInputLayout(null!);
        context.VSSetShader(vertex);
        context.PSSetShader(holeShader);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetShaderResource(0, procedural ?? sourceView);
        context.PSSetShaderResource(1, maskView);
        context.PSSetShaderResource(5, bloomYView!);
        context.PSSetSampler(0, sampler);
        context.Draw(3, 0);
        context.PSSetShaderResource(5, null!);
        if (!hidden && effects != null)
        {
            NativeGravityTrails.Draw(
                effects,
                width,
                height,
                state.Disk,
                settings,
                trailClock,
                raster
            );
            icons?.Draw(state.Disk, stamp);
        }
        context.OMSetBlendState(opaque);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
    }

    static double Rnd(int i)
    {
        double v = Math.Sin(i * 127.1 + 311.7) * 43758.5453123;
        return v - Math.Floor(v);
    }

    void DrawDistant()
    {
        if (!settings.RealisticSpace || settings.Stars <= 0)
        {
            distant?.Dispose();
            distant = null;
            return;
        }
        // At most 44 sprites plus 7 two-stroke highlights. A small buffer
        // avoids renaming a 1 MiB dynamic vertex buffer on each material change.
        distant ??= new NativeEffectBatch(device, context, shaderRoot, width, height, 512);
        int n = (int)Math.Floor(44 * Math.Sqrt(Math.Clamp(settings.Stars, 0, 10000) / 10000d));
        for (int i = 0; i < n; i++)
        {
            double x = Rnd(i + 500) * width,
                y = Rnd(i + 700) * height,
                dx = x - width * .5,
                dy = y - height * .5;
            if (dx * dx + dy * dy < state.Disk * state.Disk * .53 * .53)
                continue;
            var c =
                i % 3 == 0 ? System.Drawing.Color.FromArgb(133, 175, 255)
                : i % 3 == 1 ? System.Drawing.Color.FromArgb(255, 211, 162)
                : System.Drawing.Color.FromArgb(210, 224, 255);
            double r = .7 + Rnd(i + 900) * 1.15;
            distant.Sprite(null, x, y, r * 2, r * 2, 0, c, .22 + .25 * Rnd(i + 1000));
            if (i % 7 == 0)
            {
                distant.Line(x - 3, y, x + 3, y, .7, c, .11, false);
                distant.Line(x, y - 3, x, y + 3, .7, c, .11, false);
            }
        }
        distant.Flush();
        context.IASetInputLayout(null!);
    }

    // Only the low-frequency glow uses smaller targets. The source,
    // star mask, disc detail and presentation surface remain full size.
    const int BloomSize = 720;
    bool bloomDirty = true;

    void PrepareBloom(bool on)
    {
        if (!on)
        {
            ReleaseBloom();
            return;
        }
        // Orbit and debris can animate between decoded frames. Reuse glow
        // until its source texture or colour inputs change.
        if (bloomX != null && !bloomDirty)
            return;
        if (bloomX == null)
        {
            blurX = device.CreatePixelShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.blurx.cso"))
            );
            blurY = device.CreatePixelShader(
                File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.blury.cso"))
            );
            var desc = new Texture2DDescription(
                Format.R8G8B8A8_UNorm,
                BloomSize,
                BloomSize,
                1,
                1,
                BindFlags.RenderTarget | BindFlags.ShaderResource
            );
            bloomX = device.CreateTexture2D(desc);
            bloomY = device.CreateTexture2D(desc);
            bloomXView = device.CreateShaderResourceView(bloomX);
            bloomYView = device.CreateShaderResourceView(bloomY);
            bloomXTarget = device.CreateRenderTargetView(bloomX);
            bloomYTarget = device.CreateRenderTargetView(bloomY);
        }
        context.PSSetShaderResource(5, null!);
        context.PSSetShaderResource(0, null!);
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.PSSetSampler(0, sampler);
        context.RSSetViewport(new Viewport(0, 0, BloomSize, BloomSize));
        context.OMSetRenderTargets(bloomXTarget!);
        context.PSSetShader(blurX!);
        context.PSSetShaderResource(0, sourceView);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets(bloomYTarget!);
        context.PSSetShader(blurY!);
        context.PSSetShaderResource(0, bloomXView!);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        bloomDirty = false;
    }

    void ReleaseBloom()
    {
        if (bloomX == null)
            return;
        context.PSSetShaderResource(5, null!);
        bloomXTarget?.Dispose();
        bloomYTarget?.Dispose();
        bloomXView?.Dispose();
        bloomYView?.Dispose();
        bloomX.Dispose();
        bloomY?.Dispose();
        blurX?.Dispose();
        blurY?.Dispose();
        bloomX = bloomY = null;
        bloomXTarget = bloomYTarget = null;
        bloomXView = bloomYView = null;
        blurX = blurY = null;
    }

    internal byte[] ProceduralSnapshot(ID3D11ShaderResourceView view)
    {
        using var resource = view.Resource;
        using var texture = resource.QueryInterface<ID3D11Texture2D>();
        var desc = texture.Description;
        using var result = device.CreateTexture2D(
            new Texture2DDescription(
                desc.Format,
                desc.Width,
                desc.Height,
                1,
                1,
                BindFlags.RenderTarget
            )
        );
        using var rt = device.CreateRenderTargetView(result);
        detailShader ??= device.CreatePixelShader(
            File.ReadAllBytes(Path.Combine(shaderRoot, "Scene.detail.cso"))
        );
        context.IASetInputLayout(null!);
        context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.VSSetShader(vertex);
        context.PSSetShader(detailShader);
        context.OMSetBlendState(opaque);
        context.PSSetConstantBuffer(0, constants);
        context.OMSetRenderTargets(rt);
        context.RSSetViewport(new Viewport(0, 0, desc.Width, desc.Height));
        context.PSSetShaderResource(0, view);
        context.Draw(3, 0);
        context.PSSetShaderResource(0, null!);
        context.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return NativeGpuReadback.Png(device, context, result, true, false);
    }

    public void Dispose()
    {
        ReleaseBloom();
        distant?.Dispose();
        detailShader?.Dispose();
        icons?.Dispose();
        audio?.Dispose();
        effects?.Dispose();
        orbitView?.Dispose();
        orbit?.Dispose();
        backgroundView.Dispose();
        maskView.Dispose();
        sourceView.Dispose();
        background.Dispose();
        mask.Dispose();
        source.Dispose();
        sampler.Dispose();
        constants.Dispose();
        rocks?.Dispose();
        nebulaView.Dispose();
        nebula.Dispose();
        opaque.Dispose();
        alpha.Dispose();
        backgroundShader.Dispose();
        holeShader.Dispose();
        vertex.Dispose();
    }
}
