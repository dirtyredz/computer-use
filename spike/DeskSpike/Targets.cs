using System.Diagnostics;
using System.Windows.Automation;

namespace DeskSpike;

/// <summary>Launches a synthetic target the harness owns and finds its new top-level window. Never adopts a pre-existing window.</summary>
internal static class Targets
{
    public sealed record Launched(IntPtr Hwnd, string Kind, object Detail);

    static bool IsNotepad(IntPtr h) => Native.Class(h) == "Notepad";
    static bool IsCalc(IntPtr h) => Native.Class(h) == "ApplicationFrameWindow" && Native.Text(h) == "Calculator";
    static bool IsMstsc(IntPtr h) => Native.Class(h) == "TscShellContainerClass";

    public static Launched Launch(string kind, string? arg)
    {
        Func<IntPtr, bool> match = kind switch
        {
            "notepad" => IsNotepad,
            "pad" => h => Native.Text(h) == PadWindow.Title,
            "calc" => IsCalc,
            "mstsc" => IsMstsc,
            _ => throw new Refusal($"unknown target kind '{kind}'"),
        };
        var before = Native.TopLevelWindows().Where(h => Native.IsWindowVisible(h) && match(h)).ToHashSet();
        if (before.Count > 0 && kind != "mstsc")
            throw new Refusal($"a {kind} window is already open (possibly the owner's); refusing to launch beside it");

        string file, args;
        switch (kind)
        {
            case "notepad":
                var doc = Evidence.PathFor("notepad-target.txt");
                File.WriteAllText(doc, "DeskSpike synthetic target\r\n");
                (file, args) = ("notepad.exe", $"\"{doc}\"");
                break;
            case "pad":
                (file, args) = (Environment.ProcessPath!, "pad");
                break;
            case "calc":
                (file, args) = ("calc.exe", "");
                break;
            default:
                if (string.IsNullOrEmpty(arg) || !File.Exists(arg)) throw new Refusal("mstsc needs --rdp <file>");
                (file, args) = ("mstsc.exe", $"\"{arg}\"");
                break;
        }
        var proc = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true });
        var accepted = false;

        var deadline = Clock.Ms + 30000;
        while (Clock.Ms < deadline)
        {
            if (kind == "mstsc" && !accepted && proc != null) accepted = AcceptMstscWarning(proc.Id);
            var fresh = Native.TopLevelWindows().Where(h => Native.IsWindowVisible(h) && match(h) && !before.Contains(h) && !Cloaked(h)).ToList();
            var found = IntPtr.Zero;
            if (kind == "mstsc")
            {
                // Pin only the window owned by the mstsc we started, titled for the .rdp's host; never "any new RDP window".
                var cands = fresh.Select(h => { Native.GetWindowThreadProcessId(h, out var p); return (h, (int)p, Native.Text(h)); });
                found = PickMstsc(cands, proc?.Id ?? -1, RdpHost(arg!));
            }
            else found = fresh.FirstOrDefault();
            if (found != IntPtr.Zero)
            {
                Thread.Sleep(800); // let the first paint land
                return new Launched(found, kind, kind == "notepad" ? NotepadTabs(found) : new { title = Native.Text(found), securityWarningAccepted = accepted });
            }
            Thread.Sleep(100);
        }
        throw new Refusal($"no new {kind} window appeared within 30 s");
    }

    /// <summary>"full address:s:host[:port]" from the .rdp file, or null when absent.</summary>
    static string? RdpHost(string rdpFile)
    {
        var line = File.ReadLines(rdpFile).FirstOrDefault(l => l.StartsWith("full address:s:", StringComparison.OrdinalIgnoreCase));
        var addr = line?["full address:s:".Length..].Trim();
        return string.IsNullOrEmpty(addr) ? null : addr.Split(':')[0];
    }

    /// <summary>
    /// The one mstsc window to pin: owned by the harness-started pid and (when the .rdp names a host) titled with it.
    /// Returns Zero while none matches yet; throws when more than one does.
    /// </summary>
    internal static IntPtr PickMstsc(IEnumerable<(IntPtr Hwnd, int Pid, string Title)> windows, int ourPid, string? host)
    {
        var m = windows.Where(w => w.Pid == ourPid && (host == null || w.Title.Contains(host, StringComparison.OrdinalIgnoreCase))).ToList();
        if (m.Count > 1) throw new Refusal($"{m.Count} mstsc windows match pid {ourPid}; refusing to guess which to pin");
        return m.Count == 1 ? m[0].Hwnd : IntPtr.Zero;
    }

    /// <summary>
    /// The unsigned-.rdp "security warning" of the mstsc we just started: its buttons ignore synthetic clicks and
    /// expose no UIA invoke, so press Connect with BM_CLICK. Only dialogs owned by our own mstsc process.
    /// </summary>
    static bool AcceptMstscWarning(int pid)
    {
        foreach (var d in Native.TopLevelWindows())
        {
            if (Native.Class(d) != "#32770" || !Native.IsWindowVisible(d)) continue;
            Native.GetWindowThreadProcessId(d, out var owner);
            if (owner != pid) continue;
            var connect = Native.Children(d).FirstOrDefault(c => Native.Class(c) == "Button" && Native.Text(c).Replace("&", "") == "Connect");
            if (connect == IntPtr.Zero) continue;
            Native.SendMessage(connect, Native.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            return true;
        }
        return false;
    }

    /// <summary>Independent ground truth via UI Automation (local targets only; mstsc is a bitmap, returns null).</summary>
    public static string? Readback(Session s)
    {
        try
        {
            var root = AutomationElement.FromHandle(s.Handle);
            if (s.Kind is "notepad" or "pad")
            {
                var doc = root.FindFirst(TreeScope.Descendants, new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
                if (doc?.TryGetCurrentPattern(TextPattern.Pattern, out var tp) == true) return ((TextPattern)tp).DocumentRange.GetText(4000);
                if (doc?.TryGetCurrentPattern(ValuePattern.Pattern, out var vp) == true) return ((ValuePattern)vp).Current.Value;
                return null;
            }
            if (s.Kind == "calc")
            {
                var res = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "CalculatorResults"));
                return res?.Current.Name;
            }
        }
        catch (Exception e) { return "readback error: " + e.Message; }
        return null;
    }


    /// <summary>Readback for evidence and console: comparison result, length and sha256 prefix only, never the text.</summary>
    public static object ReadbackSummary(Session s, string? expected = null) => Summarize(Readback(s), expected);

    public static object Summarize(string? text, string? expected) =>
        text == null ? new { available = false } : new { available = true, matchesExpected = expected == null ? (bool?)null : text.Contains(expected), described = Evidence.Describe(text) };
    static bool Cloaked(IntPtr h) => Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int v, 4) == 0 && v != 0;

    /// <summary>
    /// Windows 11 Notepad may restore earlier tabs (owner content). Only a single-tab window showing our
    /// synthetic file may be pinned.
    /// </summary>
    static object NotepadTabs(IntPtr h)
    {
        var root = AutomationElement.FromHandle(h);
        var tabs = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
        var names = tabs.Cast<AutomationElement>().Select(t => t.Current.Name).ToList();
        var ours = names.Count == 1 && names[0].Contains("notepad-target", StringComparison.OrdinalIgnoreCase);
        if (!ours)
        {
            Native.PostMessage(h, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            throw new Refusal($"Notepad opened with {names.Count} tab(s), not only the synthetic file; closed it, not pinning");
        }
        return new { tabCount = names.Count };
    }
}

