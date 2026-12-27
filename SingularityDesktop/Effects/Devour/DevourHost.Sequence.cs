using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace SingularityDesktop;

internal sealed partial class DevourHost
{
    async Task BeginShutdownFinalAsync(int generation)
    {
        await Task.Delay(650);
        if (disposed || generation != captureGeneration || phase != "shutdown-final")
            return;
        try
        {
            nativeAudio?.SetPhase("rebirth", sessionSpeed, sessionBlast);
            Send(new { type = "shutdown-final" });
        }
        catch (Exception ex)
        {
            End("Shutdown animation failed: " + ex.Message);
        }
    }

    public bool Begin(
        Config cfg,
        Func<bool, Task>? setHoleHidden = null,
        Rectangle? display = null,
        int? animationSpeed = null,
        int? blast = null,
        Func<Task<string?>>? takeRocks = null,
        Func<string?, Task>? restoreRocks = null,
        Func<Task>? unpin = null,
        Func<Task<string?>>? takeDisc = null,
        Func<Task<string?>>? takeMatter = null,
        ShutdownIntent intent = ShutdownIntent.None,
        int shutdownDuration = 8,
        Action? onShutdown = null
    )
    {
        if (!Ready || Busy || !testMode && windowsLocked)
            return false;
        if (native == null)
            RendererEnvironment.Memory(web.CoreWebView2, false);
        shutdownIntent = intent;
        shutdownSeconds = ShutdownDevour.Duration(shutdownDuration);
        shutdownCompleted = onShutdown;
        DismissRockDepth();
        frontRocks = null;
        unpinRocks = unpin;
        rockWindows = [];
        suppressRocks = false;
        sessionSpeed = Config.NormalizeDevourSpeed(animationSpeed ?? cfg.DevourSpeed);
        sessionBlast = (blast ?? cfg.DevourBlast) == 2 ? 2 : 1;
        restorePending = false;
        returnedRocks = null;
        returnRocks = restoreRocks;
        finishingRocks = false;
        priorForeground = Native.GetForegroundWindow();
        var style = cfg.Style;
        var speed = cfg.PlaybackSpeed;
        var size = cfg.Size;
        var rotation = cfg.Rotation;
        var vibration = cfg.Vibration;
        var soundEnabled = cfg.SoundEnabled;
        var soundVolume = cfg.SoundVolume;
        currentSoundEnabled = soundEnabled;
        currentSoundVolume = soundVolume;
        nativeAudio?.Configure(soundEnabled, soundVolume);
        nativeAudioRun = nativeAudio?.Ready == true;
        originalScreen = display ?? Screen.PrimaryScreen!.Bounds;
        phase = "preparing";
        deadline = clock.Elapsed.TotalSeconds + 12;
        int generation = ++captureGeneration;
        if (!testMode)
        {
            try
            {
                muteLease = new DevourMuteLease();
            }
            catch (Exception ex)
            {
                End("Devour could not safely mute background audio: " + ex.Message);
                return false;
            }
        }
        report("Devour preparing.");
        changed();
        _ = PrepareAsync(
            generation,
            style,
            size,
            rotation,
            vibration,
            soundEnabled,
            soundVolume,
            speed,
            setHoleHidden,
            cfg.Palette,
            cfg.Temperature,
            cfg.Brightness,
            cfg.Glow,
            cfg.Contrast,
            cfg.Saturation,
            cfg.HueShift,
            cfg.DiscSpan,
            takeRocks,
            takeDisc,
            takeMatter
        );
        return true;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmFlush();

    async Task PrepareAsync(
        int generation,
        string style,
        double size,
        int rotation,
        bool vibration,
        bool soundEnabled,
        int soundVolume,
        int speed,
        Func<bool, Task>? setHoleHidden,
        string palette,
        int temperature,
        int brightness,
        int glow,
        int contrast,
        int saturation,
        int hueShift,
        int discSpan,
        Func<Task<string?>>? takeRocks,
        Func<Task<string?>>? takeDisc,
        Func<Task<string?>>? takeMatter
    )
    {
        try
        {
            if (generation != captureGeneration || phase != "preparing")
                return;
            if (native != null && soundEnabled && !testMode && !nativeAudioRun)
            {
                for (int attempt = 0; attempt < 30 && nativeAudio?.Ready != true; attempt++)
                {
                    await Task.Delay(100);
                    if (generation != captureGeneration || phase != "preparing")
                        return;
                }
                nativeAudioRun = nativeAudio?.Ready == true;
                if (!nativeAudioRun)
                    throw new IOException("Native audio device unavailable");
            }
            JsonElement? rockState = null,
                discState = null;
            var b = originalScreen;
            using var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppRgb);
            if (testMode)
            {
                using var g = Graphics.FromImage(bmp);
                g.Clear(Color.Black);
                using var brush = new SolidBrush(Color.SteelBlue);
                g.FillRectangle(brush, 40, 40, 300, 420);
                g.FillRectangle(brush, 0, b.Height - 45, b.Width, 45);
            }
            else
            {
                if (setHoleHidden == null)
                    throw new InvalidOperationException("Clean wallpaper capture is unavailable.");
                if (takeDisc != null)
                {
                    var raw = await takeDisc();
                    if (generation != captureGeneration)
                        return;
                    if (raw != null)
                    {
                        using var doc = JsonDocument.Parse(raw);
                        discState = doc.RootElement.Clone();
                    }
                }

                rockWindows = RockWindowCoverage.Snapshot(b);
                suppressRocks =
                    RockWindowCoverage.Full(b, rockWindows) || PerformancePolicy.IsFullscreen(b);
                if (takeRocks != null && !suppressRocks)
                {
                    var raw = await takeRocks();
                    if (generation != captureGeneration)
                        return;
                    if (raw != null)
                    {
                        using var doc = JsonDocument.Parse(raw);
                        rockState = doc.RootElement.Clone();
                    }
                }
                // Never hide the live black hole to capture. Compose the clean wallpaper offscreen,
                // preserving real application windows, desktop icons and the taskbar from the screenshot.
                var clean =
                    suppressRocks ? null
                    : takeMatter != null ? await takeMatter()
                    : null;
                if (generation != captureGeneration)
                    return;
                if (!suppressRocks && string.IsNullOrEmpty(clean))
                    throw new InvalidOperationException(
                        "Clean offscreen wallpaper capture is unavailable."
                    );
                CaptureDesktop(bmp, b);
                if (clean != null)
                {
                    using var input = new MemoryStream(Convert.FromBase64String(clean[22..]));
                    using var background = Image.FromStream(input);
                    using var g = Graphics.FromImage(bmp);
                    var work = Screen.AllScreens.FirstOrDefault(s => s.Bounds == b)?.WorkingArea
                        ?? b;
                    work.Offset(-b.X, -b.Y);
                    using var visible = new Region(work);
                    foreach (var w in rockWindows)
                    {
                        var bounds = w.Bounds;
                        bounds.Inflate(8, 8);
                        bounds.Offset(-b.X, -b.Y);
                        visible.Exclude(bounds);
                    }
                    foreach (var icon in Native.Items(includeBounds: true))
                    {
                        var bounds = icon.Bounds;
                        if (bounds.IsEmpty)
                            bounds = new Rectangle(icon.Position, new Size(90, 90));
                        bounds.Inflate(6, 6);
                        bounds.Offset(-b.X, -b.Y);
                        visible.Exclude(bounds);
                    }
                    g.SetClip(visible, System.Drawing.Drawing2D.CombineMode.Replace);
                    g.DrawImage(background, new Rectangle(Point.Empty, b.Size));
                }
            }
            if (generation != captureGeneration || phase != "preparing")
                return;
            var packet = new
            {
                type = "prepare",
                practical = false,
                shutdown = shutdownIntent != ShutdownIntent.None,
                shutdownMs = shutdownSeconds * 1000,
                width = b.Width,
                height = b.Height,
                style,
                size,
                rotation,
                vibration,
                palette,
                temperature,
                brightness,
                glow,
                contrast,
                saturation,
                hueShift,
                discSpan,
                playbackSpeed = speed,
                devourSpeed = sessionSpeed,
                devourBlast = sessionBlast,
                soundEnabled = soundEnabled && !testMode,
                nativeAudio = nativeAudioRun,
                soundVolume,
                foregroundCoversCenter = !testMode && CoversCenter(priorForeground, b),
                foregroundHasLargeWindow = !testMode && LargeForegroundWindow(priorForeground, b),
                cleanMatter = true,
                disc = discState,
                rocks = rockState,
                suppressRocks,
                rockWindows = RockWindowCoverage.Local(b, rockWindows),
            };
            if (native != null)
                native.Prepare(JsonSerializer.SerializeToElement(packet), bmp);
            else
            {
                using var ms = new MemoryStream();
                bmp.Save(ms, ImageFormat.Png);
                var node = JsonNode.Parse(JsonSerializer.Serialize(packet))!.AsObject();
                node["image"] = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                Send(node);
            }
            report(
                "Devour offscreen clean matter captured (live black-hole visibility unchanged). Audio backend: "
                    + (
                        nativeAudioRun ? "native stereo"
                        : testMode || !soundEnabled ? "disabled (test or setting)"
                        : "Web Audio fallback"
                    )
            );
        }
        catch (Exception ex)
        {
            if (generation == captureGeneration)
            {
                End("Devour capture failed: " + ex.Message);
                if (native != null)
                {
                    disableNative = true;
                    RecreateRenderer();
                }
            }
        }
    }

