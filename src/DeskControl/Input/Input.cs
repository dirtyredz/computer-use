using System.Runtime.InteropServices;

namespace DeskControl;

internal enum MouseButton { Left, Right, Middle }

/// <summary>The sole SendInput caller. Taps are atomic, clicks and holds have separate releases.</summary>
internal static class Input
{
    /// <summary>Stamped into dwExtraInfo of every event we inject so the hooks can tell ours from other software's.</summary>
    internal static readonly nint Tag = 0x4B534544;

    /// <summary>True when the owner physically holds Shift/Ctrl/Alt/Win. Tests replace it.</summary>
    internal static Func<bool> OwnerModifiersHeld = () =>
        new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(v => Native.GetAsyncKeyState(v) < 0);

    /// <summary>True when a key or mouse button reads as down. Tests replace it.</summary>
    internal static Func<int, bool> IsDown = vk => Native.GetAsyncKeyState(vk) < 0;

    /// <summary>Everything `hold` can press: mouse buttons, named keys, digits, letters, F1-F12 and punctuation.</summary>
    static readonly int[] Holdable =
    [
        0x01, 0x02, 0x04, 0x08, 0x09, 0x0D, 0x1B, .. Enumerable.Range(0x20, 9), 0x2E, .. Enumerable.Range(0x30, 10),
        .. Enumerable.Range(0x41, 26), .. Enumerable.Range(0x70, 12), .. Enumerable.Range(0xBA, 7), .. Enumerable.Range(0xDB, 5), 0xE2,
    ];

    /// <summary>How long after a batch the Beacon pill stays click-through, covering the queued hardware messages.</summary>
    internal const long PassthroughTailMs = 150;

    /// <summary>Millisecond clock for the pass-through window; tests replace it.</summary>
    internal static Func<long> Clock = () => Environment.TickCount64;

    /// <summary>
    /// How long the button stays down on a click. A press and release landing in one game frame make Unity
    /// widgets that poll GetMouseButtonDown/Up each frame toggle twice (no change); 80 ms spans 2+ frames at 30 fps.
    /// </summary>
    internal const int ClickHoldMs = 80;

    /// <summary>Waits out the click hold; tests replace it.</summary>
    internal static Action<int> Sleep = Thread.Sleep;

    static long injectingUntil;
    static bool holding;

    /// <summary>True while our own mouse batch is being injected (and briefly after), so the Beacon pill never receives it.</summary>
    internal static bool Injecting => Volatile.Read(ref injectingUntil) > Clock();

    /// <summary>Sets whether the Beacon pill is click-through; true before every batch, on the injecting thread. The owner UI wires it.</summary>
    internal static Action<bool> ClickThrough = _ => { };

    /// <summary>Runs the injector with the pass-through window open until a short tail after it returns.</summary>
    internal static uint Inject(Native.INPUT[] batch, Action<Native.POINT?>? gate = null, Native.POINT? at = null,
        Func<Native.INPUT[], uint>? deliver = null)
    {
        Volatile.Write(ref injectingUntil, long.MaxValue);
        try
        {
            ClickThrough(true);
            gate?.Invoke(at);
            return (deliver ?? Injector)(batch);
        }
        finally { if (!holding) Volatile.Write(ref injectingUntil, Clock() + PassthroughTailMs); }
    }

    /// <summary>
    /// Runs a pointer check with the pill click-through, so it resolves the window beneath the pill, then restores it
    /// so Stop stays clickable. Holding the window open meanwhile stops the pill's own refresh from undoing it.
    /// </summary>
    internal static void Beneath(Action check)
    {
        long until = Interlocked.Exchange(ref injectingUntil, long.MaxValue);
        try
        {
            ClickThrough(true);
            check();
        }
        finally
        {
            Volatile.Write(ref injectingUntil, until);
            ClickThrough(Injecting);
        }
    }

    static readonly int Size = Marshal.SizeOf<Native.INPUT>();

    /// <summary>The real injector; tests replace it. Releases on a short insertion also go through it.</summary>
    internal static Func<Native.INPUT[], uint> Injector = b => Native.SendInput((uint)b.Length, b, Size);

