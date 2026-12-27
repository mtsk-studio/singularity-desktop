using System.Runtime.InteropServices;

namespace SingularityDesktop;

internal static class ShortcutKeys
{
    [DllImport("user32.dll")]
    static extern uint MapVirtualKeyEx(uint code, uint kind, IntPtr layout);

    [DllImport("user32.dll")]
    static extern IntPtr GetKeyboardLayout(uint thread);

    // F12 is reserved for the debugger by Windows RegisterHotKey. Modifier,
    // mouse, IME-process and packet keys are not valid secondary shortcuts.
    internal static bool Allowed(int k) =>
        k != 0x7b
        && (
            k
            is >= 0x30
                and <= 0x39
                or >= 0x41
                and <= 0x5a
                or >= 0x60
                and <= 0x6f
                or >= 0x70
                and <= 0x87
                or >= 0x21
                and <= 0x28
                or >= 0xA6
                and <= 0xB7
                or >= 0xBA
                and <= 0xC0
                or >= 0xDB
                and <= 0xDF
                or 0xE2
                or 0x08
                or 0x09
                or 0x0C
                or 0x0D
                or 0x13
                or 0x14
                or 0x1B
                or 0x20
                or 0x2C
                or 0x2D
                or 0x2E
                or 0x5D
                or 0x5F
                or 0x90
                or 0x91
        );

    internal static IEnumerable<int> Standard()
    {
        foreach (
            int k in Enumerable
                .Range(0x41, 26)
                .Concat(Enumerable.Range(0x30, 10))
                .Concat(Enumerable.Range(0x70, 12))
                .Concat(
                    new[]
                    {
                        0x08,
                        0x09,
                        0x0D,
                        0x1B,
                        0x20,
                        0x14,
                        0x2C,
                        0x91,
                        0x13,
                        0x2D,
                        0x2E,
                        0x24,
                        0x23,
                        0x21,
                        0x22,
                        0x25,
                        0x26,
                        0x27,
                        0x28,
                        0x5D,
                        0x90,
                    }
                )
                .Concat(Enumerable.Range(0x60, 16))
                .Concat(Enumerable.Range(0xBA, 7))
                .Concat(Enumerable.Range(0xDB, 5))
                .Concat(new[] { 0xE2 })
                .Concat(Enumerable.Range(0xA6, 18))
        )
        {
            if (!Allowed(k))
                continue;
            if (k is >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2)
            {
                if (MapVirtualKeyEx((uint)k, 2, GetKeyboardLayout(0)) == 0)
                    continue;
            }
            yield return k;
        }
    }

    internal static string Label(int k)
    {
        if (k is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5a)
            return ((char)k).ToString();
        if (k is >= 0x60 and <= 0x69)
            return "NumPad " + (k - 0x60);
        if (k is >= 0x70 and <= 0x87)
            return "F" + (k - 0x6f);
        if (k is >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2)
        {
            uint c = MapVirtualKeyEx((uint)k, 2, GetKeyboardLayout(0)) & 0xffff;
            if (c >= 32 && c != 127)
                return ((char)c).ToString();
        }
        return k switch
        {
            0x08 => "Backspace",
            0x0D => "Enter",
            0x1B => "Esc",
            0x14 => "Caps Lock",
            0x20 => "Space",
            0x2C => "Print Screen",
            0x90 => "Num Lock",
            0x91 => "Scroll Lock",
            0x21 => "Page Up",
            0x22 => "Page Down",
            0x25 => "Left Arrow",
            0x26 => "Up Arrow",
            0x27 => "Right Arrow",
            0x28 => "Down Arrow",
            0x5D => "Menu",
            0x6a => "NumPad *",
            0x6b => "NumPad +",
            0x6c => "NumPad separator",
            0x6d => "NumPad -",
            0x6e => "NumPad .",
            0x6f => "NumPad /",
            0xAF => "Volume Up",
            0xAE => "Volume Down",
            0xAD => "Mute",
            0xB0 => "Next track",
            0xB1 => "Previous track",
            0xB2 => "Media stop",
            0xB3 => "Play / pause",
            _ => ((Keys)k).ToString(),
        };
    }

    // Exactly one modifier, matching the application's two-part shortcut UI.
    internal static uint ModifierFromKeys(bool ctrl, bool alt, bool shift, bool win) =>
        (ctrl ? 2u : 0) | (alt ? 1u : 0) | (shift ? 4u : 0) | (win ? 8u : 0);

    internal static bool IsModifier(int k) =>
        k is 0x10 or 0x11 or 0x12 or 0x5b or 0x5c or >= 0xa0 and <= 0xa5;
}