    internal void AuditPowerSignal(string signal)
    {
        if (!testMode)
            throw new InvalidOperationException("Only isolated test host may inject events.");
        if (signal == "lock")
        {
            windowsLocked = true;
            if (Busy)
                End("Devour ended when Windows locked.");
        }
        else if (signal == "unlock")
            windowsLocked = false;
        else if (signal == "suspend" && Busy)
            End("Devour ended for Windows suspend.");
    }

    protected override void WndProc(ref Message m)
    {
        if (testMode)
        {
            base.WndProc(ref m);
            return;
        }
        if (m.Msg == 0x02B1)
        {
            int evt = m.WParam.ToInt32();
            if (evt == 7)
            {
                windowsLocked = true;
                priorForeground = IntPtr.Zero;
                if (Busy)
                    End("Devour ended when Windows locked.");
            }
            else if (evt == 8)
                windowsLocked = false;
        }
        else if (m.Msg == 0x0218)
        {
            int evt = m.WParam.ToInt32();
            if (evt == 4 && Busy)
                End("Devour ended for Windows suspend.");
            else if (
                evt == 0x8013
                && m.LParam != IntPtr.Zero
                && Marshal.PtrToStructure<Guid>(m.LParam) == DevourModes.ConsoleDisplayState
                && Marshal.ReadInt32(m.LParam, 16) >= 4
            )
            {
                int consoleDisplayState = Marshal.ReadInt32(m.LParam, 20);
                if (consoleDisplayState == 0 && Busy)
                    End("Devour ended when Windows turned the display off.");
            }
        }
        base.WndProc(ref m);
    }
}