    /// <summary>
    /// Runs the input gate immediately before the batch, with the pill already click-through for hit testing.
    /// A short insertion releases every key or button left down.
    /// Unavoidable residual: focus can still change in the microseconds between the gate and the injector.
    /// </summary>
    static void Send(Action<Native.POINT?> gate, Native.INPUT[] batch, Native.POINT? at = null, Native.INPUT[]? release = null)
    {
        if (OwnerModifiersHeld()) throw new Refusal("owner is holding a modifier key, release it and retry", "covered");
        if (release == null) { Deliver(batch, gate, at); return; }
        holding = true;
        Volatile.Write(ref injectingUntil, long.MaxValue);
        try
        {
            Deliver(batch, gate, at);
            Sleep(ClickHoldMs);
            var sent = (int)Inject(release);
            if (sent < release.Length)
            {
                Release(release[sent..]);
                throw new Refusal("short delivery");
            }
        }
        finally
        {
            holding = false;
            Volatile.Write(ref injectingUntil, Clock() + PassthroughTailMs);
        }
    }

    static void Deliver(Native.INPUT[] batch, Action<Native.POINT?> gate, Native.POINT? at)
    {
        var n = Inject(batch, gate, at);
        if (n < batch.Length)
        {
            var undo = ReleasesFor(batch.Take((int)n));
            Release(undo);
            throw new Refusal("short delivery");
        }
    }

    // Only the outstanding releases may be retried, never the original input.
    internal static bool Release(Native.INPUT[] outstanding, bool bypassUi = false)
    {
        for (int i = 0; i < 3 && outstanding.Length != 0; i++)
        {
            int sent = (int)(bypassUi ? Injector(outstanding) : Inject(outstanding));
            outstanding = outstanding[sent..];
        }
        return outstanding.Length == 0;
    }

    /// <summary>Key-ups / button-ups for every down in the inserted prefix whose up was not inserted.</summary>
    internal static Native.INPUT[] ReleasesFor(IEnumerable<Native.INPUT> inserted)
    {
        var held = new List<Native.INPUT>();
        foreach (var i in inserted)
        {
            if (i.type == Native.INPUT_KEYBOARD)
            {
                var k = i.u.ki;
                var same = held.FindIndex(h => h.type == i.type && h.u.ki.wVk == k.wVk && h.u.ki.wScan == k.wScan);
                if ((k.dwFlags & Native.KEYEVENTF_KEYUP) == 0) { if (same < 0) held.Add(i); }
                else if (same >= 0) held.RemoveAt(same);
            }
            else if ((i.u.mi.dwFlags & AnyButtonDown) != 0) held.Add(i);
            else if ((i.u.mi.dwFlags & AnyButtonUp) != 0) held.RemoveAll(h => h.type != Native.INPUT_KEYBOARD);
        }
        held.Reverse();
        return held.Select(h =>
        {
            var r = h;
            if (h.type == Native.INPUT_KEYBOARD) r.u.ki.dwFlags |= Native.KEYEVENTF_KEYUP;
            else r.u.mi.dwFlags = UpFor(h.u.mi.dwFlags) | (h.u.mi.dwFlags & (Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK));
            return r;
        }).ToArray();
    }

    const uint AnyButtonDown = Native.MOUSEEVENTF_LEFTDOWN | Native.MOUSEEVENTF_RIGHTDOWN | Native.MOUSEEVENTF_MIDDLEDOWN;
    const uint AnyButtonUp = Native.MOUSEEVENTF_LEFTUP | Native.MOUSEEVENTF_RIGHTUP | Native.MOUSEEVENTF_MIDDLEUP;

    static uint UpFor(uint down) =>
        (down & Native.MOUSEEVENTF_RIGHTDOWN) != 0 ? Native.MOUSEEVENTF_RIGHTUP :
        (down & Native.MOUSEEVENTF_MIDDLEDOWN) != 0 ? Native.MOUSEEVENTF_MIDDLEUP : Native.MOUSEEVENTF_LEFTUP;

