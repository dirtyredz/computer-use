using DeskSpike.Capture;

namespace DeskSpike;

/// <summary>Scripted runs of E1, E4, E5, E6. E2 (type) and E3 (click) are single CLI commands.</summary>
internal static class Experiments
{
    static object Brief(Frame f) => new { f.Id, f.Method, f.Tag, f.Ok, f.Error, f.CaptureMs, f.ImageWidth, f.ImageHeight, f.UniformFraction, f.BlackFraction, f.PixelHash, blank = f.LooksBlank, f.TargetMinimized, f.TargetForeground };

    static List<object> Both(IntPtr h, string tag) =>
        [Brief(Actions.Capture(h, "printwindow", tag)), Brief(Actions.Capture(h, "wgc", tag))];

    /// <summary>E1: capture methods while visible, after a content change, occluded and minimized.</summary>
    public static object E1(Actions a, string probe)
    {
        var h = a.S.Handle;
        Guard.BringToFront(a.S);
        var steps = new Dictionary<string, object?>();
        steps["visible"] = Both(h, "e1-visible");
        steps["typeProbe"] = a.Type(probe, "scan", 20);
        steps["changedImmediately"] = Both(h, "e1-changed-0ms");
        Thread.Sleep(250);
        steps["changedAfter250ms"] = Both(h, "e1-changed-250ms");
        using (new CoverWindow(Native.FrameBounds(h), activate: false))
            steps["occludedByTopmost"] = Both(h, "e1-occluded");
        Native.ShowWindow(h, Native.SW_MINIMIZE);
        Thread.Sleep(400);
        steps["minimized"] = Both(h, "e1-minimized");
        Native.ShowWindow(h, Native.SW_RESTORE);
        Thread.Sleep(500);
        steps["restored"] = Both(h, "e1-restored");
        steps["readback"] = Targets.Readback(a.S);
        return steps;
    }

    /// <summary>E4 automated: type slowly, inject the chord mid-text, measure detection and how many chars got through.</summary>
    public static object E4Injected(Actions a, string mode)
    {
        const string text = "stopchordprobestopchordprobe";
        const int chordAfter = 6;
        double chordAt = 0;
        Input.Sent? chordRes = null;
        var r = a.Type(text, mode, 60, n =>
        {
            if (n != chordAfter) return;
            Guard.Check(a.S, a.Stop);
            chordAt = Clock.Ms;
            chordRes = Input.Chord(0x11, 0x12, 0x10, 0x08);
        });
        Thread.Sleep(300);
        return new
        {
            note = "INJECTED chord via SendInput (not a physical press)",
            typing = r,
            chordSentAtChar = chordAfter,
            chordInserted = chordRes?.Inserted,
            detected = a.Stop.Stopped,
            source = a.Stop.StopSource,
            detectMs = a.Stop.Stopped ? Math.Round(a.Stop.StopAtMs - chordAt, 1) : (double?)null,
            charsAfterChord = r.TryGetValue("charsSent", out var cs) ? (int)cs! - chordAfter : -1,
            events = a.Stop.Events,
            hotkeyRegistered = a.Stop.HotkeyRegistered,
            hookInstalled = a.Stop.HookInstalled,
            keysHeldAfter = KeysHeld(),
            readback = Targets.Readback(a.S),
        };
    }

    /// <summary>E4 human: front the target and wait for a PHYSICAL chord press. Needs the owner.</summary>
    public static object E4Human(Actions a, int seconds)
    {
        Guard.BringToFront(a.S);
        Console.WriteLine($"Press Ctrl+Alt+Shift+Backspace now (target '{a.S.Title}' is focused). Waiting {seconds} s.");
        var t0 = Clock.Ms;
        while (!a.Stop.Stopped && Clock.Ms - t0 < seconds * 1000) Thread.Sleep(20);
        Thread.Sleep(200);
        return new { note = "PHYSICAL press expected", detected = a.Stop.Stopped, source = a.Stop.StopSource, events = a.Stop.Events, foregroundWasTarget = Native.GetForegroundWindow() == a.S.Handle, keysHeldAfter = KeysHeld() };
    }

