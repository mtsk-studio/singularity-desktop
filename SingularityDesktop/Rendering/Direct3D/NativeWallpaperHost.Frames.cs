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
    Task fallbackWrite = Task.CompletedTask;

    void TickFrame()
    {
        if (disposed || parked || failedOnce)
            return;
        bool idle =
            state.Paused
            || (
                state.Static
                && !state.Active
                && !state.Hold
                && state.GravityStrength == 0
                && gravity == null
                && player == null
            );
        bool settled = idle && attached && firstLive && !dirty;
        timer.Interval = FrameTimer(settled, softwareAdapter);
        if (!settled || !state.Static || player != null || gravity != null)
            trimAt = 0;
        if (dev == null)
        {
            if (
                !DesktopIntegration.IsUserDesktop()
                || waitForInputDesktop && !DesktopIntegration.IsInteractiveDesktop()
            )
                return;
            Initialize();
            return;
        }
        long now = Environment.TickCount64;
        if (!Detached && attached && now >= layerAt)
        {
            layerAt = now + 250;
            if (!DesktopWallpaperLayer.Owns(Handle, parent, bounds))
            {
                parent = DesktopWallpaperLayer.Attach(Handle, bounds).Parent;
                dirty = true;
                scene?.RestoreEnvironment();
                WallpaperCompetition.Reassert();
            }
        }
        if (!mediaInitialized)
        {
            mediaInitialized = true;
            UpdateMedia();
            report("Native startup: live media initialization complete.");
        }
        if (playback.Failed)
            throw new InvalidOperationException("Native video decode failed.");
        double time = clock.Elapsed.TotalSeconds;
        if (player != null)
        {
            if (!started && playback.Ready)
            {
                player.PlaybackRate = rate;
                player.Play().CheckError();
                started = true;
            }
            if (!started && playback.Stalled(time) && (attached || ShellReady()))
                throw new TimeoutException("Native video startup timed out.");
            if (started && !paused && !state.Paused)
            {
                stallGuard ??= new VideoStallGuard(player);
                if (stallGuard.Heartbeat())
                {
                    StallPauses++;
                    paused = true;
                }
            }
            if (started && paused != state.Paused)
            {
                paused = state.Paused;
                if (paused)
                {
                    stallGuard?.Dispose();
                    stallGuard = null;
                    player.Pause().CheckError();
                }
                else
                {
                    player.Play().CheckError();
                    playback.ResetDeadline(time);
                }
            }
            if (
                started
                && !paused
                && player.OnVideoStreamTick(out long stamp)
                && stamp != long.MinValue
            )
            {
                player.TransferVideoFrame(surface!, null, new RawRect(0, 0, 1440, 1440), null);
                scene!.VideoFrameChanged();
                if (playback.Observe(stamp, time))
                    DecodedFrames++;
                poster = false;
                dirty = true;
            }
            if (
                started
                && !paused
                && playback.Stalled(time)
                && (attached || ShellReady())
            )
                throw new TimeoutException("Native video stopped presenting.");
        }
        if (!Detached && !attached && ShellReady())
        {
            if (!EarlyWallpaper.HasFrame(device))
                AttachPresented("poster recovery");
            dirty = true;
        }
        scene?.TrimEffects(time);
        if (
            !state.Paused
            && (
                gravity != null
                || state.Motion
                || state.SpaceDebris && !state.Static
                || state.Active
                || state.Hold
                || state.GravityStrength > 0
            )
        )
            dirty = true;
        if (dirty && time >= frameAt)
        {
            Draw(time);
            var interval = 1d / Math.Clamp(state.RenderFps, 15, 240);
            frameAt = gravity == null || time - frameAt >= interval
                ? time + interval : frameAt + interval;
        }
        if (
            attached
            && firstLive
            && !hidden
            && !state.Active
            && !state.Hold
            && state.GravityStrength == 0
            && now >= fallbackAt
            && fallbackWrite.IsCompleted
            && fallbackKey != writtenKey
            && !Detached
            && canWriteFallback()
        )
        {
            fallbackAt = now + 5000;
            fallbackWrite = WriteFallbackAsync();
        }
        // Drop driver scratch allocations once after sustained static playback.
        // Keep the swap chain and the environment textures for the next frame.
        if (settled && state.Static && player == null && gravity == null && !dirty)
        {
            if (trimAt == 0)
                trimAt = now + 1500;
            else if (now >= trimAt)
            {
                trimAt = long.MaxValue;
                using var idleDevice = dev.QueryInterfaceOrNull<IDXGIDevice3>();
                if (idleDevice != null)
                {
                    ctx!.ClearState();
                    idleDevice.Trim();
                }
            }
        }
    }

    async Task WriteFallbackAsync()
    {
        var key = fallbackKey;
        writtenKey = null;
        try
        {
            var png = ReadFrame(false);
            EarlyWallpaper.Save(device, bounds, state, png);
            await DesktopIntegration.ApplyFallbackAsync(png, bounds);
            if (disposed || parked)
                return;
            writtenKey = key;
            report("Native static fallback synchronized.");
        }
        catch (Exception ex)
        {
            if (!disposed && !parked)
                report("Native fallback deferred: " + ex.Message);
        }
    }

    int GravityDisplay =>
        (int)
            Math.Ceiling(
                state.Disk(bounds.Width, bounds.Height)
                    * 50
                    / 44
                    * Math.Clamp(DeviceDpi / 96d, 1, 2)
            );

    void Draw(double time)
    {
        scene!.Draw(target!, time, RenderDisc(time));
        chain!.Present(1, PresentFlags.None).CheckError();
        dirty = false;
        UpdateGraphicsStatus(time);
        if (
            !firstLive
            && (attached || ShellReady())
            && (
                state.Static
                || !state.HoleEnabled
                || gravity?.Completed > 0
                || gravity == null && !poster
            )
        )
        {
            if (!attached)
                AttachPresented("first usable frame");
            firstLive = true;
            report(
                "Native startup: first live frame presented ("
                    + clock.ElapsedMilliseconds
                    + " ms since host creation)."
            );
        }
    }

    void UpdateGraphicsStatus(double time)
    {
        if (gravity == null)
        {
            GpuDetails = state.HoleEnabled
                ? (state.Static ? "Static image" : "Video (lightweight) | 1440 x 1440 source")
                : "Space environment only";
            return;
        }
        var pixels = gravity.Completed == 0 ? 0 : gravity.EffectivePixels;
        GpuDetails = pixels <= 0 ? "Preparing real-time render..."
            : $"{(probe.Testing ? "Testing" : "Live render")}: {pixels} x {pixels}";
        var decision = probe.Observe(time, gravity.Completed, state.RenderFps,
            state.Paused || state.Active || state.Hold || hidden || state.BatteryRestricted
                || (state.LightSpeed == 0 && !probe.Testing),
            gpuSeconds, canAllocate);
        if (decision != null) adaptive(decision);
    }

    bool CanAllocate(string quality)
    {
        if (softwareAdapter || gpuSeconds <= 0) return false;
        using var dx = dev!.QueryInterface<IDXGIDevice>();
        using var adapter = dx.GetAdapter();
        using var memory = adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
        if (memory == null) return quality == "4k";
        try
        {
            var usage = memory.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
            ulong side = (ulong)NativeGravityLayer.Tier(quality).Pixels;
            // RGBA mip chain, output, lookup and driver headroom.
            ulong display = Math.Min(side, (ulong)Math.Max(256, GravityDisplay));
            ulong bytes = side * side * 6 + display * display * 4 + 32UL * 1024 * 1024;
            return usage.Budget > usage.CurrentUsage + bytes;
        }
        catch (SharpGen.Runtime.SharpGenException) { return false; }
    }

    void ReleaseTiming()
    {
        timing?.Dispose();
        beforeDisc?.Dispose();
        afterDisc?.Dispose();
        timing = beforeDisc = afterDisc = null;
        pendingTiming = false;
        gpuSeconds = 0;
    }

    unsafe bool TryTiming<T>(ID3D11Query query, out T value) where T : unmanaged
    {
        T sample = default;
        var result = ctx!.GetData(query, (IntPtr)(&sample), (uint)sizeof(T), AsyncGetDataFlags.DoNotFlush);
        value = sample;
        return result.Code == 0;
    }

    ID3D11ShaderResourceView? RenderDisc(double time)
    {
        if (gravity == null) return null;
        if (gravity.LiveQuality != probe.Quality)
        {
            ReleaseTiming();
            gravity.LiveQuality = probe.Quality;
        }
        gravity.Probing = probe.Testing;
        if (!probe.NeedsTiming || timingUnavailable || state.Paused)
        {
            if (!probe.NeedsTiming && timing != null) ReleaseTiming();
            return gravity.Render(state, time, GravityDisplay);
        }

        // Read GPU timestamps without waiting for the driver or including VSync.
        // A missing measurement prevents promotion to large render targets.
        if (timing == null)
        {
            try
            {
                timing = dev!.CreateQuery(new QueryDescription(QueryType.TimestampDisjoint));
                beforeDisc = dev.CreateQuery(new QueryDescription(QueryType.Timestamp));
                afterDisc = dev.CreateQuery(new QueryDescription(QueryType.Timestamp));
            }
            catch (SharpGen.Runtime.SharpGenException)
            {
                ReleaseTiming();
                timingUnavailable = true;
                return gravity.Render(state, time, GravityDisplay);
            }
        }
        if (pendingTiming)
        {
            if (!TryTiming(timing, out QueryDataTimestampDisjoint clockData)
                || !TryTiming(beforeDisc!, out ulong start) || !TryTiming(afterDisc!, out ulong end))
                return gravity.Render(state, time, GravityDisplay);
            pendingTiming = false;
            if (!clockData.Disjoint && clockData.Frequency > 0 && end > start)
            {
                double seconds = (end - start) / (double)clockData.Frequency;
                gpuSeconds = gpuSeconds == 0 ? seconds : .5 * (gpuSeconds + seconds);
            }
        }

        if (gravity.Completed == 0) return gravity.Render(state, time, GravityDisplay);
        int previous = gravity.Completed;
        ctx!.Begin(timing);
        ctx.End(beforeDisc!);
        try { return gravity.Render(state, time, GravityDisplay); }
        finally
        {
            ctx.End(afterDisc!);
            ctx.End(timing);
            pendingTiming = gravity.Completed > previous;
        }
    }
}
