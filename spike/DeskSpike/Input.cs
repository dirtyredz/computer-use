using System.Runtime.InteropServices;

namespace DeskSpike;

/// <summary>
/// The only SendInput caller. Every key or click is ONE atomic SendInput batch containing its own
/// down AND up events, so a stop between batches can never leave a key or button held.
/// </summary>
internal static class Input
{
    const ushort ScanLShift = 0x2A;
    static readonly int Size = Marshal.SizeOf<Native.INPUT>();

    public sealed record Sent(uint Inserted, int Expected, double Ms);

    static Sent Send(Native.INPUT[] batch)
    {
        var t = Clock.Ms;
        var n = Native.SendInput((uint)batch.Length, batch, Size);
        return new Sent(n, batch.Length, Clock.Ms - t);
    }

    static Native.INPUT Key(ushort vk, ushort scan, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } },
    };

    /// <summary>Text via hardware scan codes for the given layout. Null when the char cannot be typed that way.</summary>
    public static Native.INPUT[]? ScanBatch(char c, IntPtr hkl)
    {
        var r = Native.VkKeyScanEx(c, hkl);
        if (r == -1) return null;
        var vk = (uint)(r & 0xFF);
        var mods = (r >> 8) & 0xFF;
        if ((mods & ~1) != 0) return null; // needs Ctrl/Alt: refuse rather than guess
        var scan = (ushort)Native.MapVirtualKeyEx(vk, 0, hkl);
        if (scan == 0) return null;
        var list = new List<Native.INPUT>();
        if ((mods & 1) != 0) list.Add(Key(0, ScanLShift, Native.KEYEVENTF_SCANCODE));
        list.Add(Key(0, scan, Native.KEYEVENTF_SCANCODE));
        list.Add(Key(0, scan, Native.KEYEVENTF_SCANCODE | Native.KEYEVENTF_KEYUP));
        if ((mods & 1) != 0) list.Add(Key(0, ScanLShift, Native.KEYEVENTF_SCANCODE | Native.KEYEVENTF_KEYUP));
        return [.. list];
    }

    public static Native.INPUT[] UnicodeBatch(char c) =>
    [
        Key(0, c, Native.KEYEVENTF_UNICODE),
        Key(0, c, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP),
    ];

    public static Sent SendBatch(Native.INPUT[] batch) => Send(batch);

    /// <summary>A chord: all downs then all ups in one batch (VK and scan both set, as a keyboard would).</summary>
    public static Sent Chord(params ushort[] vks)
    {
        var hkl = Native.GetKeyboardLayout(0);
        var list = new List<Native.INPUT>();
        static uint Ext(ushort vk) => vk is 0x5B or 0x5C ? Native.KEYEVENTF_EXTENDEDKEY : 0; // Win keys are E0-prefixed
        foreach (var vk in vks) list.Add(Key(vk, (ushort)Native.MapVirtualKeyEx(vk, 0, hkl), Ext(vk)));
        foreach (var vk in vks.Reverse()) list.Add(Key(vk, (ushort)Native.MapVirtualKeyEx(vk, 0, hkl), Ext(vk) | Native.KEYEVENTF_KEYUP));
        return Send([.. list]);
    }

    /// <summary>Left click at a physical screen point using absolute virtual-desktop coordinates.</summary>
    public static Sent Click(int x, int y)
    {
        int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int vw = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), vh = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
        int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1)), ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
        const uint abs = Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK;
        Native.INPUT M(uint f) => new() { type = Native.INPUT_MOUSE, u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dx = nx, dy = ny, dwFlags = f | abs } } };
        return Send([M(Native.MOUSEEVENTF_MOVE), M(Native.MOUSEEVENTF_LEFTDOWN), M(Native.MOUSEEVENTF_LEFTUP)]);
    }
}