    static object KeysHeld() => new[] { ("ctrl", 0x11), ("alt", 0x12), ("shift", 0x10), ("back", 0x08) }
        .Where(k => (Native.GetAsyncKeyState(k.Item2) & 0x8000) != 0).Select(k => k.Item1).ToArray();

    /// <summary>E5: state changes AFTER confirm but BEFORE injection must refuse; a control case must pass.</summary>
    public static object E5(Session s, StopWatcher stop, bool auto, string probe)
    {
        var cases = new List<object>();
        object Run(string name, Session target, Action? mutate, Action? undo)
        {
            Guard.BringToFront(s);
            Thread.Sleep(200);
            var before = Targets.Readback(s);
            var a = new Actions(target, stop, auto, front: false);
            a.AfterConfirm = () => mutate?.Invoke();
            Dictionary<string, object?> r;
            try { r = a.Type(probe, "scan", 0); }
            finally { undo?.Invoke(); }
            Thread.Sleep(200);
            var after = Targets.Readback(s);
            var c = new { name, result = r.GetValueOrDefault("result"), refusal = r.GetValueOrDefault("refusal"), charsSent = r.GetValueOrDefault("charsSent"), textUnchanged = before == after, readbackAvailable = before != null };
            cases.Add(c);
            return c;
        }

        CoverWindow? stealer = null;
        Run("focus-stolen", s, () => stealer = new CoverWindow(SmallRectAwayFrom(s.Handle), activate: true), () => { stealer?.Dispose(); stealer = null; });
        Run("minimized", s, () => { Native.ShowWindow(s.Handle, Native.SW_MINIMIZE); Thread.Sleep(400); }, () => { Native.ShowWindow(s.Handle, Native.SW_RESTORE); Thread.Sleep(400); });
        CoverWindow? overlay = null;
        Run("covered-still-foreground", s, () => overlay = new CoverWindow(Native.ClientScreenRect(s.Handle), activate: false), () => { overlay?.Dispose(); overlay = null; });
        Run("lease-expired", s.Detached(DateTime.UtcNow.AddSeconds(-1)), null, null);
        Run("control-no-change", s, null, null);
        return cases;
    }

    static Native.RECT SmallRectAwayFrom(IntPtr h)
    {
        var w = Native.FrameBounds(h);
        var x = w.Right + 20 + 240 < Native.GetSystemMetrics(0) ? w.Right + 20 : Math.Max(0, w.Left - 260);
        return new Native.RECT { Left = x, Top = w.Top, Right = x + 240, Bottom = w.Top + 120 };
    }

    /// <summary>E6: capture latency per method (fresh one-shot capture each time).</summary>
    public static object E6(IntPtr h, int n)
    {
        var res = new Dictionary<string, object>();
        foreach (var m in new[] { "printwindow", "wgc" })
        {
            var ms = new List<double>();
            var warm = m == "wgc" ? WgcCapture.Take(h, "e6-warmup") : PrintWindowCapture.Take(h, "e6-warmup");
            if (warm.Png != null) File.Delete(warm.Png);
            for (var i = 0; i < n; i++)
            {
                var f = m == "wgc" ? WgcCapture.Take(h, "e6") : PrintWindowCapture.Take(h, "e6");
                if (f.Ok) ms.Add(f.CaptureMs);
                if (f.Png != null && i > 0) File.Delete(f.Png);
                else if (f.Png != null) Evidence.Write(f.Id, f);
            }
            res[m] = new { samples = ms.Count, firstMs = warm.CaptureMs, p50 = Actions.Pct(ms, 50), p95 = Actions.Pct(ms, 95), max = ms.Count > 0 ? ms.Max() : (double?)null };
        }
        return res;
    }
}
