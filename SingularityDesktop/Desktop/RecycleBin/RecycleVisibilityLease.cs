using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace SingularityDesktop;

// Desktop visibility lease: the real Shell icon stays configured normally everywhere
// else. Only its desktop visibility is changed, and an independent helper restores it.
internal sealed class RecycleVisibilityLease : IDisposable
{
    const string Key =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";
    static string AnchorFile => Path.Combine(Program.DataRoot, "recycle-widget-position.json");
    static string Journal => Path.Combine(Program.DataRoot, "recycle-widget-lease.json");

    sealed record Record(string Token, int Pid, long Start, int? Previous, int X, int Y);

    sealed record Anchor(int X, int Y, int NativeX, int NativeY);

    // A widget may occupy a legal visual position that Explorer cannot represent
    // as an icon-grid origin. Keep both the logical anchor and the observed
    // native slot, so a user move of the ordinary icon is never overridden.
    internal static Point ResolveAnchor(Native.DesktopItem item)
    {
        try
        {
            if (!File.Exists(AnchorFile))
                return item.Position;
            var a = JsonSerializer.Deserialize<Anchor>(File.ReadAllText(AnchorFile));
            if (
                a != null
                && item.Position == new Point(a.NativeX, a.NativeY)
                && Screen.AllScreens.Any(s => s.Bounds.Contains(new Point(a.X, a.Y)))
            )
                return new Point(a.X, a.Y);
            File.Delete(AnchorFile);
        }
        catch { }
        return item.Position;
    }

    static void RememberAnchor(Point desired, Point native)
    {
        try
        {
            File.WriteAllText(
                AnchorFile + ".tmp",
                JsonSerializer.Serialize(new Anchor(desired.X, desired.Y, native.X, native.Y))
            );
            File.Move(AnchorFile + ".tmp", AnchorFile, true);
        }
        catch { }
    }

    readonly Record record;
    readonly EventWaitHandle ready,
        stop;
    Process? guard;
    bool disposed;

    static Record? Read() =>
        File.Exists(Journal) ? JsonSerializer.Deserialize<Record>(File.ReadAllText(Journal)) : null;

    static bool Alive(Record r)
    {
        try
        {
            using var p = Process.GetProcessById(r.Pid);
            return p.StartTime.ToUniversalTime().Ticks == r.Start && !p.HasExited;
        }
        catch
        {
            return false;
        }
    }

    static void Locked(Action work)
    {
        using var m = new Mutex(false, "SingularityDesktop.RecycleVisibilityLease.v1");
        bool entered = false;
        try
        {
            try
            {
                entered = m.WaitOne(5000);
            }
            catch (AbandonedMutexException)
            {
                entered = true;
            }
            if (!entered)
                throw new IOException("Recycle Bin visibility lease busy");
            work();
        }
        finally
        {
            if (entered)
                m.ReleaseMutex();
        }
    }

