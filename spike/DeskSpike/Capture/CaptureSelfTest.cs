using System.Reflection;
using System.Runtime.InteropServices;


namespace DeskSpike.Capture;

/// <summary>
/// `DeskSpike selftest`: proves capture is HWND-only. Every screen/desktop/shell/unpinned request must be refused
/// before any pixel is read, and the assembly must not import or call a screen-capture API. Captures nothing.
/// </summary>
internal static class CaptureSelfTest
{
    static readonly string[] ForbiddenImports = ["BitBlt", "StretchBlt", "GetDC", "GetDCEx", "GetWindowDC", "CreateDC", "CreateDCW", "CreateDCA", "MaskBlt", "PlgBlt"];
    static readonly string[] ForbiddenCalls = ["CopyFromScreen", "CreateForMonitor", "TryCreateFromDisplayId", "CreateFromVisual", "PickSingleItemAsync"];

    public static (bool Passed, List<object> Cases) Run()
    {
        var cases = new List<object>();
        void Case(string name, bool pass, string detail) => cases.Add(new { name, pass, detail });
        void MustRefuse(string name, Action act)
        {
            try { act(); Case(name, false, "NOT refused"); }
            catch (Refusal e) { Case(name, true, e.Message); }
            catch (Exception e) { Case(name, false, $"wrong exception {e.GetType().Name}: {e.Message}"); }
        }

        var desktop = Native.GetDesktopWindow();
        var shell = Native.GetShellWindow();
        var progman = Native.FindWindow("Progman", null);
        var tray = Native.FindWindow("Shell_TrayWnd", null);
        var trayChild = tray == IntPtr.Zero ? IntPtr.Zero : Native.Children(tray).FirstOrDefault();
        var other = Native.TopLevelWindows().FirstOrDefault(h => Native.IsWindowVisible(h) && h != desktop && h != shell && h != progman && h != tray);
        static Session Fake(IntPtr h) => new() { Hwnd = h.ToInt64(), DeadlineUtc = DateTime.UtcNow.AddMinutes(1), Persist = false };

        // Even a "pin" that names the desktop/shell is refused: the pin cannot launder a screen capture.
        MustRefuse("null-hwnd (screen)", () => CaptureGate.Require(IntPtr.Zero, Fake(IntPtr.Zero)));
        MustRefuse("desktop-window", () => CaptureGate.Require(desktop, Fake(desktop)));
        if (shell != IntPtr.Zero) MustRefuse("shell-window", () => CaptureGate.Require(shell, Fake(shell)));
        if (progman != IntPtr.Zero) MustRefuse("progman", () => CaptureGate.Require(progman, Fake(progman)));
        if (tray != IntPtr.Zero) MustRefuse("taskbar", () => CaptureGate.Require(tray, Fake(tray)));
        if (trayChild != IntPtr.Zero) MustRefuse("child-window", () => CaptureGate.Require(trayChild, Fake(trayChild)));
        if (other != IntPtr.Zero) MustRefuse("not-the-pinned-target", () => CaptureGate.Require(other, Fake(new IntPtr(1))));
        MustRefuse("pin-desktop", () => Session.Pin(desktop, "selftest"));

        // End to end through both capture methods: refused before Frame.Start, so no PNG appears.
        var pngsBefore = Directory.GetFiles(Evidence.Root, "*.png").Length;
        foreach (var h in new[] { IntPtr.Zero, desktop, shell, tray }.Distinct())
        {
            MustRefuse($"printwindow-take-0x{h.ToInt64():X}", () => PrintWindowCapture.Take(h, "selftest"));
            MustRefuse($"wgc-take-0x{h.ToInt64():X}", () => WgcCapture.Take(h, "selftest"));
        }
        var pngsAfter = Directory.GetFiles(Evidence.Root, "*.png").Length;
        Case("no-png-written", pngsAfter == pngsBefore, $"{pngsBefore} -> {pngsAfter}");

        var imports = Imports().Where(n => ForbiddenImports.Contains(n)).ToList();
        Case("no-screen-dc-imports", imports.Count == 0, imports.Count == 0 ? "none" : string.Join(",", imports));
        var allCalls = Calls().ToHashSet();
        Case("call-scanner-sees-known-calls", allCalls.Contains("PrintWindow") && allCalls.Contains("SendInput"), $"{allCalls.Count} distinct callees");
        var calls = allCalls.Where(n => ForbiddenCalls.Contains(n)).ToList();
        Case("no-screen-capture-calls", calls.Count == 0, calls.Count == 0 ? "none" : string.Join(",", calls));

        InputSelfTest.Run(Case);

        var passed = cases.All(c => (bool)c.GetType().GetProperty("pass")!.GetValue(c)!);
        return (passed, cases);
    }

    static IEnumerable<MethodInfo> AllMethods() => typeof(CaptureSelfTest).Assembly.GetTypes()
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly));

    static IEnumerable<string> Imports() => AllMethods()
        .Select(m => m.GetCustomAttribute<DllImportAttribute>() is { } a ? a.EntryPoint ?? m.Name : null).OfType<string>();

    /// <summary>Names of methods referenced by call/callvirt/newobj/ldftn in this assembly's IL (byte scan; tokens resolved).</summary>
    static IEnumerable<string> Calls()
    {
        foreach (var m in AllMethods())
        {
            byte[]? il;
            try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch { continue; }
            if (il == null) continue;
            for (var i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] is not (0x28 or 0x6F or 0x73)) continue;
                var token = BitConverter.ToInt32(il, i + 1);
                if ((token >> 24) is not (0x06 or 0x0A or 0x2B)) continue;
                string? name = null;
                try { name = m.Module.ResolveMethod(token, m.DeclaringType?.GetGenericArguments(), m.IsGenericMethod ? m.GetGenericArguments() : null)?.Name; } catch { }
                if (name != null) yield return name;
            }
        }
    }
}
