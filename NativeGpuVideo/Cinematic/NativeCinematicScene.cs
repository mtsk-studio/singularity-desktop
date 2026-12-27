using System.Text.Json;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Color = System.Drawing.Color;

namespace Singularity.NativeGpuVideo;

internal sealed class NativeCinematicScene : IDisposable
{
    readonly ID3D11Device dev;
    readonly ID3D11DeviceContext ctx;
    readonly int w,
        h;
    readonly SceneSettings s;
    readonly NativeCinematicTimeline.Settings config;
    readonly NativeCinematicTimeline timeline = new(x => x * x * (3 - 2 * x));
    readonly NativeEffectBatch batch;
    readonly NativeMatterRenderer matter;
    readonly CinematicDiscLayer discLayer;
    readonly NativeRuptureLayer rupture;
    readonly NativeEffectBatch.ImageAsset photo,
        still,
        mask;
    readonly ID3D11Texture2D? videoTexture;
    readonly ID3D11ShaderResourceView? videoView;
    readonly ID3D11BlendState alpha;
    readonly RockLayer? rocks;
    readonly RockSettings rockSettings;
    readonly string? originalRocks;
    readonly RectangleF[] rockWindows;
    readonly bool suppressRocks;
    readonly double discExtent;
    NativeCinematicTimeline.VoidCarry carry = NativeCinematicTimeline.VoidCarry.Neutral;
    bool depthAvailable,
        videoReady,
        rockReformed,
        rockLocked;
    double last = -1,
        voidTime;
    internal string Kind { get; }

    internal NativeCinematicScene(
        ID3D11Device dev,
        ID3D11DeviceContext ctx,
        string assets,
        string shaders,
        Bitmap screenshot,
        SceneSettings state,
        NativeCinematicTimeline.Settings config,
        JsonElement disc,
        JsonElement rockPacket,
        JsonElement windows,
        bool suppress
    )
    {
        this.dev = dev;
        this.ctx = ctx;
        w = screenshot.Width;
        h = screenshot.Height;
        s = state;
        this.config = config;
        suppressRocks = suppress;
        batch = new NativeEffectBatch(dev, ctx, shaders, w, h);
        matter = new NativeMatterRenderer(dev, ctx, shaders, w, h);
        discLayer = new CinematicDiscLayer(dev, ctx, shaders, w, h);
        rupture = new NativeRuptureLayer(dev, ctx, batch, assets, shaders, w, h, state);
        photo = batch.Load(screenshot);
        alpha = dev.CreateBlendState(BlendDescription.NonPremultiplied);
        Kind =
            disc.ValueKind == JsonValueKind.Object && disc.TryGetProperty("kind", out var k)
                ? k.GetString() ?? "video"
                : "video";
        if (Kind == "gpu")
        {
            string data = disc.GetProperty("image").GetString() ?? "";
            using var ms = new MemoryStream(Convert.FromBase64String(data[22..]));
            using var b = new Bitmap(ms);
            still = batch.Load(b);
            discExtent = disc.GetProperty("extent").GetDouble();
        }
        else
        {
            using var b = new Bitmap(
                Path.Combine(assets, (s.Top ? "top" : "edge") + "-preview.jpg")
            );
            still = batch.Load(b);
            discExtent = 1440 * NativeCinematicTimeline.DisplayDisk(w, h, config).BaseScale;
        }
        using (
            var b = new Bitmap(Path.Combine(assets, (s.Top ? "top" : "edge") + "-star-mask.png"))
        )
            mask = batch.Load(b);
        if (Kind == "video")
        {
            videoTexture = dev.CreateTexture2D(
                new Texture2DDescription(
                    Format.B8G8R8A8_UNorm,
                    1440,
                    1440,
                    1,
                    1,
                    BindFlags.RenderTarget | BindFlags.ShaderResource
                )
            );
            videoView = dev.CreateShaderResourceView(videoTexture);
        }
        var regions = new List<RectangleF>();
        if (windows.ValueKind == JsonValueKind.Array)
            foreach (var a in windows.EnumerateArray())
                regions.Add(
                    new(
                        (float)a.GetProperty("x").GetDouble(),
                        (float)a.GetProperty("y").GetDouble(),
                        (float)a.GetProperty("w").GetDouble(),
                        (float)a.GetProperty("h").GetDouble()
                    )
                );
        rockWindows = regions.ToArray();
        if (
            !suppress
            && rockPacket.ValueKind == JsonValueKind.Object
            && rockPacket.TryGetProperty("field", out var field)
            && rockPacket.TryGetProperty("settings", out var setting)
        )
        {
            rockSettings = SceneSettings.Parse(setting.GetRawText()).Rocks with
            {
                DevourSpeed = (int)config.DevourSpeed,
            };
            originalRocks = field.GetRawText();
            rocks = new RockLayer(dev, ctx, shaders, w, h);
            rocks.Apply(rockSettings);
            if (!rocks.Field.Restore(originalRocks, w, h))
                throw new InvalidDataException("Debris transfer state");
            rocks.Field.RemoveWhere(HitsWindow);
        }
    }