    static void Restore(Record r)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        if (k.GetValue(Native.RecycleBinId) is int n && n == 1)
        {
            if (r.Previous.HasValue)
                k.SetValue(Native.RecycleBinId, r.Previous.Value, RegistryValueKind.DWord);
            else
                k.DeleteValue(Native.RecycleBinId, false);
        }
        // Restore preference before refreshing, so Explorer can recover even if it is restarting.
        try
        {
            Native.RefreshDesktop();
        }
        catch
        {
            DesktopIntegration.RefreshIcons();
        }
        var pos = new Point(r.X, r.Y);
        Point? observed = null;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                var items = Native.Items();
                var item = items.FirstOrDefault(i => Native.IsRecycleBinKey(i.Path));
                if (item == null)
                {
                    Thread.Sleep(100);
                    continue;
                }
                observed = item.Position;
                if (item.Position == pos || !Native.ManualIcons())
                    break;
                var screen = Screen.AllScreens.FirstOrDefault(s => s.Bounds.Contains(pos));
                if (screen == null)
                    break;
                var spacing = Native.Spacing();
                // Clamp the native icon origin only, not the widget's logical anchor.
                var target = Slots.ClampSlot(screen.WorkingArea, pos, spacing);
                if (!Slots.Free(target, items, item.Path, spacing))
                    break;
                if (item.Position == target)
                    break;
                Native.Position(item.Path, target);
                Thread.Sleep(100);
                var actual = Native.Items().FirstOrDefault(i => Native.IsRecycleBinKey(i.Path));
                if (actual != null)
                {
                    observed = actual.Position;
                    if (actual.Position == target)
                        break;
                }
            }
            catch
            {
                Thread.Sleep(100);
            }
        }
        if (observed.HasValue)
            RememberAnchor(pos, observed.Value);
        else if (Read()?.Token == r.Token)
        {
            File.WriteAllText(
                Journal + ".tmp",
                JsonSerializer.Serialize(r with { Pid = 0, Start = 0 })
            );
            File.Move(Journal + ".tmp", Journal, true);
        }
        if (observed.HasValue && Read()?.Token == r.Token)
            File.Delete(Journal);
    }

    internal static void RestoreStale()
    {
        Locked(() =>
        {
            var r = Read();
            if (r != null && !Alive(r))
                Restore(r);
        });
    }

    internal static void RunGuard(string token)
    {
        Record? r = null;
        Locked(() =>
        {
            var candidate = Read();
            if (candidate?.Token == token)
                r = candidate;
        });
        if (r == null)
            return;
        using var ready = EventWaitHandle.OpenExisting("SingularityDesktop.BinReady." + token);
        using var stop = EventWaitHandle.OpenExisting("SingularityDesktop.BinStop." + token);
        ready.Set();
        while (Alive(r) && !stop.WaitOne(400)) { }
        Locked(() =>
        {
            var latest = Read();
            if (latest?.Token == token)
                Restore(latest);
        });
    }

    internal RecycleVisibilityLease(Native.DesktopItem item, Point? anchor = null)
    {
        if (!Native.IsRecycleBinKey(item.Path))
            throw new InvalidOperationException("Invalid Recycle Bin identity");
        using var self = Process.GetCurrentProcess();
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        var old = k.GetValue(Native.RecycleBinId);
        if (old != null && old is not int)
            throw new IOException("Unexpected desktop icon visibility setting");
        if (old is int n && n != 0)
            throw new InvalidOperationException("Recycle Bin is already hidden by Windows");
        record = new(
            Guid.NewGuid().ToString("N"),
            self.Id,
            self.StartTime.ToUniversalTime().Ticks,
            old as int?,
            (anchor ?? item.Position).X,
            (anchor ?? item.Position).Y
        );
        ready = new EventWaitHandle(
            false,
            EventResetMode.ManualReset,
            "SingularityDesktop.BinReady." + record.Token
        );
        stop = new EventWaitHandle(
            false,
            EventResetMode.ManualReset,
            "SingularityDesktop.BinStop." + record.Token
        );
        try
        {
            Locked(() =>
            {
                if (Read() != null)
                    throw new IOException("Existing Recycle Bin visibility recovery pending");
                File.WriteAllText(Journal + ".tmp", JsonSerializer.Serialize(record));
                File.Move(Journal + ".tmp", Journal, true);
            });
            guard = Process.Start(
                new ProcessStartInfo(
                    Environment.ProcessPath!,
                    "--recycle-widget-guard " + record.Token
                )
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            ) ?? throw new IOException("Could not arm Recycle Bin recovery helper");
            if (!ready.WaitOne(4000))
                throw new IOException("Recycle Bin recovery helper did not respond");
            Locked(() =>
            {
                k.SetValue(Native.RecycleBinId, 1, RegistryValueKind.DWord);
                Native.RefreshDesktop();
                bool confirmed = false;
                for (int i = 0; i < 20; i++)
                {
                    try
                    {
                        if (!Native.Items().Any(x => Native.IsRecycleBinKey(x.Path)))
                        {
                            confirmed = true;
                            break;
                        }
                    }
                    catch (System.Runtime.InteropServices.COMException) { }
                    Thread.Sleep(100);
                }
                if (!confirmed)
                    throw new IOException(
                        "Explorer did not confirm hiding the original desktop icon"
                    );
            });
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal bool OwnsVisibility()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key);
        return !disposed && k?.GetValue(Native.RecycleBinId) is int n && n == 1;
    }

    internal void SetPosition(Point position)
    {
        Locked(() =>
        {
            var r = Read();
            if (r?.Token != record.Token)
                return;
            File.WriteAllText(
                Journal + ".tmp",
                JsonSerializer.Serialize(r with { X = position.X, Y = position.Y })
            );
            File.Move(Journal + ".tmp", Journal, true);
        });
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            Locked(() =>
            {
                var r = Read();
                if (r?.Token == record.Token)
                    Restore(r);
            });
        }
        finally
        {
            stop.Set();
            try
            {
                guard?.WaitForExit(2500);
            }
            catch { }
            guard?.Dispose();
            ready.Dispose();
            stop.Dispose();
        }
    }
}
