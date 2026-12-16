using System.Diagnostics;
using System.Runtime.InteropServices;
using DeskControl.Capture;

namespace DeskControl;

internal sealed record Identity(uint Pid, long Started, string Path)
{
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path).ToLowerInvariant();
    public static Identity Read(nint h)
    {
        Native.GetWindowThreadProcessId(h, out var id);
        using var p = Process.GetProcessById(checked((int)id));
        return new(id, p.StartTime.ToFileTimeUtc(), p.MainModule?.FileName ?? throw new Refusal("unknown process"));
    }
}

internal sealed record Window(nint Handle, string Class, Identity Owner, Identity Content)
{
    public static Window Read(nint h)
    {
        CaptureGate.RefuseShellOrInvalid(h);
        var owner = Identity.Read(h);
        var content = owner;
        if (owner.Name == "applicationframehost")
        {
            var core = Native.FindWindowEx(h, 0, "Windows.UI.Core.CoreWindow", null);
            if (core == 0) throw new Refusal("no app content");
            content = Identity.Read(core);
        }
        return new(h, Native.Class(h), owner, content);
    }

    public void Require(Window current, bool minimized, bool visible, bool foreground)
    {
        if (current != this || !visible) throw new Refusal("target changed");
        if (minimized) throw new Refusal("minimized", "minimized");
        if (!foreground) throw new Refusal("focus lost", "covered");
    }
}

internal sealed record Geometry(Rectangle Bounds, Rectangle Client, uint Dpi, Rectangle Screen)
{
    public static Rectangle Rect(Native.RECT r) => Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    public static Geometry Read(nint h)
    {
        var client = Rect(Native.ClientScreenRect(h));
        var screen = new Rectangle(0, 0, Native.GetSystemMetrics(0), Native.GetSystemMetrics(1));
        var dpi = Native.GetDpiForWindow(h);
        if (Native.GetSystemMetrics(80) != 1 || dpi == 0 || client.Width <= 0 || client.Height <= 0 ||
            !screen.Contains(client) || client == screen) throw new Refusal("unsupported display or viewport");
        return new(Rect(Native.FrameBounds(h)), client, dpi, screen);
    }
}

internal sealed class TargetPin(Window picked, Lease lease)
{
    public nint Handle => picked.Handle;
    public bool Remote => picked.Content.Name is "mstsc" or "msrdc" or "windowsapp" or "rdclient.windows";
    public Lease Lease => lease;
    public nint Layout => Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Handle, out _));
    public nint GlowHandle, StopHandle;
    int focusGeneration;
    public int FocusGeneration => Volatile.Read(ref focusGeneration);
    public string ProcessName => picked.Content.Name;

    /// <summary>
    /// Stop chord pressed. The modifiers reached whichever window had focus; key-ups are injected only when that was
    /// the target (to unstick the guest), never into an unrelated foreground window. Focus is re-checked in the worker
    /// immediately before injecting, since it can change between queueing and running.
    /// </summary>
    public void StopByChord(nint foreground, Func<nint>? current = null, Action<Action>? queue = null, Action? release = null)
    {
        lease.Stop();
        if (foreground != Handle) return;
        current ??= Native.GetForegroundWindow;
        release ??= Input.ReleaseStopModifiers;
        void Work() { if (current() == Handle) release(); }
        if (queue != null) queue(Work);
        else ThreadPool.QueueUserWorkItem(_ => Work());
    }

    public void MonitorWindow()
    {
        Desktop();
        if (!Native.IsWindow(Handle)) throw new Refusal("target closed");
        var fg = Native.GetForegroundWindow();
        if (fg != Handle || Native.IsIconic(Handle)) Interlocked.Increment(ref focusGeneration);
        CheckDialog(fg);
    }

    void CheckDialog(nint fg)
    {
        if (!Remote) return;
        ScreenGuard.Inspect(Native.Text(Handle));
        if (fg == Handle) return;
        Native.GetWindowThreadProcessId(fg, out var pid);
        if (pid == picked.Owner.Pid || Native.GetWindow(fg, 4) == Handle)
        {
            ScreenGuard.Inspect(Native.Text(fg));
            throw new Refusal("session dialog", "disconnected");
        }
    }

    public static void Desktop()
    {
        var desktop = Native.OpenInputDesktop(0, false, 0x100);
        if (desktop == 0) throw new Refusal("desktop locked", "locked");
        Native.CloseDesktop(desktop);
    }

    public Geometry Check(Geometry? expected = null, Native.POINT? point = null)
    {
        lease.Require();
        Desktop();
        try
        {
            var fg = Native.GetForegroundWindow();
            CheckDialog(fg);
            picked.Require(Window.Read(Handle), Native.IsIconic(Handle), Native.IsWindowVisible(Handle), fg == Handle);
            var geo = Geometry.Read(Handle);
            if (expected != null && geo != expected) throw new Refusal("geometry changed", "covered");
            var r = geo.Client;
            var p = point ?? new Native.POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 };
            if (!r.Contains(p.X, p.Y) || Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT) != Handle)
                throw new Refusal("obstructed point", "covered");
            var windows = Native.TopLevelWindows();
            if (!windows.Contains(Handle)) throw new Refusal("missing window");
            foreach (var h in windows.TakeWhile(h => h != Handle))
            {
                if (h == GlowHandle || h == StopHandle || !Native.IsWindowVisible(h) || Native.IsIconic(h)) continue;
                if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int hidden, 4) == 0 && hidden != 0) continue;
                if (r.IntersectsWith(Geometry.Rect(Native.FrameBounds(h))))
                    throw new Refusal("overlapping window", "covered");
            }
            lease.Require();
            if (Native.GetForegroundWindow() != Handle) throw new Refusal("focus lost", "covered");
            return geo;
        }
        catch (Refusal) { throw; }
        catch { throw new Refusal("cannot verify target"); }
    }

    public void BeforeBatch(Geometry expected, nint layout, Native.POINT? point)
    {
        if (layout != Layout || new[] { 1, 2, 4, 16, 17, 18, 91, 92 }.Any(v => Native.GetAsyncKeyState(v) < 0))
            throw new Refusal("physical input or layout change", "covered");
        Check(expected, point);
    }
}

internal static partial class Native
{
    [DllImport("user32.dll")] internal static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] internal static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint h, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern nint FindWindowEx(nint parent, nint after, string cls, string? text);
}
