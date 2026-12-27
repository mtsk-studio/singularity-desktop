using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

// A separate process owns temporary per-session mutes and releases them even if
// the wallpaper process exits unexpectedly. No master volume or transport controls.
internal sealed class DevourMuteLease : IDisposable
{
    record Entry(string Endpoint, string Instance);

    record Journal(string Token, int Owner, long Start, List<Entry> Entries, uint? OnlyPid = null);

    static string FilePath => Path.Combine(Program.DataRoot, "devour-mute-lease.json");
    static readonly Guid Context = new("189ba02a-72f3-4d47-9dc9-ea24dc938831");
    readonly string token = Guid.NewGuid().ToString("N");
    readonly EventWaitHandle ready,
        stop;
    Process? helper;
    bool disposed;

    static void Log(string msg)
    {
        try
        {
            File.AppendAllText(
                Path.Combine(Program.DataRoot, "activity.log"),
                DateTime.Now.ToString("HH:mm:ss") + " " + msg + Environment.NewLine
            );
        }
        catch { }
    }

    static Journal? Read() =>
        File.Exists(FilePath)
            ? JsonSerializer.Deserialize<Journal>(File.ReadAllText(FilePath))
            : null;

    static void Save(Journal j)
    {
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(j));
        File.Move(FilePath + ".tmp", FilePath, true);
    }

    static bool Alive(Journal j)
    {
        try
        {
            using var p = Process.GetProcessById(j.Owner);
            return !p.HasExited && p.StartTime.ToUniversalTime().Ticks == j.Start;
        }
        catch
        {
            return false;
        }
    }

    internal DevourMuteLease(uint? onlyPid = null)
    {
        ready = new(false, EventResetMode.ManualReset, "Singularity.DevourMute.Ready." + token);
        stop = new(false, EventResetMode.ManualReset, "Singularity.DevourMute.Stop." + token);
        try
        {
            RestoreStale();
            if (Read() != null)
                throw new IOException("An audio mute recovery is pending.");
            using var self = Process.GetCurrentProcess();
            Save(new(token, self.Id, self.StartTime.ToUniversalTime().Ticks, new(), onlyPid));
            helper = Process.Start(
                new ProcessStartInfo(Environment.ProcessPath!, "--devour-mute-guard " + token)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            ) ?? throw new IOException("Audio recovery helper unavailable");
            if (!ready.WaitOne(2500) || helper.HasExited)
                throw new IOException("Audio mute helper could not start.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal bool Healthy => !disposed && helper?.HasExited == false;

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            stop.Set();
            if (helper != null && !helper.WaitForExit(1500))
            {
                Log("Devour mute helper still releasing audio.");
                return;
            }
            var j = Read();
            if (j?.Token == token)
                Restore(j);
        }
        catch (Exception ex)
        {
            Log("Devour audio recovery pending: " + ex.Message);
        }
        finally
        {
            helper?.Dispose();
            ready.Dispose();
            stop.Dispose();
        }
    }

    internal static void RestoreStale()
    {
        var j = Read();
        if (j != null && !Alive(j))
            Restore(j);
    }

    static void Restore(Journal j)
    {
        var entries = j.Entries.ToHashSet();
        var ctx = Context;
        var failed = new HashSet<Entry>();
        var complete = Visit(
            (endpoint, instance, pid, volume) =>
            {
                var e = new Entry(endpoint, instance);
                if (!entries.Contains(e))
                    return;
                try
                {
                    volume.GetMute(out bool muted);
                    if (muted)
                        volume.SetMute(false, ref ctx);
                    entries.Remove(e);
                }
                catch (COMException)
                {
                    failed.Add(e);
                }
            }
        );
        // Only a fully enumerated endpoint proves that an absent session has expired.
        // Keep unresolved exact IDs for disconnected endpoints or failed COM calls.
        entries.RemoveWhere(e => complete.Contains(e.Endpoint) && !failed.Contains(e));
        if (Read()?.Token == j.Token)
        {
            if (entries.Count > 0)
                Save(j with { Entries = entries.ToList() });
            else
                File.Delete(FilePath);
        }
        Log(
            entries.Count > 0
                ? "Devour background audio recovery pending."
                : "Devour background audio restored."
        );
    }

    internal static void RunGuard(string token)
    {
        var thread = new Thread(() => Guard(token));
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
    }

    static void Guard(string token)
    {
        var j = Read();
        if (j?.Token != token)
            return;
        using var ready = EventWaitHandle.OpenExisting("Singularity.DevourMute.Ready." + token);
        using var stop = EventWaitHandle.OpenExisting("Singularity.DevourMute.Stop." + token);
        try
        {
            bool first = true;
            while (Alive(j) && !stop.WaitOne(0))
            {
                var own = Descendants((uint)j.Owner);
                var ctx = Context;
                Visit(
                    (endpoint, instance, pid, volume) =>
                    {
                        if (j.OnlyPid.HasValue ? pid != j.OnlyPid.Value : own.Contains(pid))
                            return;
                        volume.GetMute(out bool muted);
                        if (muted)
                            return;
                        var e = new Entry(endpoint, instance);
                        if (!j.Entries.Contains(e))
                        {
                            j.Entries.Add(e);
                            Save(j);
                        }
                        volume.SetMute(true, ref ctx);
                    }
                );
                if (first)
                {
                    first = false;
                    ready.Set();
                    Log("Devour background audio muted (session-level).");
                }
                if (stop.WaitOne(75))
                    break;
            }
        }
        catch (Exception ex)
        {
            Log("Devour mute guard: " + ex.Message);
        }
        finally
        {
            try
            {
                Restore(j);
            }
            catch (Exception ex)
            {
                Log("Devour audio recovery pending: " + ex.Message);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcEntry
    {
        public uint Size,
            Usage,
            Pid;
        public UIntPtr Heap;
        public uint Module,
            Threads,
            Parent;
        public int Priority;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Exe;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool Process32FirstW(IntPtr snap, ref ProcEntry e);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool Process32NextW(IntPtr snap, ref ProcEntry e);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    static HashSet<uint> Descendants(uint owner)
    {
        var own = new HashSet<uint> { owner, (uint)Environment.ProcessId };
        var rows = new List<(uint pid, uint parent)>();
        var snap = CreateToolhelp32Snapshot(2, 0);
        if (snap == new IntPtr(-1))
            throw new IOException("Could not identify our audio processes");
        try
        {
            var e = new ProcEntry { Size = (uint)Marshal.SizeOf<ProcEntry>(), Exe = "" };
            if (Process32FirstW(snap, ref e))
                do
                {
                    rows.Add((e.Pid, e.Parent));
                } while (Process32NextW(snap, ref e));
        }
        finally
        {
            CloseHandle(snap);
        }
        bool changed;
        do
        {
            changed = false;
            foreach (var (pid, parent) in rows)
                if (own.Contains(parent))
                    changed |= own.Add(pid);
        } while (changed);
        return own;
    }

    static void Release(object? obj)
    {
        if (obj != null && Marshal.IsComObject(obj))
            Marshal.ReleaseComObject(obj);
    }

    static HashSet<string> Visit(Action<string, string, uint, ISimpleAudioVolume> visit)
    {
        var en = (IMMDeviceEnumerator)
            Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))!
            )!;
        IMMDeviceCollection? devices = null;
        var complete = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            en.EnumAudioEndpoints(0, 1, out devices);
            devices.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                IMMDevice? dev = null;
                object? mgr = null;
                IAudioSessionEnumerator? sessions = null;
                try
                {
                    devices.Item(i, out dev);
                    dev.GetId(out string endpoint);
                    Guid iid = typeof(IAudioSessionManager2).GUID;
                    dev.Activate(ref iid, 23, IntPtr.Zero, out mgr);
                    ((IAudioSessionManager2)mgr).GetSessionEnumerator(out sessions);
                    sessions.GetCount(out int n);
                    bool allVisited = true;
                    for (int k = 0; k < n; k++)
                    {
                        object? raw = null;
                        try
                        {
                            sessions.GetSession(k, out raw);
                            var control = (IAudioSessionControl2)raw;
                            control.GetState(out int state);
                            if (state == 2)
                                continue;
                            control.GetProcessId(out uint pid);
                            control.GetSessionInstanceIdentifier(out string id);
                            visit(endpoint, id, pid, (ISimpleAudioVolume)control);
                        }
                        catch (COMException ex)
                        {
                            allVisited = false;
                            Log("Devour session unavailable: " + ex.HResult.ToString("X"));
                        }
                        finally
                        {
                            Release(raw);
                        }
                    }
                    if (allVisited)
                        complete.Add(endpoint);
                }
                catch (COMException ex)
                {
                    Log("Devour endpoint unavailable: " + ex.HResult.ToString("X"));
                }
                finally
                {
                    Release(sessions);
                    Release(mgr);
                    Release(dev);
                }
            }
        }
        finally
        {
            Release(devices);
            Release(en);
        }
        return complete;
    }

    internal static bool? InspectMute(uint pid, bool? change = null)
    {
        bool? result = null;
        var ctx = Context;
        Visit(
            (endpoint, instance, id, volume) =>
            {
                if (id != pid)
                    return;
                if (change.HasValue)
                    volume.SetMute(change.Value, ref ctx);
                volume.GetMute(out bool muted);
                result = result.HasValue ? result.Value && muted : muted;
            }
        );
        return result;
    }

    [
        ComImport,
        Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice dev);
    }

    [
        ComImport,
        Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint i, out IMMDevice device);
    }

    [
        ComImport,
        Guid("D666063F-1587-4E43-81F1-B948E807363F"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IMMDevice
    {
        void Activate(
            ref Guid iid,
            uint cls,
            IntPtr param,
            [MarshalAs(UnmanagedType.IUnknown)] out object result
        );
        void OpenPropertyStore(uint access, out IntPtr props);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [
        ComImport,
        Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IAudioSessionManager2
    {
        void GetAudioSessionControl(ref Guid id, uint flags, out IntPtr ctl);
        void GetSimpleAudioVolume(ref Guid id, uint flags, out IntPtr vol);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [
        ComImport,
        Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object control);
    }

    [
        ComImport,
        Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        void GetGroupingParam(out Guid id);
        void SetGroupingParam(ref Guid id, ref Guid ctx);
        void RegisterAudioSessionNotification(IntPtr p);
        void UnregisterAudioSessionNotification(IntPtr p);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);

        [PreserveSig]
        int IsSystemSoundsSession();
        void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [
        ComImport,
        Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),
        InterfaceType(ComInterfaceType.InterfaceIsIUnknown)
    ]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float volume, ref Guid context);
        void GetMasterVolume(out float volume);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
