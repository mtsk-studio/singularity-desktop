using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class StandaloneHost
{
    string FallbackSpec()
    {
        try
        {
            using var doc = JsonDocument.Parse(latest);
            var q = doc.RootElement;
            if (
                !q.TryGetProperty("style", out var st)
                || (q.GetProperty("active").GetBoolean() || q.GetProperty("hold").GetBoolean())
            )
                return "";
            var b = targetBounds;
            return JsonSerializer.Serialize(
                new
                {
                    holeEnabled = q.TryGetProperty("holeEnabled", out var he)
                        ? he.GetBoolean()
                        : true,
                    style = st.GetString(),
                    size = q.GetProperty("size").GetDouble(),
                    rotation = q.GetProperty("rotation").GetInt32(),
                    stars = q.GetProperty("stars").GetInt32(),
                    realisticSpace = q.GetProperty("realisticSpace").GetBoolean(),
                    spaceDebris = q.GetProperty("spaceDebris").GetBoolean(),
                    debrisDensity = q.GetProperty("debrisDensity").GetInt32(),
                    debrisSize = q.GetProperty("debrisSize").GetInt32(),
                    debrisDrift = q.GetProperty("debrisDrift").GetInt32(),
                    spaceDust = q.GetProperty("spaceDust").GetInt32(),
                    palette = q.GetProperty("palette").GetString(),
                    temperature = q.GetProperty("temperature").GetInt32(),
                    brightness = q.GetProperty("brightness").GetInt32(),
                    glow = q.GetProperty("glow").GetInt32(),
                    discSpan = q.GetProperty("discSpan").GetInt32(),
                    contrast = q.GetProperty("contrast").GetInt32(),
                    saturation = q.GetProperty("saturation").GetInt32(),
                    hueShift = q.GetProperty("hueShift").GetInt32(),
                    starBrightness = q.GetProperty("starBrightness").GetInt32(),
                    renderer = q.GetProperty("renderer").GetString(),
                    discStyle = q.GetProperty("discStyle").GetString(),
                    quality = q.GetProperty("gpuQuality").GetString(),
                    battery = q.GetProperty("batteryRestricted").GetBoolean(),
                    width = b.Width,
                    height = b.Height,
                }
            );
        }
        catch
        {
            return "";
        }
    }

    async Task RefreshFallbackAsync()
    {
        if (
            disposed
            || parked
            || !Ready
            || fallbackBusy
            || devourHidden
            || intentionalPause
            || !canWriteFallback()
        )
            return;
        if (!DesktopIntegration.IsInteractiveDesktop())
        {
            if (!fallbackDeferred)
            {
                fallbackDeferred = true;
                report("Static fallback deferred until the interactive desktop is available.");
            }
            return;
        }
        if (fallbackDeferred)
        {
            fallbackDeferred = false;
            fallbackRetryAt = 0;
            fallbackFailures = 0;
            fallbackChanged = Environment.TickCount64;
            report("Interactive desktop available; resuming static fallback.");
        }
        if (Environment.TickCount64 < fallbackRetryAt)
            return;
        var spec = FallbackSpec();
        if (spec == "")
            return;
        if (spec != desiredFallback)
        {
            desiredFallback = spec;
            fallbackChanged = Environment.TickCount64;
            return;
        }
        if (spec == appliedFallback)
        {
            if (Environment.TickCount64 - fallbackVerified < 10000)
                return;
            fallbackVerified = Environment.TickCount64;
            try
            {
                if (DesktopIntegration.IsFallbackCurrent(appliedFallbackPath, targetBounds))
                    return;
                appliedFallback = "";
            }
            catch (Exception ex)
            {
                report("Static fallback verification: " + ex.Message);
                return;
            }
        }
        if (Environment.TickCount64 - fallbackChanged < 550)
            return;
        fallbackBusy = true;
        try
        {
            var json = await web.ExecuteScriptAsync("window.createStaticFallback(" + spec + ")");
            if (
                disposed
                || parked
                || intentionalPause
                || devourHidden
                || !canWriteFallback()
                || !DesktopIntegration.IsInteractiveDesktop()
                || spec != FallbackSpec()
            )
                return;
            var image = JsonSerializer.Deserialize<string>(json);
            if (image == null || !image.StartsWith("data:image/png;base64,"))
                return;
            var bytes = Convert.FromBase64String(image[22..]);
            SavePreview(spec, bytes);
            string path = await DesktopIntegration.ApplyFallbackAsync(bytes, targetBounds);
            if (disposed || parked)
                return;
            fallbackVerified = Environment.TickCount64;
            appliedFallback = spec;
            appliedFallbackPath = path;
            fallbackFailures = 0;
            fallbackRetryAt = 0;
            report("Static fallback synchronized: " + spec + " | " + Path.GetFileName(path));
        }
        catch (Exception ex)
        {
            if (disposed || parked)
                return;
            fallbackFailures = Math.Min(6, fallbackFailures + 1);
            fallbackRetryAt =
                Environment.TickCount64 + Math.Min(120000, 5000L * (1L << fallbackFailures));
            report(
                "Static fallback retry deferred (" + ex.HResult.ToString("X8") + "): " + ex.Message
            );
        }
        finally
        {
            fallbackBusy = false;
        }
    }

    void RecoverGraphics(string why, bool balanced)
    {
        if (disposed)
            return;
        expectingGpu = false;
        healthKey = "";
        healthAt = progressAt = Environment.TickCount64;
        report(device + " graphics recovery: " + why);
        recoverGraphics(why, balanced);
    }

    void OnGraphicsHealth(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            var q = doc.RootElement;
            var key =
                q.GetProperty("requested").GetString() + ":" + q.GetProperty("quality").GetString();
            if (key != healthKey)
                return;
            long now = Environment.TickCount64;
            healthAt = now;
            bool paused = q.GetProperty("paused").GetBoolean(),
                active = q.GetProperty("active").GetBoolean();
            long frames = q.GetProperty("completed").GetInt64();
            if (paused || !active || frames != completed || !gpuReportedActive)
                progressAt = now;
            completed = frames;
            gpuReportedActive = active;
            var adapter = q.TryGetProperty("adapter", out var a) ? a.GetString() ?? "" : "";
            ActiveAdapter = expectingGpu && !paused ? adapter : "";
            int pixels = q.TryGetProperty("actual", out var px) ? px.GetInt32() : 0;
            double fps = q.TryGetProperty("fps", out var fr) ? fr.GetDouble() : 0;
            string tier = q.TryGetProperty("tier", out var tq) ? tq.GetString() ?? "" : "";
            GpuDetails =
                paused ? "Paused"
                : pixels > 0
                    ? $"Effective quality: {tier.ToUpperInvariant()} | {pixels} x {pixels} | {fps:0.0} FPS"
                : expectingGpu && !string.IsNullOrEmpty(adapter)
                    ? "Testing sustainable GPU resolution..."
                : "";
            if (
                active
                && !paused
                && expectingGpu
                && q.TryGetProperty("settled", out var settled)
                && settled.GetBoolean()
                && WallpaperProfile.Qualities.Contains(tier)
                && Array.IndexOf(WallpaperProfile.Qualities, tier)
                    < Array.IndexOf(
                        WallpaperProfile.Qualities,
                        q.GetProperty("quality").GetString()
                    )
            )
            {
                recoverGraphics("adaptive-quality:" + tier, true);
                return;
            }
            if (
                !string.IsNullOrEmpty(adapter)
                && expectingGpu
                && adapterKey != "auto"
                && adapterKey != "cpu"
                && (selectedAdapter == null || !selectedAdapter.Matches(adapter))
            )
            {
                RecoverGraphics(
                    "Selected GPU could not be verified; actual adapter: " + adapter,
                    false
                );
            }
        }
        catch { }
    }

    void CheckGraphicsHealth()
    {
        if (!ready || !presentable || parked || intentionalPause || devourHidden || disposed)
            return;
        long now = Environment.TickCount64;
        if (!expectingGpu)
        {
            if (now - healthAt > 15000)
            {
                report("Wallpaper heartbeat timed out; recreating without changing user settings.");
                RecreateRenderer();
            }
            return;
        }
        if (now - healthAt > 9000 || gpuReportedActive && now - progressAt > 6500)
        {
            RecoverGraphics(
                "Renderer stopped responding or GPU made no completed-frame progress",
                false
            );
            if (coreConfigured && !disposed)
                try
                {
                    web.CoreWebView2.Reload();
                }
                catch { }
        }
    }

    public void Publish(string json)
    {
        latest = json;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var q = doc.RootElement;
            string requested = q.GetProperty("renderer").GetString() ?? "video";
            var key = requested + ":" + q.GetProperty("gpuQuality").GetString();
            bool paused =
                q.GetProperty("renderPaused").GetBoolean()
                || q.GetProperty("batteryRestricted").GetBoolean();
            if (healthKey != key || intentionalPause != paused)
            {
                healthKey = key;
                healthAt = progressAt = Environment.TickCount64;
                completed = 0;
                gpuReportedActive = false;
            }
            expectingGpu =
                (requested == "auto" || requested == "procedural")
                && (!q.TryGetProperty("holeEnabled", out var hole) || hole.GetBoolean());
            intentionalPause = paused;
            if (ready && coreConfigured && memoryLow != paused)
            {
                RendererEnvironment.Memory(web.CoreWebView2, paused);
                memoryLow = paused;
            }
            if (!expectingGpu || paused)
            {
                ActiveAdapter = "";
                GpuDetails = "";
            }
        }
        catch { }
        if (!ready || !coreConfigured || disposed)
            return;
        try
        {
            web.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch
        {
            ready = false;
            rendererRecoveryAt = Environment.TickCount64 + 3000;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            ready = false;
            CloseStartupPreview();
            watchdog.Stop();
            watchdog.Dispose();
            fallbackTimer.Stop();
            fallbackTimer.Dispose();
            web.Dispose();
        }
        base.Dispose(disposing);
    }
}
