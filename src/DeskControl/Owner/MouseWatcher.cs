using System.Runtime.InteropServices;

namespace DeskControl.Owner;

/// <summary>Low-level mouse hook feeding MouseTakeover. Installed on the owner UI thread; never swallows an event.</summary>
internal sealed class MouseWatcher : IDisposable
{
    readonly MouseTakeover takeover;
    readonly Native.LowLevelKeyboardProc proc;
    nint hook;

    public MouseWatcher(MouseTakeover takeover)
    {
        this.takeover = takeover;
        proc = Hook;
        hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
        if (hook == 0) throw new Refusal("mouse takeover unavailable");
    }

    /// <summary>Ours only when injected AND carrying our tag; other software's injected input counts as the owner's.</summary>
    internal static bool IsOurs(uint flags, nint extra) => (flags & Native.LLMHF_INJECTED) != 0 && extra == Input.Tag;

    nint Hook(int code, nint w, nint l)
    {
        if (code >= 0)
        {
            var m = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(l);
            var kind = (uint)w switch
            {
                0x200 => MouseTakeover.Kind.Move,
                0x20A or 0x20E => MouseTakeover.Kind.Wheel,
                _ => MouseTakeover.Kind.Click,
            };
            if ((uint)w is 0x200 or 0x201 or 0x204 or 0x207 or 0x20A or 0x20B or 0x20E)
                takeover.Feed(IsOurs(m.flags, m.dwExtraInfo), kind, m.pt.X, m.pt.Y);
        }
        return Native.CallNextHookEx(hook, code, w, l);
    }

    public void Dispose()
    {
        if (hook != 0) Native.UnhookWindowsHookEx(hook);
        hook = 0;
    }
}
