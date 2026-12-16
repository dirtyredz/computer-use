namespace DeskSpike.Capture;

/// <summary>
/// The only way into a capture. Capture is HWND-only and only of the pinned target: there is no screen, desktop,
/// monitor or rectangle capture anywhere in the harness. Anything else is refused before a pixel is read.
/// </summary>
internal static class CaptureGate
{
    /// <summary>Window classes that are (or paint) the desktop, wallpaper or taskbar.</summary>
    static readonly string[] ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "#32769"];

    /// <summary>Refuses unless <paramref name="requested"/> is the persisted, valid pinned target.</summary>
    public static void Require(IntPtr requested) => Require(requested, Session.Load());

    public static void Require(IntPtr requested, Session pinned)
    {
        RefuseShellOrInvalid(requested);
        if (requested != pinned.Handle) throw new Refusal("capture refused: window is not the pinned target");
        pinned.Validate();
    }

    /// <summary>Desktop, shell, wallpaper, taskbar, null, dead and non-top-level handles are never capturable.</summary>
    public static void RefuseShellOrInvalid(IntPtr h)
    {
        if (h == IntPtr.Zero) throw new Refusal("capture refused: null HWND (screen capture is not supported)");
        if (h == Native.GetDesktopWindow()) throw new Refusal("capture refused: desktop window");
        if (h == Native.GetShellWindow()) throw new Refusal("capture refused: shell window");
        if (!Native.IsWindow(h)) throw new Refusal("capture refused: not a window");
        if (Native.GetAncestor(h, Native.GA_ROOT) != h) throw new Refusal("capture refused: not a top-level window");
        var cls = Native.Class(h);
        if (ShellClasses.Contains(cls)) throw new Refusal($"capture refused: shell/desktop class '{cls}'");
    }
}
