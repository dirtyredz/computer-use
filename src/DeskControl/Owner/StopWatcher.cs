using System.Runtime.InteropServices;

namespace DeskControl.Owner;

/// <summary>
/// Watches the stop chord with a low-level keyboard hook on its own message-loop thread. Low-level hooks run
/// most-recently-installed first and RDP clients install their own, so Reinstall puts ours back on top (called
/// after a pick and whenever the target gains focus). RegisterHotKey is a best-effort extra only: it never fired
/// on a physical press in S0.
/// </summary>
internal sealed class StopWatcher : IDisposable
{
    const uint WmRehook = 0x8001; // WM_APP + 1
    readonly StopChord chord = new();
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly ManualResetEventSlim released = new(true);
    readonly Action trip;
    readonly Native.LowLevelKeyboardProc proc;
    uint id;
    nint hook;
    int installs;
    public int Installs => Volatile.Read(ref installs);

    public StopWatcher(Action trip)
    {
        this.trip = trip;
        proc = Hook;
        thread = new(Loop) { IsBackground = true };
        thread.Start();
        ready.Wait();
        if (hook == 0)
        {
            Dispose();
            throw new Refusal("stop key unavailable");
        }
    }

    nint Install() => Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);

    void Loop()
    {
        id = Native.GetCurrentThreadId();
        bool registered = Native.RegisterHotKey(0, 1, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT |
            Native.MOD_NOREPEAT, StopChord.VkFinal);
        hook = Install();
        if (hook != 0) Interlocked.Increment(ref installs);
        ready.Set();
        try
        {
            while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
            {
                if (msg.message == Native.WM_HOTKEY) trip();
                else if (msg.message == WmRehook && Install() is var fresh && fresh != 0)
                {
                    Native.UnhookWindowsHookEx(hook);
                    hook = fresh;
                    Interlocked.Increment(ref installs);
                }
            }
        }
        finally
        {
            if (registered) Native.UnregisterHotKey(0, 1);
            if (hook != 0) Native.UnhookWindowsHookEx(hook);
        }
    }

    public void Reinstall() => Native.PostThreadMessage(id, WmRehook, 0, 0);

    nint Hook(int code, nint w, nint l)
    {
        if (code >= 0)
        {
            var key = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(l);
            bool down = w == 0x100 || w == 0x104;
            static bool Held(int vk) => Native.GetAsyncKeyState(vk) < 0;
            var d = chord.Feed(key.vkCode, down, Held(17), Held(18), Held(16));
            if (d.Trip) { released.Reset(); trip(); }
            if (d.Swallow)
            {
                if (!down) released.Set();
                return 1;
            }
        }
        return Native.CallNextHookEx(hook, code, w, l);
    }

    public void Dispose()
    {
        released.Wait(2000);
        Native.PostThreadMessage(id, Native.WM_QUIT, 0, 0);
        thread.Join();
    }
}
