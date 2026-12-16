using System.Runtime.InteropServices;

namespace DeskControl;

internal sealed class StopWatcher : IDisposable
{
    readonly StopChord chord = new();
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly Lease lease;
    readonly Native.LowLevelKeyboardProc proc;
    uint id;
    nint hook;
    bool registered;
    readonly ManualResetEventSlim released = new(true);

    public StopWatcher(Lease lease)
    {
        this.lease = lease;
        proc = Hook;
        thread = new(Loop) { IsBackground = true };
        thread.Start();
        ready.Wait();
        if (!registered || hook == 0) lease.Stop("stop key unavailable");
    }

    void Loop()
    {
        id = Native.GetCurrentThreadId();
        registered = Native.RegisterHotKey(0, 1, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT |
            Native.MOD_NOREPEAT, StopChord.VkBack);
        hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
        ready.Set();
        try
        {
            while (Native.GetMessage(out var msg, 0, 0, 0) > 0)
                if (msg.message == Native.WM_HOTKEY) Trip();
        }
        finally
        {
            lease.Stop();
            if (registered) Native.UnregisterHotKey(0, 1);
            if (hook != 0) Native.UnhookWindowsHookEx(hook);
        }
    }

    void Trip()
    {
        lease.Stop();
        ThreadPool.QueueUserWorkItem(_ => Input.ReleaseStopModifiers());
    }

    nint Hook(int code, nint w, nint l)
    {
        if (code >= 0)
        {
            var key = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(l);
            bool down = w == 0x100 || w == 0x104;
            static bool Held(int vk) => Native.GetAsyncKeyState(vk) < 0;
            var d = chord.Feed(key.vkCode, down, Held(17), Held(18), Held(16));
            if (d.Trip) { released.Reset(); Trip(); }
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
