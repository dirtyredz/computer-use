using System.Runtime.InteropServices;

namespace DeskControl;

/// <summary>One stretch of owner-granted control of the whole desktop. Ends on stop, takeover, lock or idle timeout; the next tool call starts a new one.</summary>
internal sealed class Session(Lease lease)
{
    public Lease Lease => lease;
    public nint GlowHandle, StopHandle;

    /// <summary>
    /// Stop chord pressed (silent fallback). The owner's physical modifiers are still down, so release them
    /// on a worker thread; releases are ungated.
    /// </summary>
    public void StopByChord(Action<Action>? queue = null, Action? release = null)
    {
        lease.Stop();
        release ??= Input.ReleaseStopModifiers;
        if (queue != null) queue(release);
        else ThreadPool.QueueUserWorkItem(_ => release());
    }

    /// <summary>The input desktop is unavailable (locked screen, secure desktop): nothing can be seen or typed.</summary>
    public static void Desktop()
    {
        var desktop = Native.OpenInputDesktop(0, false, 0x100);
        if (desktop == 0) throw new Refusal("desktop locked", "locked") { Code = "desktop:locked" };
        Native.CloseDesktop(desktop);
    }
}

internal static partial class Native
{
    [DllImport("user32.dll")] internal static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] internal static extern bool CloseDesktop(nint desktop);
}