    internal static Native.INPUT Key(ushort vk, ushort scan, uint flags) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = Tag } },
    };

    /// <summary>One character (or surrogate pair) as Unicode events: all downs then all ups in one batch.</summary>
    public static Native.INPUT[] UnicodeBatch(params char[] units) =>
    [
        .. units.Select(u => Key(0, u, Native.KEYEVENTF_UNICODE)),
        .. units.Select(u => Key(0, u, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP)),
    ];

    public static void SendBatch(Action<Native.POINT?> gate, Native.INPUT[] batch) => Send(gate, batch);

    /// <summary>Key-ups for Ctrl/Alt/Shift after the stop chord. Release-only, so deliberately ungated.</summary>
    public static void ReleaseStopModifiers() =>
        Release([.. new ushort[] { 0x10, 0x12, 0x11 }.Select(vk => Key(vk, ScanOf(vk), Native.KEYEVENTF_KEYUP))]);

    /// <summary>Releases whatever reads as down, clearing input a crashed earlier run left stuck. Release-only, so ungated.</summary>
    public static void ReleaseStuck()
    {
        var ups = Holdable.Where(IsDown).Select(vk => vk switch
        {
            0x01 => ButtonUp(Native.MOUSEEVENTF_LEFTUP),
            0x02 => ButtonUp(Native.MOUSEEVENTF_RIGHTUP),
            0x04 => ButtonUp(Native.MOUSEEVENTF_MIDDLEUP),
            _ => Key(0, ScanOf((ushort)vk), Native.KEYEVENTF_SCANCODE | Native.KEYEVENTF_KEYUP |
                (vk is >= 0x21 and <= 0x28 or 0x2E ? Native.KEYEVENTF_EXTENDEDKEY : 0)),
        }).ToArray();
        if (!Release(ups)) throw new Refusal("short delivery");
    }

    static Native.INPUT ButtonUp(uint flags) => new()
    {
        type = Native.INPUT_MOUSE,
        u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dwFlags = flags, dwExtraInfo = Tag } },
    };

    /// <summary>Hardware scan code for a virtual key on the current layout (RDP clients forward scan codes, not VKs).</summary>
    internal static ushort ScanOf(ushort vk) => (ushort)Native.MapVirtualKeyEx(vk, 0, Native.GetKeyboardLayout(0));

    /// <summary>Click (left unless told otherwise) or wheel at a physical screen point using absolute virtual-desktop coordinates.</summary>
    public static void Pointer(Action<Native.POINT?> gate, int x, int y, int wheel = 0, MouseButton button = MouseButton.Left)
    {
        var batch = PointerBatch(x, y, wheel, button);
        Send(gate, batch, new Native.POINT { X = x, Y = y }, wheel == 0 ? ReleasesFor(batch) : null);
    }

    internal static MouseButton ParseButton(string button) => button switch
    {
        "left" => MouseButton.Left,
        "right" => MouseButton.Right,
        "middle" => MouseButton.Middle,
        _ => throw new Refusal("invalid button: use left, right or middle") { Code = "args" },
    };

    internal static Native.INPUT[] PointerBatch(int x, int y, int wheel, MouseButton button)
    {
        int vx = Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), vy = Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN);
        int vw = Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), vh = Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN);
        int nx = (int)Math.Round((x - vx) * 65535.0 / (vw - 1)), ny = (int)Math.Round((y - vy) * 65535.0 / (vh - 1));
        const uint abs = Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK;
        Native.INPUT M(uint f) => new() { type = Native.INPUT_MOUSE, u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dx = nx, dy = ny, dwFlags = f | abs, dwExtraInfo = Tag } } };
        var action = M(0x0800);
        action.u.mi.mouseData = unchecked((uint)(-120 * wheel));
        if (wheel != 0) return [M(Native.MOUSEEVENTF_MOVE), action];
        var down = button switch
        {
            MouseButton.Right => Native.MOUSEEVENTF_RIGHTDOWN,
            MouseButton.Middle => Native.MOUSEEVENTF_MIDDLEDOWN,
            _ => Native.MOUSEEVENTF_LEFTDOWN,
        };
        return [M(Native.MOUSEEVENTF_MOVE), M(down)];
    }
}
