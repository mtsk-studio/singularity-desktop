using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal sealed record GraphicsAdapter(
    string Name,
    uint Vendor,
    uint Device,
    uint Subsystem,
    uint Low,
    int High,
    ulong Memory,
    int Index
)
{
    public string Key => $"{Vendor:x4}:{Device:x4}:{Subsystem:x8}:{Index}";
    public string Luid => $"0x{unchecked((uint)High):x8}_0x{Low:x8}";
    public string Arguments => $"--use-angle=d3d11 --use-adapter-luid={High},{Low}";
    public string Label => $"{Name} ({Memory / 1073741824.0:0.#} GB dedicated)";

    public bool Matches(string name) =>
        name.Contains($"0x{Device:X8}", StringComparison.OrdinalIgnoreCase)
        || name.Contains(Name, StringComparison.OrdinalIgnoreCase);
}

internal static class GraphicsAdapters
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Desc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Name;
        public uint Vendor,
            Device,
            Subsystem,
            Revision;
        public UIntPtr Dedicated,
            Video,
            Shared;
        public uint Low;
        public int High;
        public uint Flags;
    }

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int EnumAdapter(IntPtr self, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDesc(IntPtr self, out Desc desc);

    static T Slot<T>(IntPtr p, int n)
        where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(
            Marshal.ReadIntPtr(Marshal.ReadIntPtr(p), n * IntPtr.Size)
        );

    internal static GraphicsAdapter[] Enumerate()
    {
        var list = new List<GraphicsAdapter>();
        IntPtr f = IntPtr.Zero;
        try
        {
            var id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            if (CreateDXGIFactory1(ref id, out f) < 0)
                return [];
            for (uint i = 0; i < 32; i++)
            {
                if (Slot<EnumAdapter>(f, 12)(f, i, out var a) < 0)
                    break;
                try
                {
                    if (Slot<GetDesc>(a, 10)(a, out var d) >= 0 && (d.Flags & 2) == 0)
                        list.Add(
                            new(
                                d.Name,
                                d.Vendor,
                                d.Device,
                                d.Subsystem,
                                d.Low,
                                d.High,
                                d.Dedicated.ToUInt64(),
                                (int)i
                            )
                        );
                }
                finally
                {
                    Marshal.Release(a);
                }
            }
        }
        catch { }
        finally
        {
            if (f != IntPtr.Zero)
                Marshal.Release(f);
        }
        return list.ToArray();
    }

    static long memoryAt;
    static GraphicsAdapter[] memoryCache = [];

    internal static ulong AutoMemory(string key, string device)
    {
        long now = Environment.TickCount64;
        if (memoryAt == 0 || now - memoryAt > 30000)
        {
            memoryCache = Enumerate();
            memoryAt = now;
        }
        if (key == "cpu")
            return 0;
        return memoryCache.FirstOrDefault(a => a.Key == key)?.Memory
            ?? memoryCache.Select(a => a.Memory).DefaultIfEmpty(0UL).Max();
    }

    internal static GraphicsAdapter? Find(string key) =>
        Enumerate().FirstOrDefault(a => a.Key == key);

    internal static string Normalize(string? key) =>
        key == "cpu" || key == "auto" || key == "distributed" ? key
        : !string.IsNullOrWhiteSpace(key) && key.Length < 100 ? key
        : "auto";

    internal static string Resolve(string key, string device)
    {
        if (key != "distributed")
            return key;
        var adapters = Enumerate().OrderByDescending(a => a.Memory).ThenBy(a => a.Key).ToArray();
        if (adapters.Length == 0)
            return "cpu";
        var displays = Screen
            .AllScreens.OrderByDescending(s => s.Primary)
            .ThenBy(s => s.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        int index = Array.FindIndex(displays, s => s.DeviceName == device);
        return adapters[Math.Max(0, index) % adapters.Length].Key;
    }

    internal static string Arguments(string key) =>
        key == "cpu"
            ? "--disable-gpu --disable-accelerated-video-decode"
            : Find(key)?.Arguments ?? "";
}

// Windows WDDM engine utilization. Sum process instances per physical engine, then
// report busiest engine (Task Manager-style), not an invented percentage.
internal sealed class GpuUsage : IDisposable
{
    IntPtr query,
        counter;
    bool primed;

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhAddEnglishCounter(IntPtr q, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr q);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhGetFormattedCounterArray(
        IntPtr c,
        uint fmt,
        ref uint bytes,
        out uint count,
        IntPtr items
    );

    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr q);

    public GpuUsage()
    {
        if (
            PdhOpenQuery(null, IntPtr.Zero, out query) == 0
            && PdhAddEnglishCounter(
                query,
                @"\GPU Engine(*)\Utilization Percentage",
                IntPtr.Zero,
                out counter
            ) == 0
        )
            primed = PdhCollectQueryData(query) == 0;
    }

    public Dictionary<string, int> Sample()
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0)
            return result;
        if (!primed)
        {
            primed = true;
            return result;
        }
        uint bytes = 0;
        PdhGetFormattedCounterArray(counter, 0x200 | 0x8000, ref bytes, out var count, IntPtr.Zero);
        if (bytes == 0 || bytes > 32 * 1024 * 1024)
            return result;
        var ptr = Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (
                PdhGetFormattedCounterArray(counter, 0x200 | 0x8000, ref bytes, out count, ptr) != 0
            )
                return result;
            var engines = new Dictionary<string, double>();
            int stride = IntPtr.Size == 8 ? 24 : 16;
            for (int i = 0; i < count; i++)
            {
                var p = IntPtr.Add(ptr, i * stride);
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)) ?? "";
                int l = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (l < 0)
                    continue;
                int status = Marshal.ReadInt32(p, IntPtr.Size);
                if (status != 0 && status != 1)
                    continue;
                double v = BitConverter.Int64BitsToDouble(
                    Marshal.ReadInt64(p, IntPtr.Size == 8 ? 16 : 8)
                );
                if (!double.IsFinite(v))
                    continue;
                var k = name[(l + 5)..].ToLowerInvariant();
                engines[k] = engines.GetValueOrDefault(k) + Math.Max(0, v);
            }
            foreach (var (k, v) in engines)
            {
                if (k.Length < 21)
                    continue;
                var luid = k[..21];
                result[luid] = Math.Max(
                    result.GetValueOrDefault(luid),
                    (int)Math.Round(Math.Clamp(v, 0, 100))
                );
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return result;
    }

    public void Dispose()
    {
        if (query != IntPtr.Zero)
            PdhCloseQuery(query);
        query = counter = IntPtr.Zero;
    }
}
