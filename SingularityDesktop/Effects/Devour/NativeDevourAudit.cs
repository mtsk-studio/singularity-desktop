using System.Diagnostics;

namespace SingularityDesktop;

// Synthetic desktop capture, no mute lease, no real power-off, no settings changes.
internal static class NativeDevourAudit
{
    internal static int Run(string output)
    {
        var lines = new List<string>();
        int result = 1;
        int stage = 0;
        bool completionCalled = false;
        var watch = Stopwatch.StartNew();
        using var host = new DevourHost(
            s =>
            {
                lines.Add(s);
                File.AppendAllText(output, s + Environment.NewLine);
            },
            () => { },
            true
        );
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        var cfg = new Config { DevourSpeed = 200, SoundEnabled = false };
        timer.Tick += (s, e) =>
        {
            try
            {
                if (watch.Elapsed.TotalSeconds > 65)
                    throw new TimeoutException(
                        "Native cinematic audit stage " + stage + " phase " + host.Phase
                    );
                if (stage == 0 && host.Ready)
                {
                    if (!host.Begin(cfg, animationSpeed: 200))
                        throw new InvalidOperationException("Classic begin");
                    stage = 1;
                }
                else if (stage == 1 && host.Phase == "void")
                {
                    host.Restore();
                    stage = 2;
                }
                else if (stage == 2 && !host.Busy)
                {
                    if (!lines.Contains("Devour restored."))
                        throw new InvalidOperationException("Classic did not restore");
                    if (
                        !host.Begin(
                            cfg,
                            intent: ShutdownIntent.ConfirmedPowerOff,
                            shutdownDuration: 4,
                            onShutdown: () => completionCalled = true
                        )
                    )
                        throw new InvalidOperationException("Shutdown begin");
                    stage = 3;
                }
                else if (stage == 3 && !host.Busy)
                {
                    if (
                        completionCalled
                        || !lines.Contains("Shutdown Devour animation completed.")
                        || lines.Count(x => x.Contains("prepared:Direct3D 11 native")) != 2
                    )
                        throw new InvalidOperationException(
                            "Shutdown completion or backend verification"
                        );
                    File.AppendAllText(
                        output,
                        "PASS: native Classic absorption, void, restore and isolated Shutdown blackout; no power command."
                            + Environment.NewLine
                    );
                    result = 0;
                    timer.Stop();
                    Application.ExitThread();
                }
            }
            catch (Exception ex)
            {
                File.AppendAllText(output, "FAIL: " + ex + Environment.NewLine);
                timer.Stop();
                Application.ExitThread();
            }
        };
        _ = host.InitializeAsync();
        timer.Start();
        Application.Run();
        return result;
    }
}
