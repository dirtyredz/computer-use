using System.Runtime.InteropServices;

namespace DeskSpike;

/// <summary>
/// Stop chord Ctrl+Alt+Shift+Backspace, watched two ways on one message-loop thread:
/// RegisterHotKey (the plan's candidate) and a WH_KEYBOARD_LL hook (installed after mstsc, so it runs
/// before mstsc's own hook). Swallows only the chord's final key (see StopChord); nothing else is logged.
/// </summary>
internal sealed class StopWatcher : IDisposable
{
    const int HotkeyId = 0x5301;
    const uint VK_BACK = StopChord.VkBack;
    readonly StopChord _chord = new();
    readonly IntPtr _target;

    readonly Thread _thread;
    readonly ManualResetEventSlim _ready = new();
    uint _threadId;
    IntPtr _hook;
    Native.LowLevelKeyboardProc? _proc;
    System.Threading.Timer? _deadline;

    public bool HotkeyRegistered { get; private set; }
    public int HotkeyError { get; private set; }
    public bool HookInstalled { get; private set; }
    public volatile bool Stopped;
    public string? StopSource;
    public double StopAtMs;
    public readonly List<object> Events = [];

    public StopWatcher(DateTime deadlineUtc, IntPtr target)
    {
        _target = target;
        _thread = new Thread(Loop) { IsBackground = true, Name = "stop-watcher" };
        _thread.Start();
        _ready.Wait();
        var due = deadlineUtc - DateTime.UtcNow;
        _deadline = new System.Threading.Timer(_ => Trip("15-minute hard stop", false), null, due < TimeSpan.Zero ? TimeSpan.Zero : due, Timeout.InfiniteTimeSpan);
    }

    void Loop()
    {
        _threadId = Native.GetCurrentThreadId();
        HotkeyRegistered = Native.RegisterHotKey(IntPtr.Zero, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT | Native.MOD_NOREPEAT, VK_BACK);
        if (!HotkeyRegistered) HotkeyError = Marshal.GetLastWin32Error();
        _proc = HookProc;
        _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, Native.GetModuleHandle(null), 0);
        HookInstalled = _hook != IntPtr.Zero;
        _ready.Set();
        while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.message == Native.WM_HOTKEY && msg.wParam.ToInt32() == HotkeyId) Trip("RegisterHotKey", null);
        }
        if (HotkeyRegistered) Native.UnregisterHotKey(IntPtr.Zero, HotkeyId);
        if (HookInstalled) Native.UnhookWindowsHookEx(_hook);
    }

    IntPtr HookProc(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            var k = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(l);
            var down = w == 0x100 || w == 0x104;
            var d = _chord.Feed(k.vkCode, down, Held(0x11), Held(0x12), Held(0x10));
            if (d.Trip)
            {
                Trip("LowLevelHook", (k.flags & Native.LLKHF_INJECTED) != 0);
                // The guest already saw the modifier downs; release them so none stays stuck remotely.
                ReleaseIfTarget(Native.GetForegroundWindow(), _target, Native.GetForegroundWindow, a => Task.Run(a), Input.ReleaseStopModifiers);
            }
            if (d.Swallow) return 1;
        }
        return Native.CallNextHookEx(_hook, code, w, l);
    }


    /// <summary>Releases are injected only when the target was foreground at the chord AND still is immediately before injecting.</summary>
    public static void ReleaseIfTarget(IntPtr foreground, IntPtr target, Func<IntPtr> current, Action<Action> queue, Action release)
    {
        if (target == IntPtr.Zero || foreground != target) return;
        queue(() => { if (current() == target) release(); });
    }
    static bool Held(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

    void Trip(string source, bool? injected)
    {
        var at = Clock.Ms;
        lock (Events) Events.Add(new { source, injected, atMs = Math.Round(at, 1) });
        if (Stopped) return;
        StopAtMs = at;
        StopSource = source;
        Stopped = true;
    }

    public void Dispose()
    {
        _deadline?.Dispose();
        _deadline = null;
        Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(2000);
    }
}

