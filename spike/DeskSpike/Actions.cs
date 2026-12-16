using DeskSpike.Capture;

namespace DeskSpike;

/// <summary>Gated input actions: one confirm per action, Guard.Check before every SendInput batch.</summary>
internal sealed class Actions(Session s, StopWatcher stop, bool autoConfirm, bool front)
{
    public Session S => s;
    public StopWatcher Stop => stop;

    /// <summary>Handed to the input boundary, which re-runs it immediately before every SendInput batch.</summary>
    public void Gate(Native.POINT? at) => Guard.Check(s, stop, at);

    /// <summary>E5 hook: mutate the target's state while the confirmed action is still pending.</summary>
    public Action? AfterConfirm { get; set; }

    static readonly Dictionary<string, ushort> Vk = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["alt"] = 0x12, ["shift"] = 0x10, ["back"] = 0x08, ["del"] = 0x2E, ["enter"] = 0x0D,
        ["esc"] = 0x1B, ["tab"] = 0x09, ["end"] = 0x23, ["home"] = 0x24, ["win"] = 0x5B,
    };

    public static Frame Capture(IntPtr h, string method, string tag)
    {
        var f = method == "wgc" ? WgcCapture.Take(h, tag) : PrintWindowCapture.Take(h, tag);
        Evidence.Write(f.Id, f);
        return f;
    }

    /// <summary>Confirm, then (spike-only, opt-in) front the pinned target. Returns null when declined.</summary>
    Dictionary<string, object?>? Begin(string action, string? promptOnly = null)
    {
        var r = new Dictionary<string, object?> { ["action"] = action, ["target"] = s.Kind };
        if (!Guard.Confirm(s, promptOnly ?? action, autoConfirm, out var how)) { r["result"] = "declined"; return null; }
        r["confirm"] = how;
        r["autoConfirmed"] = autoConfirm;
        if (front) r["frontedByHarness"] = Guard.BringToFront(s);
        AfterConfirm?.Invoke();
        return r;
    }

    public Dictionary<string, object?> Type(string text, string mode, int delayMs, Action<int>? afterChar = null)
    {
        // The text itself is shown only in the interactive confirm prompt; evidence gets length + hash prefix.
        var r = Begin($"type {mode} {Evidence.Describe(text)}", $"type {mode} \"{text}\"") ?? new() { ["result"] = "declined" };
        if (!r.ContainsKey("confirm")) return r;
        var hkl = Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(s.Handle, out _));
        r["layout"] = $"0x{hkl.ToInt64():X}";
        var sendMs = new List<double>();
        var sent = 0;
        try
        {
            foreach (var c in text)
            {
                var batch = mode == "unicode" ? Input.UnicodeBatch(c) : Input.ScanBatch(c, hkl)
                    ?? throw new Refusal($"char U+{(int)c:X4} has no plain scan-code mapping in layout {r["layout"]}");
                var res = Input.SendBatch(Gate, batch);
                sendMs.Add(res.Ms);
                if (res.Inserted != res.Expected) throw new Refusal($"partial injection {res.Inserted}/{res.Expected} (UIPI or blocked); halted");
                sent++;
                afterChar?.Invoke(sent);
                if (delayMs > 0) Thread.Sleep(delayMs);
            }
            r["result"] = "ok";
        }
        catch (Refusal e) { r["result"] = "refused"; r["refusal"] = e.Message; }
        r["charsSent"] = sent;
        r["charsRequested"] = text.Length;
        r["sendInputMsP50"] = Pct(sendMs, 50);
        r["sendInputMsMax"] = sendMs.Count == 0 ? null : Math.Round(sendMs.Max(), 3);
        return r;
    }

    public Dictionary<string, object?> Key(string chord)
    {
        var r = Begin($"key {chord}") ?? new() { ["result"] = "declined" };
        if (!r.ContainsKey("confirm")) return r;
        try
        {
            var vks = chord.Split('+').Select(k => Vk.TryGetValue(k, out var v) ? v : k.Length == 1 ? (ushort)char.ToUpperInvariant(k[0]) : throw new Refusal($"unknown key '{k}'")).ToArray();
            var res = Input.Chord(Gate, vks);
            r["result"] = res.Inserted == res.Expected ? "ok" : $"partial {res.Inserted}/{res.Expected}";
        }
        catch (Refusal e) { r["result"] = "refused"; r["refusal"] = e.Message; }
        return r;
    }

    /// <summary>Click image pixel (x,y) of a saved frame; refuses if the window geometry moved since that frame.</summary>
    public Dictionary<string, object?> Click(string frameId, int x, int y, string watchMethod)
    {
        var f = Evidence.Read<Frame>(frameId + ".json") ?? throw new Refusal($"unknown frame {frameId}");
        var r = Begin($"click image ({x},{y}) of {frameId}") ?? new() { ["result"] = "declined" };
        if (!r.ContainsKey("confirm")) return r;
        try
        {
            var now = Native.ClientScreenRect(s.Handle);
            if (now.Left != f.ClientLeft || now.Top != f.ClientTop || now.Width != f.ClientWidth || now.Height != f.ClientHeight)
                throw new Refusal("window geometry changed since the frame; re-capture");
            if (x < 0 || y < 0 || x >= f.ImageWidth || y >= f.ImageHeight) throw new Refusal("point outside frame");
            var pt = new Native.POINT
            {
                X = f.ClientLeft + (int)Math.Round(x * (double)f.ClientWidth / f.ImageWidth),
                Y = f.ClientTop + (int)Math.Round(y * (double)f.ClientHeight / f.ImageHeight),
            };
            r["screenPoint"] = new { pt.X, pt.Y };
            var pre = Capture(s.Handle, watchMethod, "pre-click");
            Native.GetCursorPos(out var cursor);
            var t0 = Clock.Ms;
            var res = Input.Click(Gate, pt.X, pt.Y);
            r["actionAckMs"] = Math.Round(Clock.Ms - t0, 2);
            Thread.Sleep(30);
            Native.SetCursorPos(cursor.X, cursor.Y);
            if (res.Inserted != res.Expected) throw new Refusal($"partial injection {res.Inserted}/{res.Expected}");
            r["result"] = "ok";
            r["visibleChange"] = WatchChange(pre, watchMethod, t0);
        }
        catch (Refusal e) { r["result"] = "refused"; r["refusal"] = e.Message; }
        return r;
    }

    object WatchChange(Frame pre, string method, double t0)
    {
        var polls = 0;
        while (Clock.Ms - t0 < 3000)
        {
            var f = method == "wgc" ? WgcCapture.Take(s.Handle, "post-click") : PrintWindowCapture.Take(s.Handle, "post-click");
            polls++;
            if (f.Ok && f.PixelHash != pre.PixelHash)
            {
                Evidence.Write(f.Id, f);
                return new { changedAfterMs = Math.Round(Clock.Ms - t0, 1), polls, frame = f.Id, method };
            }
            if (f.Png != null) File.Delete(f.Png);
        }
        return new { changedAfterMs = (double?)null, polls, method, note = "no pixel change within 3 s" };
    }

    public static double? Pct(List<double> v, int p)
    {
        if (v.Count == 0) return null;
        var sorted = v.OrderBy(x => x).ToList();
        return Math.Round(sorted[(int)Math.Min(sorted.Count - 1, Math.Ceiling(p / 100.0 * sorted.Count) - 1)], 2);
    }
}
