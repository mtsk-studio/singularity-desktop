using System.Runtime.InteropServices;
using System.Text.Json;

namespace SingularityDesktop;

internal static class DisplayRefresh
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    static extern bool EnumDisplaySettings(string device, int mode, IntPtr settings);

    static readonly Dictionary<string, (long At, int Hz)> cache = new(
        StringComparer.OrdinalIgnoreCase
    );

    internal static int Hz(string device)
    {
        long now = Environment.TickCount64;
        if (cache.TryGetValue(device, out var value) && now - value.At < 2000)
            return value.Hz;
        int hz = ReadHz(device);
        if (cache.Count >= 32 && !cache.ContainsKey(device))
            cache.Clear();
        cache[device] = (now, hz);
        return hz;
    }

    static int ReadHz(string device)
    {
        var p = Marshal.AllocHGlobal(220);
        try
        {
            for (int i = 0; i < 220; i++)
                Marshal.WriteByte(p, i, 0);
            Marshal.WriteInt16(p, 68, 220);
            if (EnumDisplaySettings(device, -1, p))
            {
                int hz = Marshal.ReadInt32(p, 184);
                if (hz >= 24 && hz <= 1000)
                    return hz;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(p);
        }
        return 60;
    }

    internal static int Normalize(int value) => value == 0 ? 0 : Math.Clamp(value, 15, 1000);

    internal static int[] Options(int hz) =>
        new[]
        {
            15,
            24,
            30,
            45,
            60,
            75,
            90,
            120,
            144,
            165,
            180,
            200,
            240,
            280,
            300,
            360,
            480,
            500,
            hz,
        }
            .Where(x => x <= hz)
            .Distinct()
            .Order()
            .ToArray();

    internal static int Recommended(int hz, ulong memory) =>
        Math.Min(
            hz,
            memory >= 8UL * 1024 * 1024 * 1024 ? 60
                : memory >= 4UL * 1024 * 1024 * 1024 ? 45
                : 30
        );

    internal static int Effective(int value, int hz, ulong memory) =>
        value == 0 ? Recommended(hz, memory) : Math.Min(Normalize(value), hz);
}

internal static class ProfileMerge
{
    internal static void CopyChanges<T>(T before, T after, T destination)
        where T : class
    {
        foreach (var prop in typeof(T).GetProperties())
        {
            if (!prop.CanRead || !prop.CanWrite || prop.GetIndexParameters().Length != 0)
                continue;
            var a = JsonSerializer.Serialize(prop.GetValue(before), prop.PropertyType);
            var b = JsonSerializer.Serialize(prop.GetValue(after), prop.PropertyType);
            if (a != b)
                prop.SetValue(destination, JsonSerializer.Deserialize(b, prop.PropertyType));
        }
    }
}
