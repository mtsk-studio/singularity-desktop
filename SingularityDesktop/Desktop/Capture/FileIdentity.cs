using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SingularityDesktop;

internal sealed record FileIdentity(uint Volume, ulong Index, ulong Created)
{
    [StructLayout(LayoutKind.Sequential)]
    struct Info
    {
        public uint Attributes,
            CreateLow,
            CreateHigh,
            AccessLow,
            AccessHigh,
            WriteLow,
            WriteHigh,
            Volume,
            SizeHigh,
            SizeLow,
            Links,
            IndexHigh,
            IndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(
        string name,
        uint access,
        uint share,
        IntPtr security,
        uint disposition,
        uint flags,
        IntPtr template
    );

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);

    internal static FileIdentity? Read(string path)
    {
        try
        {
            using var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (h.IsInvalid || !GetFileInformationByHandle(h, out var i))
                return null;
            return new(
                i.Volume,
                ((ulong)i.IndexHigh << 32) | i.IndexLow,
                ((ulong)i.CreateHigh << 32) | i.CreateLow
            );
        }
        catch
        {
            return null;
        }
    }
}