    bool HitsWindow(NativeRockField.Rock o)
    {
        float r = (float)(o.Size * .55);
        var b = new RectangleF((float)(o.X - r) / w, (float)(o.Y - r) / h, 2 * r / w, 2 * r / h);
        return rockWindows.Any(x => x.IntersectsWith(b));
    }

    internal IDXGISurface? VideoSurface() => videoTexture?.QueryInterface<IDXGISurface>();

    internal void VideoReady() => videoReady = true;

    internal void WarmRupture() => rupture.EnsureAtlas();

    internal NativeCinematicTimeline.Sample Draw(
        ID3D11RenderTargetView target,
        string phase,
        double elapsed,
        double now
    )
    {
        NativeCinematicTimeline.Sample sample = phase switch
        {
            "absorb" => timeline.SampleAbsorb(elapsed * 1000, w, h, config),
            "void" => timeline.SampleVoid(elapsed, Kind == "video" && videoReady, w, h, config),
            "restore" => timeline.SampleRestore(
                NativeCinematicTimeline.RestoreTimeline(elapsed, config),
                depthAvailable,
                carry,
                w,
                h,
                config
            ),
            "shutdown-final" => timeline.SampleShutdownFinal(elapsed, false, carry, w, h, config),
            _ => timeline.SampleAbsorb(0, w, h, config),
        };
        double t = sample.MatterRestoreSeconds ?? 0,
            disk = sample.Hole.Geometry.DiskDiameterPixels;
        bool restore = phase is "restore" or "shutdown-final";
        if (phase == "void")
        {
            depthAvailable = Kind == "video" && videoReady;
            carry = sample.VoidCarry;
            voidTime = elapsed;
        }
        ctx.ClearRenderTargetView(target, new Color4(0, 0, 0, 1));
        ctx.OMSetRenderTargets(target);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        float horizon = (float)(disk * (s.Top ? .132 : .12));
        if (sample.Matter == NativeCinematicTimeline.MatterOperation.Draw)
            matter.Draw(
                target,
                photo.View,
                (float)(sample.MatterProgress ?? 0),
                false,
                false,
                (float)s.Angle,
                !s.Top,
                horizon
            );
        else if (restore)
            matter.Draw(
                target,
                photo.View,
                (float)t,
                true,
                config.Shutdown,
                (float)s.Angle,
                !s.Top,
                horizon,
                (float)timeline.RestoreShake(t, config)
            );
        ctx.OMSetRenderTargets(target);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        var image = videoReady && videoView != null ? videoView : still.View;
        float opacity = (float)(sample.Hole.Opacity ?? 1);
        var p = new CinematicDiscParams
        {
            W = w,
            H = h,
            Extent = (float)(discExtent * sample.Hole.Scale / sample.Hole.Geometry.BaseScale),
            Span = (float)sample.Hole.Geometry.ScaleX,
            OffsetX = (float)sample.Hole.OffsetXPixels,
            OffsetY = (float)sample.Hole.OffsetYPixels,
            Angle = (float)s.Angle,
            Opacity = opacity,
            Brightness = (float)(sample.Hole.DiscLight * (Kind == "gpu" ? 1 : s.Brightness / 100d)),
            Contrast = s.Contrast / 100f,
            Saturation = s.Saturation / 100f,
            Hue = s.HueShift,
            Temperature = s.Temperature,
            Glow = s.Glow,
            Palette = s.PaletteId,
            Kind =
                Kind == "gpu" ? 2
                : videoReady ? 0
                : 1,
            Edge = s.Top ? 0 : 1,
        };
        discLayer.Draw(target, image, mask.View, in p);
        if (
            depthAvailable
            && sample.DepthOpacity is double depthAlpha
            && depthAlpha > 0
            && videoView != null
        )
        {
            batch.Fill(Color.Black, depthAlpha);
            p.Opacity = (float)depthAlpha;
            p.Extent = (float)(disk / (s.Top ? .77 : .82));
            p.Amount = (float)Math.Clamp(voidTime / 2.2, 0, 1);
            p.Amount = p.Amount * p.Amount * (3 - 2 * p.Amount);
            p.EyeX = (float)Math.Sin(voidTime * .55);
            p.EyeY = (float)(Math.Sin(voidTime * .37 + .4) * .65);
            discLayer.DrawDepth(target, videoView, in p);
        }
        if (restore)
            rupture.Draw(target, t, disk, rocks != null, suppressRocks);
        if (rocks != null)
        {
            double dt = last < 0 ? 0 : Math.Clamp(now - last, 0, .1);
            last = now;
            bool visible = phase != "void" && (!restore || t >= 2.35);
            if (visible)
            {
                if (restore && !rockReformed)
                {
                    rocks.Field.Reform(w, h, rockSettings, disk, originalRocks!);
                    rockReformed = true;
                }
                if (restore)
                {
                    if (t < 19.3 || !rockLocked)
                    {
                        rocks.Field.RestorePath(w, h, rockSettings, disk, t, config.Shutdown);
                        if (t >= 19.3)
                            rockLocked = true;
                    }
                    if (t >= 19.3 && !config.Shutdown)
                        rocks.Field.Advance(w, h, rockSettings, disk, dt);
                }
                else
                    rocks.Field.Advance(
                        w,
                        h,
                        rockSettings,
                        disk,
                        dt,
                        "absorb",
                        sample.MatterProgress ?? 0
                    );
                ctx.OMSetBlendState(alpha);
                ctx.IASetInputLayout(null!);
                ctx.OMSetRenderTargets(target);
                rocks.DrawCurrent(disk, !restore || t >= 5.15);
            }
        }
        if (sample.ShadeOpacity is double shade && shade > 0)
            batch.Fill(Color.Black, shade);
        ctx.PSSetShaderResource(0, null!);
        ctx.PSSetShaderResource(1, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return sample;
    }

    internal string? RockSnapshot() => rocks?.Field.Snapshot();

    internal string? FrontRocks()
    {
        if (rocks == null)
            return null;
        var ids = rocks
            .Field.Items.Where(o => o.State == "drift" && HitsWindow(o))
            .Select(o => o.Id)
            .ToHashSet();
        if (ids.Count == 0)
            return null;
        using var img = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.RenderTarget
            )
        );
        using var rt = dev.CreateRenderTargetView(img);
        ctx.ClearRenderTargetView(rt, new Color4(0, 0, 0, 0));
        ctx.OMSetRenderTargets(rt);
        ctx.RSSetViewport(new Viewport(0, 0, w, h));
        ctx.IASetInputLayout(null!);
        ctx.OMSetBlendState(alpha);
        rocks.DrawCurrent(s.Disk(w, h), true, ids);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!);
        return JsonSerializer.Serialize(
            new
            {
                ids,
                png = Convert.ToBase64String(NativeGpuReadback.Png(dev, ctx, img, true, true)),
            }
        );
    }

    public void Dispose()
    {
        rocks?.Dispose();
        videoView?.Dispose();
        videoTexture?.Dispose();
        mask.Dispose();
        still.Dispose();
        photo.Dispose();
        rupture.Dispose();
        discLayer.Dispose();
        matter.Dispose();
        batch.Dispose();
        alpha.Dispose();
    }
}
