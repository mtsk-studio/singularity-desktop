using System.Reflection;
using System.Text.Json;

internal static class Regression
{
    const BindingFlags All =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }

    [STAThread]
    static void Main(string[] args)
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "SingularityNativeRegression-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(root);
        try
        {
            var app = Assembly.Load("SingularityDesktop");
            var config = app.GetType("SingularityDesktop.Config", true)!;
            var program = app.GetType("SingularityDesktop.Program", true)!;
            program.GetProperty("DataRoot", All)!.SetValue(null, root);
            if (args.Contains("--verify-public-download"))
            {
                UpdateChecks.VerifyPublicDownload();
                return;
            }
            if (args.Contains("--desktop-benchmark"))
            {
                DesktopBenchmark.Run(
                    args.Contains("top") ? "top"
                        : args.Contains("edge") ? "edge"
                        : "video",
                    args.Contains("--power-test"),
                    args.Contains("--memory-cycles"),
                    args.Contains("--no-load"),
                    args.Contains("--slow-consumer"),
                    args.Contains("--full-scene")
                );
                return;
            }
            var updateCache = app.GetType("SingularityDesktop.UpdateCache", true)!;
            string CreateCache() =>
                (string)updateCache.GetMethod("Create", All)!.Invoke(null, null)!;
            var old = CreateCache();
            var current = CreateCache();
            var unrelated = Directory
                .CreateDirectory(Path.Combine(root, "Updates", "foreign"))
                .FullName;
            foreach (var dir in new[] { old, current, unrelated })
                File.WriteAllText(Path.Combine(dir, "Singularity-Setup.exe"), "test");
            File.WriteAllText(Path.Combine(old, "keep.txt"), "preserve");
            foreach (var dir in new[] { old, unrelated })
                Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddDays(-2));
            updateCache.GetMethod("Sweep", All)!.Invoke(null, null);
            Require(
                !File.Exists(Path.Combine(old, "Singularity-Setup.exe"))
                    && File.Exists(Path.Combine(old, "keep.txt")),
                "stale update cleanup removes only its installer"
            );
            Require(
                File.Exists(Path.Combine(current, "Singularity-Setup.exe"))
                    && File.Exists(Path.Combine(unrelated, "Singularity-Setup.exe")),
                "recent and unrelated directories survive update cleanup"
            );
            updateCache.GetMethod("Remove", All)!.Invoke(null, new object[] { current });
            Require(!Directory.Exists(current), "failed download directory removed immediately");
            var displayConfig = New();
            Set(displayConfig, "Renderer", "static");
            var scene = new SingularityDesktop.Scene(
                (SingularityDesktop.Config)displayConfig,
                new Size(1920, 1080)
            );
            var parsed = Singularity.NativeGpuVideo.SceneSettings.Parse(scene.StateJson());
            Require(parsed.Static && !parsed.Motion, "static mode freezes the renderer");
            scene.Budget = new(60, true, false);
            Require(
                Singularity.NativeGpuVideo.SceneSettings.Parse(scene.StateJson()).Paused,
                "covered display sends a paused scene"
            );
            scene.Budget = new(15, false, true);
            Require(
                Singularity.NativeGpuVideo.SceneSettings.Parse(scene.StateJson()).BatteryRestricted,
                "battery policy reaches the renderer"
            );
            var primary = Path.Combine(root, "settings.json");
            var backup = primary + ".last-good";
            object New() => Activator.CreateInstance(config, nonPublic: true)!;
            void Set(object o, string key, object value) =>
                config.GetProperty(key, All)!.SetValue(o, value);
            T Get<T>(object o, string key) => (T)config.GetProperty(key, All)!.GetValue(o)!;
            void Save(object o) => config.GetMethod("Save", All)!.Invoke(o, null);
            object Load() => config.GetMethod("Load", All)!.Invoke(null, null)!;
            var c = New();
            Set(c, "Stars", 4321);
            Set(c, "Zoom", 180);
            Set(c, "TopSpeed", 150);
            Set(c, "WindowCloseEnabled", true);
            Set(c, "SoundVolume", 73);
            Save(c);
            var loaded = Load();
            Require(
                Get<int>(loaded, "Stars") == 4321
                    && Get<int>(loaded, "Zoom") == 180
                    && Get<int>(loaded, "TopSpeed") == 150
                    && Get<bool>(loaded, "WindowCloseEnabled")
                    && Get<int>(loaded, "SoundVolume") == 73,
                "ordinary settings survive reload without a preset"
            );
            Set(loaded, "Stars", 6789);
            Save(loaded);
            Require(
                File.ReadAllBytes(primary).SequenceEqual(File.ReadAllBytes(backup)),
                "recovery copy contains the latest committed settings"
            );
            for (int i = 0; i < 2; i++)
            {
                File.WriteAllText(primary, "{broken");
                loaded = Load();
                Require(
                    Get<int>(loaded, "Stars") == 6789,
                    "corrupt primary recovery cycle " + (i + 1)
                );
                Save(loaded);
                using var p = JsonDocument.Parse(File.ReadAllText(primary));
                using var b = JsonDocument.Parse(File.ReadAllText(backup));
                Require(
                    p.RootElement.GetProperty("Stars").GetInt32() == 6789
                        && b.RootElement.GetProperty("Stars").GetInt32() == 6789,
                    "both settings copies valid after repair " + (i + 1)
                );
            }
            File.Delete(primary);
            loaded = Load();
            Require(Get<int>(loaded, "Stars") == 6789, "missing primary recovers latest backup");
            Save(loaded);
            var snapshot = config.GetMethod("Snapshot", All)!.Invoke(loaded, null)!;
            config.GetField("PreviewBaseline", All)!.SetValue(loaded, snapshot);
            Set(loaded, "Stars", 100);
            Save(loaded);
            Require(
                Get<int>(Load(), "Stars") == 6789,
                "unapplied preview does not overwrite normal settings"
            );
            config.GetMethod("CommitPreview", All)!.Invoke(loaded, null);
            Require(Get<int>(Load(), "Stars") == 100, "explicitly applied preview persists");
            var host = app.GetType("SingularityDesktop.StandaloneHost", true)!;
            var due = host.GetMethod("StartupRecoveryDue", All)!;
            bool Due(
                bool configured,
                bool ready,
                bool presentable,
                bool initializing,
                long now,
                long deadline
            ) =>
                (bool)
                    due.Invoke(
                        null,
                        new object[] { configured, ready, presentable, initializing, now, deadline }
                    )!;
            Require(
                Due(true, true, false, false, 15000, 15000),
                "ready but never presentable triggers recovery"
            );
            Require(!Due(true, true, false, false, 14999, 15000), "startup grace is honored");
            Require(
                !Due(true, true, true, false, 16000, 15000),
                "presented wallpaper is not recreated"
            );
            Require(
                !Due(true, false, false, true, 16000, 15000),
                "initialization is not interrupted"
            );
            var mode = app.GetType("SingularityDesktop.DevourMode", true)!;
            var modes = app.GetType("SingularityDesktop.DevourModes", true)!;
            var binding = app.GetType("SingularityDesktop.DevourBinding", true)!;
            var valid = modes.GetMethod("ValidBinding", All)!;
            var shortcut = Activator.CreateInstance(binding, new object[] { 2u, 0x44 })!;
            Require(
                (bool)valid.Invoke(null, new[] { Enum.Parse(mode, "Classic"), shortcut })!,
                "Classic shortcut remains valid"
            );
            Require(
                !(bool)valid.Invoke(null, new[] { Enum.ToObject(mode, 4), shortcut })!,
                "retired Privacy shortcut is rejected"
            );
            var bindingsType = typeof(Dictionary<,>).MakeGenericType(mode, binding);
            var legacy = (System.Collections.IDictionary)Activator.CreateInstance(bindingsType)!;
            legacy.Add(Enum.ToObject(mode, 4), shortcut);
            legacy.Add(Enum.Parse(mode, "Classic"), shortcut);
            var normalized = (System.Collections.IDictionary)
                modes.GetMethod("Normalize", All)!.Invoke(null, new object[] { legacy })!;
            Require(
                normalized.Count == 1 && normalized.Contains(Enum.Parse(mode, "Classic")),
                "legacy Privacy binding is discarded without losing Classic"
            );
            Require(
                app.GetType("SingularityDesktop.PrivacySettingsForm") == null
                    && app.GetType("SingularityDesktop.PrivacyPin") == null,
                "retired Privacy UI and PIN code absent"
            );
            Require(
                (bool)valid.Invoke(null, new[] { Enum.Parse(mode, "Shutdown"), shortcut })!,
                "Shutdown has a separately assignable shortcut"
            );
            var shutdown = app.GetType("SingularityDesktop.ShutdownDevour", true)!;
            var intent = app.GetType("SingularityDesktop.ShutdownIntent", true)!;
            var should = shutdown.GetMethod("ShouldPowerOff", All)!;
            bool Power(string name, bool done, bool isolated = false) =>
                (bool)
                    should.Invoke(null, new object[] { Enum.Parse(intent, name), done, isolated })!;
            Require(!Power("None", true), "Classic never issues power-off");
            Require(
                !Power("ConfirmedPowerOff", false)
                    && !Power("ConfirmedPowerOff", true, true)
                    && Power("ConfirmedPowerOff", true),
                "only confirmed completed non-isolated animation may request shutdown"
            );
            var command = (System.Diagnostics.ProcessStartInfo)
                shutdown.GetMethod("Command", All)!.Invoke(null, null)!;
            Require(
                command.FileName == Path.Combine(Environment.SystemDirectory, "shutdown.exe")
                    && command.ArgumentList.SequenceEqual(new[] { "/s", "/t", "0" }),
                "graceful shutdown command has no force flag or implied force timeout"
            );
            config.GetField("PreviewBaseline", All)!.SetValue(loaded, null);
            Set(loaded, "ShutdownDevourSeconds", 12);
            Save(loaded);
            Require(
                Get<int>(Load(), "ShutdownDevourSeconds") == 12,
                "shutdown preferences persist"
            );
            var help = app.GetType("SingularityDesktop.ContextHelp", true)!;
            var describe = help.GetMethod("Describe", All)!;
            var attach = help.GetMethod("AttachTree", All)!;
            var attached = help.GetMethod("IsAttached", All)!;
            using (var rootControl = new Panel())
            {
                attach.Invoke(null, new object[] { rootControl });
                using var preview = new Button { Text = "Behavior shortcuts" };
                rootControl.Controls.Add(preview);
                Require(
                    (bool)attached.Invoke(null, new object[] { preview })!
                        && ((string)describe.Invoke(null, new object[] { preview })!).Contains(
                            "assigned free shortcut"
                        ),
                    "dynamic shortcut button receives accurate tooltip"
                );
                using var updateButton = new Button
                {
                    Name = "CheckForUpdates",
                    Text = "Up to date",
                };
                rootControl.Controls.Add(updateButton);
                Require(
                    ((string)describe.Invoke(null, new object[] { updateButton })!).Contains(
                        "GitHub"
                    ),
                    "updater retains help after status text changes"
                );
                using var slider = new TrackBar { AccessibleName = "Shutdown absorption duration" };
                rootControl.Controls.Add(slider);
                Require(
                    (bool)attached.Invoke(null, new object[] { slider })!
                        && ((string)describe.Invoke(null, new object[] { slider })!).Contains(
                            "absorption phase"
                        ),
                    "shutdown slider has stable descriptive help"
                );
                using var sw = new CheckBox { Text = "Enable Devour" };
                rootControl.Controls.Add(sw);
                Require(
                    (bool)attached.Invoke(null, new object[] { sw })!
                        && ((string)describe.Invoke(null, new object[] { sw })!).Contains(
                            "Shutdown shortcut"
                        ),
                    "Classic toggle explains independent Shutdown shortcut"
                );
            }
            var storeType = app.GetType("SingularityDesktop.CloseFrameStore", true)!;
            var assetRoot = Path.Combine(
                Directory.GetCurrentDirectory(),
                "SingularityDesktop",
                "WebWallpaper"
            );
            using (
                var store = (IDisposable)
                    Activator.CreateInstance(
                        storeType,
                        All,
                        null,
                        new object[] { Path.Combine(assetRoot, "close-hole-frames.bin") },
                        null
                    )!
            )
            {
                using var atlas = new Bitmap(Path.Combine(assetRoot, "close-hole-atlas.png"));
                var original = atlas.LockBits(
                    new Rectangle(0, 0, atlas.Width, atlas.Height),
                    System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb
                );
                try
                {
                    var getFrame = storeType.GetMethod("Get", All)!;
                    var expected = new byte[656 * 4];
                    var actual = new byte[656 * 4];
                    Bitmap? reused = null;
                    bool equal = true;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 144; i++)
                    {
                        var frame = (Bitmap)getFrame.Invoke(store, new object[] { i })!;
                        if (reused != null && !ReferenceEquals(reused, frame))
                            throw new InvalidOperationException("Frame allocation not reused");
                        reused = frame;
                        var bits = frame.LockBits(
                            new Rectangle(0, 0, 656, 288),
                            System.Drawing.Imaging.ImageLockMode.ReadOnly,
                            System.Drawing.Imaging.PixelFormat.Format32bppPArgb
                        );
                        try
                        {
                            for (int y = 0; y < 288; y++)
                            {
                                System.Runtime.InteropServices.Marshal.Copy(
                                    IntPtr.Add(
                                        original.Scan0,
                                        ((i / 8) * 288 + y) * original.Stride + (i % 8) * 656 * 4
                                    ),
                                    expected,
                                    0,
                                    expected.Length
                                );
                                System.Runtime.InteropServices.Marshal.Copy(
                                    IntPtr.Add(bits.Scan0, y * bits.Stride),
                                    actual,
                                    0,
                                    actual.Length
                                );
                                if (!expected.AsSpan().SequenceEqual(actual))
                                    equal = false;
                            }
                        }
                        finally
                        {
                            frame.UnlockBits(bits);
                        }
                    }
                    Require(
                        equal,
                        "all 144 decoded frames match original premultiplied pixels exactly"
                    );
                    Console.WriteLine(
                        "Frame decode + full pixel comparison mean: "
                            + (clock.Elapsed.TotalMilliseconds / 144).ToString("F2")
                            + " ms"
                    );
                    Require(
                        ReferenceEquals(reused, getFrame.Invoke(store, new object[] { 0 })),
                        "one reusable decoded bitmap across frames"
                    );
                }
                finally
                {
                    atlas.UnlockBits(original);
                }
            }
            var rendererEnv = app.GetType("SingularityDesktop.RendererEnvironment", true)!;
            var keyMethod = rendererEnv.GetMethod("Key", All)!;
            Require(
                (string)keyMethod.Invoke(null, new object[] { "auto" })!
                    != (string)keyMethod.Invoke(null, new object[] { "cpu" })!,
                "incompatible GPU flags retain separate environments"
            );
            var contract = app.GetType("SingularityDesktop.IWallpaperRenderer", true)!;
            Require(
                contract.IsAssignableFrom(host),
                "existing WebView2 host implements renderer-independent lifecycle"
            );
            var wallpaperType = app.GetType("SingularityDesktop.Wallpaper", true)!;
            Require(
                wallpaperType.GetField("host", All)!.FieldType == contract,
                "wallpaper owns renderer abstraction, not browser implementation"
            );
            Require(
                app.GetType("SingularityDesktop.DesktopWallpaperLayer", true)!
                    .GetMethod("Attach", All) != null,
                "desktop layer attach shared by rendering backends"
            );
            var cache = host.GetMethod("PreviewCacheKey", All)!;
            string Key(string d, string s) => (string)cache.Invoke(null, new object[] { d, s })!;
            Require(
                Key("display1", "appearance") == Key("display1", "appearance")
                    && Key("display1", "appearance") != Key("display2", "appearance")
                    && Key("display1", "appearance") != Key("display1", "new appearance"),
                "startup cache keyed to exact display and appearance"
            );
            var early = app.GetType("SingularityDesktop.EarlyWallpaper", true)!;
            var sceneType = app.GetType("Singularity.NativeGpuVideo.SceneSettings", true)!;
            var sceneParse = sceneType.GetMethod("Parse", All)!;
            var earlyKey = early.GetMethod("Key", All)!;
            string EarlyKey(string json, string display = "DISPLAY1", int width = 1920) =>
                (string)
                    earlyKey.Invoke(
                        null,
                        new object[]
                        {
                            display,
                            new Rectangle(0, 0, width, 1080),
                            sceneParse.Invoke(null, new object[] { json })!,
                        }
                    )!;
            Require(
                EarlyKey("{\"stars\":1000,\"renderPaused\":true}")
                    == EarlyKey("{\"stars\":1000,\"renderPaused\":false}"),
                "early native cache ignores transient pause state"
            );
            Require(
                EarlyKey("{\"stars\":1000}") != EarlyKey("{\"stars\":2000}")
                    && EarlyKey("{\"stars\":1000}") != EarlyKey("{\"stars\":1000}", "DISPLAY2")
                    && EarlyKey("{\"stars\":1000}")
                        != EarlyKey("{\"stars\":1000}", "DISPLAY1", 1280),
                "early native cache keyed to appearance and display dimensions"
            );
            var retry = host.GetMethod("LayerRetryDelay", All)!;
            int Delay(int n) => (int)retry.Invoke(null, new object[] { n })!;
            Require(
                Delay(0) == 1500 && Delay(1) == 3000 && Delay(100) == 15000,
                "wallpaper contention retry is bounded"
            );
            var handle = app.GetType("SingularityDesktop.RadiusHandle", true)!;
            var resize = handle.GetMethod("RadiusFromDrag", All)!;
            int Resize(int radius, Point a, Point b, double x, double y) =>
                (int)resize.Invoke(null, new object[] { radius, a, b, x, y })!;
            double diagonal = Math.Sqrt(.5);
            Require(
                Resize(78, new Point(0, 0), new Point(70, 70), diagonal, diagonal) == 177,
                "diagonal outward drag increases radius"
            );
            Require(
                Resize(200, new Point(0, 0), new Point(-70, -70), diagonal, diagonal) == 101,
                "diagonal inward drag decreases radius"
            );
            Require(
                Resize(78, new Point(0, 0), new Point(-1000, -1000), diagonal, diagonal) == 35
                    && Resize(78, new Point(0, 0), new Point(1000, 1000), diagonal, diagonal)
                        == 500,
                "radius handle clamps to supported limits"
            );
            Require(
                Resize(78, new Point(0, 0), new Point(70, -70), diagonal, diagonal) == 78,
                "tangential drag does not alter radius"
            );
            var studio = app.GetType("SingularityDesktop.StudioForm", true)!;
            var profileType = app.GetType("SingularityDesktop.WallpaperProfile", true)!;
            var profile = Activator.CreateInstance(profileType, true)!;
            void PSet(string k, object v) => profileType.GetProperty(k, All)!.SetValue(profile, v);
            T PGet<T>(object p, string k) => (T)profileType.GetProperty(k, All)!.GetValue(p)!;
            var applyPreset = studio.GetMethod("BuiltIn", All)!;
            foreach (var key in new[] { "gold", "ice", "cosmic", "crimson", "obsidian" })
            {
                var preview = Activator.CreateInstance(profileType, true)!;
                applyPreset.Invoke(null, new object[] { preview, "eht" });
                applyPreset.Invoke(null, new object[] { preview, key });
                Require(
                    PGet<int>(preview, "Stars") > 0
                        && PGet<int>(preview, "StarBrightness") > 0
                        && (
                            key is not ("ice" or "cosmic" or "crimson")
                            || PGet<bool>(preview, "RealisticSpace")
                        ),
                    "restore preset environment after Event Horizon: " + key
                );
            }
            PSet("Renderer", "procedural");
            PSet("Quality", "8k");
            PSet("GpuAdapter", "cpu");
            PSet("Fps", 30);
            PSet("Zoom", 220);
            PSet("Stars", 9000);
            PSet("TopSpeed", 175);
            PSet("Enabled", true);
            PSet("CaptureEnabled", true);
            PSet("SoundVolume", 42);
            var other = app.GetType("SingularityDesktop.ViewAppearance", true)!;
            var otherView = Activator.CreateInstance(other, true)!;
            other.GetProperty("Stars", All)!.SetValue(otherView, 8000);
            PSet("OtherViewAppearance", otherView);
            var presetType = app.GetType("SingularityDesktop.PersonalPresets", true)!;
            for (int slot = 1; slot <= 3; slot++)
                presetType
                    .GetMethod("Save", All)!
                    .Invoke(null, new object[] { slot, "Test preset " + slot, profile });
            var presetFiles = Directory.GetFiles(Path.Combine(root, "Presets")).Order().ToArray();
            var presetBytes = presetFiles.Select(File.ReadAllBytes).ToArray();
            var resetMethod = studio.GetMethod("ResetProfile", All)!;
            var reset = resetMethod.Invoke(null, new object[] { profile, true })!;
            Require(
                PGet<string>(reset, "Renderer") == "video"
                    && PGet<string>(reset, "Quality") == "1080p"
                    && PGet<string>(reset, "GpuAdapter") == "auto"
                    && PGet<int>(reset, "Fps") == 0,
                "Studio reset restores lightweight video, adapter, quality and frame limit"
            );
            Require(
                PGet<int>(reset, "Zoom") == 100
                    && PGet<int>(reset, "Stars") == 260
                    && PGet<int>(reset, "TopSpeed") == 100
                    && (int)
                        other
                            .GetProperty("Stars", All)!
                            .GetValue(PGet<object>(reset, "OtherViewAppearance"))! == 260,
                "Studio reset restores both views and motion"
            );
            Require(
                PGet<bool>(reset, "CaptureEnabled") && PGet<int>(reset, "SoundVolume") == 42,
                "Studio reset preserves primary permission and sidebar audio"
            );
            var secondaryReset = resetMethod.Invoke(null, new object[] { profile, false })!;
            Require(
                !PGet<bool>(secondaryReset, "Enabled")
                    && !PGet<bool>(secondaryReset, "CaptureEnabled"),
                "Studio reset disables secondary wallpaper and capture"
            );
            Require(
                presetFiles
                    .Select((f, i) => File.ReadAllBytes(f).SequenceEqual(presetBytes[i]))
                    .All(x => x),
                "Studio reset leaves all three personal preset files byte-identical"
            );
            var recovery = app.GetType("SingularityDesktop.GpuRecovery", true)!;
            var lower = recovery.GetMethod("LowerQuality", All)!;
            string? Lower(string q) => (string?)lower.Invoke(null, new object[] { q });
            Require(
                Lower("16k") == "8k"
                    && Lower("8k") == "4k"
                    && Lower("4k") == "1440p"
                    && Lower("1440p") == "1080p"
                    && Lower("1080p") == "720p"
                    && Lower("720p") == null,
                "GPU recovery descends all quality tiers"
            );
            var slow = app.GetType("SingularityDesktop.NativeWallpaperHost", true)!
                .GetMethod("SlowFrame", All)!;
            Require(
                !(bool)slow.Invoke(null, new object[] { .016, 60 })!
                    && (bool)slow.Invoke(null, new object[] { .45, 60 })!,
                "GPU adaptive policy distinguishes fast and slow completed frames"
            );
            var device = System.Windows.Forms.Screen.PrimaryScreen!.DeviceName;
            var marker = recovery.GetMethod("Set", All)!;
            var restore = recovery.GetMethod("Restore", All)!;
            var recoverCfg = New();
            Set(recoverCfg, "Renderer", "procedural");
            Set(recoverCfg, "Quality", "8k");
            Save(recoverCfg);
            marker.Invoke(null, new object[] { device, "procedural", "8k" });
            restore.Invoke(null, new[] { recoverCfg });
            Require(
                Get<string>(recoverCfg, "Renderer") == "procedural"
                    && Get<string>(recoverCfg, "Quality") == "4k",
                "unclean 8K session recovers to 4K, not Video"
            );
            marker.Invoke(null, new object[] { device, "procedural", "16k" });
            restore.Invoke(null, new[] { recoverCfg });
            Require(
                Get<string>(recoverCfg, "Quality") == "4k",
                "failed unapplied preview does not overwrite committed quality"
            );
            Set(recoverCfg, "Quality", "720p");
            marker.Invoke(null, new object[] { device, "procedural", "720p" });
            restore.Invoke(null, new[] { recoverCfg });
            Require(
                Get<string>(recoverCfg, "Renderer") == "video"
                    && Get<string>(recoverCfg, "Quality") == "1080p",
                "lowest failed GPU tier falls back to lightweight video"
            );
            var formType = app.GetType("SingularityDesktop.MainForm", true)!;
            using (
                var form = (Form)
                    Activator.CreateInstance(
                        formType,
                        All,
                        null,
                        new object[] { false, true, New() },
                        null
                    )!
            )
            {
                Require(
                    !form.Visible && form.Controls.Count > 0,
                    "settings sidebar constructs offscreen without activating desktop effects"
                );
                formType
                    .GetMethod("FinishClosing", All)!
                    .Invoke(form, new object[] { CloseReason.UserClosing });
            }
            LifecycleChecks.Run(root, Require);
            UpdateChecks.Run(root, Require);
            var update = app.GetType("SingularityDesktop.UpdateController", true)!;
            var parse = update.GetMethod("ParseRelease", All)!;
            var checksum = update.GetMethod("ParseChecksum", All)!;
            var v = new Version(1, 0, 0);
            string Payload(
                string tag,
                bool pre = false,
                string host = "github.com",
                bool missing = false
            )
            {
                object Asset(string name, long size) =>
                    new
                    {
                        name,
                        size,
                        browser_download_url = "https://"
                            + host
                            + "/mtsk-studio/singularity-desktop/releases/download/"
                            + tag
                            + "/"
                            + name,
                        digest = "sha256:" + new string('a', 64),
                    };
                return JsonSerializer.Serialize(
                    new
                    {
                        tag_name = tag,
                        draft = false,
                        prerelease = pre,
                        assets = missing
                            ? new[] { Asset("Singularity-Setup.exe", 256) }
                            : new[]
                            {
                                Asset("Singularity-Setup.exe", 256),
                                Asset("SHA256SUMS.txt", 89),
                            },
                    }
                );
            }
            object? Parse(string json) => parse.Invoke(null, new object[] { json, v });
            void Reject(Action action, string label)
            {
                try
                {
                    action();
                    throw new InvalidOperationException("Expected rejection: " + label);
                }
                catch (TargetInvocationException ex)
                    when (ex.InnerException is InvalidDataException)
                {
                    Require(true, label);
                }
            }
            Require(Parse(Payload("v1.0.0")) == null, "same release is up to date");
            Require(Parse(Payload("v0.9.9")) == null, "older release is ignored");
            Require(
                Parse(Payload("v1.1")) != null && Parse(Payload("v1.0.1")) != null,
                "newer numeric release is available"
            );
            Require(Parse(Payload("v1.1.0", true)) == null, "prerelease is ignored");
            Reject(
                () => Parse(Payload("v1.1.0", host: "example.com")),
                "external installer URL rejected"
            );
            Reject(
                () => Parse(Payload("v1.1.0", missing: true)),
                "release without checksum rejected"
            );
            var digest = new string('A', 64);
            Require(
                (string)
                    checksum.Invoke(null, new object[] { digest + "  Singularity-Setup.exe\r\n" })!
                    == digest,
                "official installer checksum parsed"
            );
            Reject(
                () => checksum.Invoke(null, new object[] { "invalid" }),
                "malformed checksum rejected"
            );
            Reject(
                () =>
                    checksum.Invoke(
                        null,
                        new object[]
                        {
                            digest
                                + "  Singularity-Setup.exe\n"
                                + digest
                                + "  Singularity-Setup.exe\n",
                        }
                    ),
                "ambiguous checksum rejected"
            );
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
