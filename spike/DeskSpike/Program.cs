using DeskSpike;

// S0 feasibility spike harness. Synthetic targets only; evidence to <main checkout>/.tmp/s0/.
var cmd = args.Length > 0 ? args[0] : "help";
if (cmd == "selftest")
{
    var (passed, cases) = DeskSpike.Capture.CaptureSelfTest.Run();
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(cases, Evidence.Json));
    Console.WriteLine(passed ? "SELFTEST OK" : "SELFTEST FAILED");
    return passed ? 0 : 1;
}
if (cmd == "pad") { var t = new Thread(() => PadWindow.Run(args.Contains("--stealer") ? PadWindow.StealerTitle : PadWindow.Title)); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); return 0; }
string? Opt(string name) { var i = Array.IndexOf(args, "--" + name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
bool Flag(string name) => args.Contains("--" + name);
var auto = Flag("auto-confirm");
var front = Flag("front");

try
{
    object result = cmd switch
    {
        "launch" => Launch(),
        "status" => Status(),
        "capture" => CaptureCmd(),
        "type" => WithInput(a => a.Type(Opt("text") ?? throw new Refusal("--text required"), Opt("mode") ?? "scan", int.Parse(Opt("delay") ?? "20"))),
        "key" => WithInput(a => a.Key(Opt("chord") ?? throw new Refusal("--chord required"))),
        "click" => WithInput(a => a.Click(Opt("frame") ?? throw new Refusal("--frame required"), int.Parse(Opt("x")!), int.Parse(Opt("y")!), Opt("watch") ?? "wgc")),
        "e1" => WithInput(a => Experiments.E1(a, Opt("probe") ?? "E1."), frontOverride: false),
        "e4" => WithInput(a => Flag("human") ? Experiments.E4Human(a, int.Parse(Opt("seconds") ?? "60")) : Experiments.E4Injected(a, Opt("mode") ?? "scan")),
        "e5" => E5(),
        "e6" => Experiments.E6(Pinned().Handle, int.Parse(Opt("n") ?? "20")),
        "end" => End(),
        "cover-test" => CoverTest(),
        _ => Help(),
    };
    var tag = Opt("tag");
    var path = Evidence.Write(Evidence.NewId(cmd + (tag != null ? "-" + tag : "")), new { cmd, args = Evidence.RedactArgs(args), autoConfirm = auto, front, result });
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(result, Evidence.Json));
    Console.WriteLine("evidence: " + path);
    return 0;
}
catch (Refusal e)
{
    Evidence.Write(Evidence.NewId(cmd + "-refused"), new { cmd, args = Evidence.RedactArgs(args), refusal = e.Message });
    Console.WriteLine("REFUSED: " + e.Message);
    return 2;
}

Session Pinned() { var s = Session.Load(); s.Validate(); return s; }

object Launch()
{
    var kind = args.Length > 1 ? args[1] : throw new Refusal("launch <notepad|calc|mstsc>");
    var l = Targets.Launch(kind, Opt("rdp"));
    var s = Session.Pin(l.Hwnd, kind);
    return new { pinned = s, l.Detail, dpi = Native.GetDpiForWindow(l.Hwnd), client = Native.ClientScreenRect(l.Hwnd) };
}

object Status()
{
    var s = Session.Load();
    string? invalid = null;
    try { s.Validate(); } catch (Refusal e) { invalid = e.Message; }
    return new { s, invalid, remainingMin = Math.Round(s.Remaining.TotalMinutes, 2), foreground = Native.GetForegroundWindow() == s.Handle, readback = Targets.ReadbackSummary(s) };
}

object CaptureCmd()
{
    var s = Pinned();
    if (front) Guard.BringToFront(s);
    var method = Opt("method") ?? "both";
    var tag = Opt("tag") ?? "manual";
    var methods = method == "both" ? new[] { "printwindow", "wgc" } : [method];
    return methods.Select(m => Actions.Capture(s.Handle, m, tag)).ToList();
}

object WithInput(Func<Actions, object> body, bool? frontOverride = null)
{
    var s = Pinned();
    using var stop = new StopWatcher(s.DeadlineUtc, s.Handle);
    var result = body(new Actions(s, stop, auto, frontOverride ?? front));
    return new { stopHotkeyRegistered = stop.HotkeyRegistered, stopHotkeyError = stop.HotkeyError, stopHookInstalled = stop.HookInstalled, stopped = stop.Stopped, stopSource = stop.StopSource, result };
}

object E5()
{
    var s = Pinned();
    using var stop = new StopWatcher(s.DeadlineUtc, s.Handle);
    return Experiments.E5(s, stop, auto, Opt("probe") ?? "5");
}

object CoverTest()
{
    var s = Pinned();
    using var c = new CoverWindow(Native.ClientScreenRect(s.Handle), Flag("activate"));
    Native.GetWindowRect(c.Handle, out var r);
    var hit = Native.GetAncestor(Native.WindowFromPoint(Guard.Center(Native.ClientScreenRect(s.Handle))), Native.GA_ROOT);
    return new { cover = c.Handle.ToInt64(), visible = Native.IsWindowVisible(c.Handle), rect = r, activated = c.Activated, hitIsCover = hit == c.Handle, fgIsCover = Native.GetForegroundWindow() == c.Handle, zCover = Native.TopLevelWindows().IndexOf(c.Handle), zTarget = Native.TopLevelWindows().IndexOf(s.Handle) };
}

object End()
{
    var s = Session.Load();
    s.Revoke("ended by command");
    if (Flag("close") && Native.IsWindow(s.Handle)) Native.PostMessage(s.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    return new { revoked = true, closed = Flag("close") };
}

object Help()
{
    Console.WriteLine("""
        DeskSpike (S0 spike). Commands:
          launch pad|notepad|calc|mstsc [--rdp file]   launch + pin a NEW synthetic target (15-min lease)
          status | capture [--method printwindow|wgc|both] [--tag t] [--front]
          type --text T [--mode scan|unicode] [--delay ms] | key --chord ctrl+a | click --frame ID --x X --y Y [--watch wgc|printwindow]
          selftest   prove capture refuses screen/desktop/shell/unpinned windows (exit 1 on failure)
          e1 [--probe T] | e4 [--mode scan|unicode] | e4 --human [--seconds 60] | e5 [--probe T] | e6 [--n 20] | end [--close]
        Input commands confirm per action on the console (y/N). --auto-confirm is TEST-ONLY (Notepad/Calculator/mstsc
        targets only, marked in evidence). --front lets the harness bring the pinned target to the foreground.
        """);
    return new { help = true };
}






