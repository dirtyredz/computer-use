namespace DeskSpike;

/// <summary>Pre-input checks and the per-action confirmation. Every input path goes through Check + Confirm.</summary>
internal static class Guard
{
    static readonly string[] AutoConfirmTargets = ["DeskSpike", "Notepad", "CalculatorApp", "mstsc"];

    /// <summary>Selftest seam: replaces the console prompt (receives the prompt text, returns the answer).</summary>
    internal static Func<string, string?>? PromptOverride;

    /// <summary>Last-moment check: lease, identity, stop, minimized, foreground, covered (hit-test at point).</summary>
    public static void Check(Session s, StopWatcher stop, Native.POINT? at = null)
    {
        if (stop.Stopped) throw new Refusal($"stopped by {stop.StopSource}");
        s.Validate();
        var h = s.Handle;
        if (Native.IsIconic(h)) throw new Refusal("target minimized");
        var fg = Native.GetForegroundWindow();
        if (fg != h && Native.GetAncestor(fg, Native.GA_ROOT) != h)
            throw new Refusal($"target not foreground (foreground class '{Native.Class(fg)}')");
        var p = at ?? Center(Native.ClientScreenRect(h));
        var hit = Native.WindowFromPoint(p);
        var root = Native.GetAncestor(hit, Native.GA_ROOT);
        if (root != h) throw new Refusal($"target covered at ({p.X},{p.Y}) by class '{Native.Class(root)}'");
    }

    public static Native.POINT Center(Native.RECT r) => new() { X = r.Left + r.Width / 2, Y = r.Top + r.Height / 2 };

    /// <summary>
    /// Console y/N per input action. --auto-confirm is a TEST-ONLY bypass limited to the spike's synthetic
    /// targets; redirected stdin is refused so a pipe can never approve input.
    /// </summary>
    public static bool Confirm(Session s, string action, bool autoConfirm, out string how)
    {
        if (autoConfirm)
        {
            if (!AutoConfirmTargets.Contains(s.ContentProcess) && !AutoConfirmTargets.Contains(s.Process))
                throw new Refusal($"--auto-confirm not allowed for target process '{s.ContentProcess}'");
            how = "auto-confirm (test-only flag)";
            return true;
        }
        var prompt = $"CONFIRM {action} on '{s.Title}' [{s.Kind}], {s.Remaining.TotalMinutes:F1} min left. y/N: ";
        string? answer;
        if (PromptOverride != null) answer = PromptOverride(prompt);
        else
        {
            if (Console.IsInputRedirected) throw new Refusal("confirmation needs an interactive console; redirected stdin is refused");
            Console.Write(prompt);
            answer = Console.ReadLine();
        }
        var ok = string.Equals(answer?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
        how = ok ? "console y" : "console declined";
        return ok;
    }

    /// <summary>Spike-only: bring OUR pinned target to the front (the harness never fronts any other window).</summary>
    public static bool BringToFront(Session s)
    {
        if (Native.IsIconic(s.Handle)) Native.ShowWindow(s.Handle, Native.SW_RESTORE);
        return ForceForeground(s.Handle);
    }

    /// <summary>AttachThreadInput + SetForegroundWindow; used only on the pinned target or the harness's own cover window.</summary>
    public static bool ForceForeground(IntPtr h)
    {
        var fg = Native.GetForegroundWindow();
        var fgThread = Native.GetWindowThreadProcessId(fg, out _);
        var me = Native.GetCurrentThreadId();
        var attached = fgThread != me && Native.AttachThreadInput(me, fgThread, true);
        try
        {
            Native.BringWindowToTop(h);
            Native.SetForegroundWindow(h);
        }
        finally
        {
            if (attached) Native.AttachThreadInput(me, fgThread, false);
        }
        for (var i = 0; i < 20 && Native.GetForegroundWindow() != h; i++) Thread.Sleep(25);
        return Native.GetForegroundWindow() == h;
    }
}

