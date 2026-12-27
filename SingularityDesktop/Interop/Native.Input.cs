using System.Runtime.InteropServices;
using System.Text;

namespace SingularityDesktop;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X,
            Y;
        public uint Data,
            Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VK,
            Scan;
        public uint Flags,
            Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)]
        public MouseInput Mouse;

        [FieldOffset(0)]
        public KeyboardInput Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] input, int size);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo
    {
        public uint Size,
            Flags;
        public IntPtr Active,
            Focus,
            Capture,
            MenuOwner,
            MoveSize,
            Caret;
        public Rect CaretRect;
    }

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);

    public static bool DesktopDragStillCaptured()
    {
        var list = ListView();
        if (list == IntPtr.Zero)
            return false;
        uint tid = GetWindowThreadProcessId(list, out _);
        var info = new GuiInfo { Size = (uint)Marshal.SizeOf<GuiInfo>() };
        return GetGUIThreadInfo(tid, ref info) && info.Capture != IntPtr.Zero;
    }

    public static bool CancelDesktopDrag()
    {
        if (!DesktopForeground() || (GetAsyncKeyState(1) & 0x8000) == 0)
            return false;
        var events = new[]
        {
            new Input
            {
                Type = 1,
                Union = new InputUnion { Key = new KeyboardInput { VK = 0x1B } },
            },
            new Input
            {
                Type = 1,
                Union = new InputUnion
                {
                    Key = new KeyboardInput { VK = 0x1B, Flags = 2 },
                },
            },
        };
        return SendInput(2, events, Marshal.SizeOf<Input>()) == 2;
    }
}
