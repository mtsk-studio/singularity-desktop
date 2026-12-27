using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Singularity.NativeGpuVideo;
using Vortice;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.MediaFoundation;
using static Vortice.Direct3D11.D3D11;
using static Vortice.MediaFoundation.MediaFactory;

namespace SingularityDesktop;

internal sealed partial class NativeWallpaperHost
{
    public void Publish(string json) => PublishScene(json, null);

    internal void PublishScene(string json, SceneSettings? parsed)
    {
        if (disposed || json == latest)
            return;
        timer.Interval = 8;
        latest = json;
        try
        {
            var next = parsed ?? SceneSettings.Parse(json);
            var old = state;
            state = next;
            var key = next with
            {
                Events = default,
                Active = false,
                Hold = false,
                Session = "",
                SoundEnabled = false,
                SoundVolume = 0,
                Vibration = false,
                DynamicGravity = false,
                TopSpeed = 100,
                EdgeSpeed = 100,
                TopStarSpeed = 100,
                EdgeStarSpeed = 100,
                LightSpeed = 100,
                GravityStrength = 0,
                GravityX = 0,
                GravityY = 0,
                RenderPaused = false,
                RenderFps = 60,
            };
            if (key != fallbackKey)
            {
                fallbackKey = key;
                fallbackAt = Environment.TickCount64 + 800;
            }
            if (scene == null)
                return;
            if (next.Top != old.Top)
                poster = false;
            if (next with { Events = default } != old with { Events = default })
            {
                scene.Apply(state);
                if (old.Paused != next.Paused || old.RenderFps != next.RenderFps
                    || old.Active != next.Active || old.Hold != next.Hold)
                    probe.ResetWindow(gravity?.Completed ?? 0);
                if (old.Paused && !next.Paused)
                    scene.RestoreEnvironment();
                UpdateMedia();
                dirty = true;
            }
            else if (next.Active || old.Active || next.Hold || old.Hold)
            {
                scene.ApplyEffects(state);
                dirty = true;
            }
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    internal byte[] ReadFrame(bool clean)
    {
        if (scene == null || ctx == null || dev == null || target == null)
            throw new InvalidOperationException("Native surface unavailable.");
        // Read an offscreen render target, not the current desktop; no visible flash.
        int w = bounds.Width,
            h = bounds.Height;
        using var render = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.RenderTarget
            )
        );
        using var rt = dev.CreateRenderTargetView(render);
        using var staging = dev.CreateTexture2D(
            new Texture2DDescription(
                Format.B8G8R8A8_UNorm,
                (uint)w,
                (uint)h,
                1,
                1,
                BindFlags.None,
                ResourceUsage.Staging,
                CpuAccessFlags.Read
            )
        );
        try
        {
            if (clean)
                scene.SetHidden(true);
            scene.Draw(
                rt,
                clock.Elapsed.TotalSeconds,
                clean ? null : RenderDisc(clock.Elapsed.TotalSeconds)
            );
            ctx.CopyResource(staging, render);
        }
        finally
        {
            if (clean)
                scene.SetHidden(hidden);
        }
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        var bits = bitmap.LockBits(
            new Rectangle(0, 0, w, h),
            ImageLockMode.WriteOnly,
            PixelFormat.Format32bppRgb
        );
        try
        {
            ctx.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None, out var mapped)
                .CheckError();
            try
            {
                var row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(
                        IntPtr.Add(mapped.DataPointer, (int)(y * mapped.RowPitch)),
                        row,
                        0,
                        row.Length
                    );
                    Marshal.Copy(row, 0, IntPtr.Add(bits.Scan0, y * bits.Stride), row.Length);
                }
            }
            finally
            {
                ctx.Unmap(staging, 0);
            }
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }
        using var ms = new MemoryStream();
        bitmap.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    public Task<string?> TakeDevourMatter() =>
        Task.FromResult<string?>(
            "data:image/png;base64," + Convert.ToBase64String(ReadFrame(true))
        );

    public Task<string?> TakeDevourDisc()
    {
        if (!state.HoleEnabled)
            return Task.FromResult<string?>(null);
        if (gravity != null && dev != null && ctx != null)
        {
            var png = scene!.ProceduralSnapshot(
                RenderDisc(clock.Elapsed.TotalSeconds)!
            );
            return Task.FromResult<string?>(
                JsonSerializer.Serialize(
                    new
                    {
                        kind = "gpu",
                        image = "data:image/png;base64," + Convert.ToBase64String(png),
                        extent = Math.Ceiling(state.Disk(bounds.Width, bounds.Height) * 50 / 44),
                        renderer = state.Renderer,
                    }
                )
            );
        }
        if (player == null || poster)
            return Task.FromResult<string?>(
                JsonSerializer.Serialize(new { kind = "static", renderer = state.Renderer })
            );
        var tag = Path.GetFileNameWithoutExtension(file).Split('-').Last();
        return Task.FromResult<string?>(
            JsonSerializer.Serialize(
                new
                {
                    kind = "video",
                    renderer = state.Renderer,
                    phase = player.CurrentTime / Math.Max(.001, player.Duration) % 1,
                    tag,
                }
            )
        );
    }

    public Task<string?> TakeDevourRocks()
    {
        if (scene == null || !state.SpaceDebris)
            return Task.FromResult<string?>(null);
        scene.UnpinRocks();
        var raw = scene.TakeRocks();
        if (raw == null)
            return Task.FromResult<string?>(null);
        using var doc = JsonDocument.Parse(raw);
        return Task.FromResult<string?>(
            JsonSerializer.Serialize(
                new
                {
                    field = doc.RootElement,
                    settings = new
                    {
                        stars = state.Stars,
                        spaceDebris = state.SpaceDebris,
                        debrisDensity = state.DebrisDensity,
                        debrisSize = state.DebrisSize,
                        debrisDrift = state.DebrisDrift,
                        radiusRatio = state.RadiusRatio,
                        batteryRestricted = state.BatteryRestricted,
                        renderer = state.Renderer,
                    },
                }
            )
        );
    }

    public Task ReturnDevourRocks(string? s)
    {
        scene?.ReturnRocks(s);
        return Task.CompletedTask;
    }

    public Task UnpinDevourRocks()
    {
        scene?.UnpinRocks();
        return Task.CompletedTask;
    }

    public async Task SetDevourHoleHidden(bool v)
    {
        hidden = v;
        scene?.SetHidden(v);
        dirty = true;
        if (attached)
            Draw(clock.Elapsed.TotalSeconds);
        await Task.Delay(90);
    }
}
