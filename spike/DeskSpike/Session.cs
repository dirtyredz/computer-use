using System.Diagnostics;

namespace DeskSpike;

/// <summary>The pinned target plus its lease. Persisted between CLI invocations in .tmp/s0/session.json.</summary>
internal sealed class Session
{
    public const string FileName = "session.json";
    public static readonly TimeSpan HardLimit = TimeSpan.FromMinutes(15);

    public long Hwnd { get; set; }
    public int Pid { get; set; }
    public string Process { get; set; } = "";
    public string ContentProcess { get; set; } = "";
    public string Class { get; set; } = "";
    public string Title { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTime LeaseStartUtc { get; set; }
    public DateTime DeadlineUtc { get; set; }
    public bool Revoked { get; set; }
    public string? RevokeReason { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public IntPtr Handle => new(Hwnd);

    public static Session Pin(IntPtr hwnd, string kind)
    {
        Capture.CaptureGate.RefuseShellOrInvalid(hwnd);
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        var now = DateTime.UtcNow;
        var s = new Session
        {
            Hwnd = hwnd.ToInt64(), Pid = (int)pid, Process = ProcName((int)pid), ContentProcess = ContentProcessOf(hwnd),
            Class = Native.Class(hwnd), Title = Native.Text(hwnd), Kind = kind,
            LeaseStartUtc = now, DeadlineUtc = now + HardLimit,
        };
        s.Save();
        return s;
    }

    public static Session Load() =>
        Evidence.Read<Session>(FileName) ?? throw new Refusal("no pinned target (run launch first)");

    [System.Text.Json.Serialization.JsonIgnore] public bool Persist { get; set; } = true;

    public void Save() { if (Persist) Evidence.Write(FileName, this); }

    /// <summary>In-memory copy that never writes session.json (E5 lease-expiry case).</summary>
    public Session Detached(DateTime deadlineUtc)
    {
        var c = (Session)MemberwiseClone();
        c.Persist = false;
        c.DeadlineUtc = deadlineUtc;
        return c;
    }

    public void Revoke(string reason) { Revoked = true; RevokeReason = reason; Save(); }

    /// <summary>Identity + lease check. Throws Refusal when the pin is no longer valid.</summary>
    public void Validate()
    {
        if (Revoked) throw new Refusal($"session revoked ({RevokeReason})");
        if (DateTime.UtcNow >= DeadlineUtc) { Revoke("15-minute hard stop"); throw new Refusal("lease expired (15-minute hard stop)"); }
        if (!Native.IsWindow(Handle)) throw new Refusal("pinned window no longer exists");
        Native.GetWindowThreadProcessId(Handle, out var pid);
        if (pid != Pid) throw new Refusal($"pinned HWND now owned by pid {pid}, expected {Pid}");
        if (Native.Class(Handle) != Class) throw new Refusal("pinned window class changed");
    }

    [System.Text.Json.Serialization.JsonIgnore] public TimeSpan Remaining => DeadlineUtc - DateTime.UtcNow;

    static string ProcName(int pid)
    {
        try { return System.Diagnostics.Process.GetProcessById(pid).ProcessName; } catch { return "?"; }
    }

    /// <summary>UWP apps live in ApplicationFrameHost; the content process is the child CoreWindow's owner.</summary>
    public static string ContentProcessOf(IntPtr hwnd)
    {
        foreach (var c in Native.Children(hwnd))
        {
            if (Native.Class(c) != "Windows.UI.Core.CoreWindow") continue;
            Native.GetWindowThreadProcessId(c, out var pid);
            return ProcName((int)pid);
        }
        Native.GetWindowThreadProcessId(hwnd, out var own);
        return ProcName((int)own);
    }
}

internal sealed class Refusal(string message) : Exception(message);

internal static class Clock
{
    static readonly Stopwatch Sw = Stopwatch.StartNew();
    public static double Ms => Sw.Elapsed.TotalMilliseconds;
}

