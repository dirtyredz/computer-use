using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DeskControl;
using DeskControl.Capture;

int count = 0;
void Check(bool pass, string test)
{
    if (!pass) throw new InvalidOperationException(test);
    Console.WriteLine("PASS " + test);
    count++;
}

void Refuses(Action attempt, string test, string? state = null)
{
    try { attempt(); }
    catch (Refusal e) { Check(state == null || state == e.State, test); return; }
    throw new InvalidOperationException("accepted " + test);
}

long time = 1000;
var lease = new Lease(() => time);
Check(lease.Remaining == 900, "15 minutes");
time += 899999;
lease.Require();
Check(lease.Remaining == 1, "no sliding renewal");
time++;
Refuses(lease.Require, "hard deadline");
var stopped = new Lease(() => time);
stopped.Stop("locked");
stopped.Stop();
Refuses(stopped.Require, "first revocation wins", "locked");

var id = new Identity(8, 42, "mock.exe");
var win = new Window(9, "fake", id, id);
foreach (var replacement in new[] { win with { Handle = 7 }, win with { Class = "other" },
    win with { Owner = id with { Pid = 42 } }, win with { Owner = id with { Started = 41 } },
    win with { Owner = id with { Path = "other" } }, win with { Content = id with { Pid = 3 } } })
    Refuses(() => win.Require(replacement, false, true, true), "identity change", "lost");
Refuses(() => win.Require(win, true, true, false), "minimized", "minimized");
Refuses(() => win.Require(win, false, true, false), "foreground", "covered");
Refuses(() => win.Require(win, false, false, true), "invisible", "lost");

var geo = new Geometry(new(12, 18, 1608, 946), new(16, 60, 1600, 900), 120, new(0, 0, 1920, 1080));
var frame = Frame.Create(geo, new(20, 30, 800, 400), .5);
Check(frame.Map(frame.Id, geo, 10, 20) == new Point(57, 131), "client offset, crop, scale and pixel centers");
Check(Frame.Create(geo, null, 2).Size == new Size(1280, 720), "long edge cap");
Refuses(() => frame.Map("old", geo, 1, 1), "frame mismatch");
Refuses(() => frame.Map(frame.Id, geo with { Dpi = 96 }, 1, 1), "DPI changed");
Refuses(() => frame.Map(frame.Id, geo with { Client = new(12, 60, 1600, 900) }, 1, 1), "window moved");
Refuses(() => frame.Map(frame.Id, geo, 400, 0), "outside image");
Refuses(() => frame.Map(frame.Id, geo, -1, 0), "negative point");
var stale = frame with { At = Environment.TickCount64 - 30001 };
Refuses(() => stale.Map(frame.Id, geo, 0, 0), "frame expired");
Refuses(() => Frame.Create(geo, new(int.MaxValue, 0, 3, 5), 1), "crop overflow");
Refuses(() => ScreenGuard.Inspect("Reconnecting..."), "disconnected", "disconnected");
Refuses(() => ScreenGuard.Inspect("Verify your identity"), "MFA", "locked");
Check(ScreenGuard.Blank(new byte[1024]), "blank pixels");
Check(!ScreenGuard.NewText("é", "é updated", "é"), "pre-existing Unicode does not verify");
Check(ScreenGuard.NewText("é", "é é", "é"), "new Unicode occurrence");
var changed = new byte[1024];
changed.AsSpan(0, 300).Fill(1);
Check(!ScreenGuard.Blank(changed) && !ScreenGuard.Stable(new byte[1024], changed), "unstable pixels");

var chord = new StopChord();
Check(!chord.Feed(8, true, true, true, false).Swallow, "plain backspace passes");
Check(chord.Feed(8, true, true, true, true) == new StopChord.Decision(true, true), "swallow and trip");
Check(chord.Feed(8, true, false, false, false) == new StopChord.Decision(false, true), "repeat swallowed");
Check(chord.Feed(8, false, false, false, false).Swallow, "swallow release");
Check(!chord.Feed(8, false, false, false, false).Swallow, "release resets");

var calls = new List<Native.INPUT[]>();
Input.Injector = batch => { calls.Add(batch); return calls.Count == 1 ? (uint)batch.Length - 1 : (uint)batch.Length; };
Refuses(() => Input.SendBatch(_ => throw new Refusal("focus"), Typing.Named("enter")), "last gate refuses");
var layout = Native.GetKeyboardLayout(0);
Refuses(() => Typing.Plan("valid\u0001", "enter", layout), "bad suffix");
Check(calls.Count == 0, "no prefix sent");
Check(Typing.Plan("a\r\n", "shift_enter", layout).Batches.Last().Length == 4, "shift enter");
Check(Typing.Plan("a\n", "enter", layout).Batches.Last().Length == 2, "explicit enter");
Check(Typing.Plan("😀", "enter", layout).Unicode, "Unicode fallback");
Refuses(() => Input.SendBatch(_ => { }, Typing.Named("shift_enter")), "short chord");
Check(calls.Count == 2 && calls[1].Length == 1 && calls[1][0].u.ki.wScan == 42 &&
    (calls[1][0].u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0, "release held Shift only");
calls.Clear();
Refuses(() => Input.Pointer(_ => { }, 1, 1), "short click");
Check(calls.Count == 2 && (calls[1][0].u.mi.dwFlags & Native.MOUSEEVENTF_LEFTUP) != 0, "release button");
calls.Clear();
Input.Injector = batch => { calls.Add(batch); return 1; };
Input.ReleaseStopModifiers();
Check(calls.Select(c => c.Length).SequenceEqual([3, 2, 1]) &&
    calls.SelectMany(c => c).All(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0), "retry outstanding releases only");
calls.Clear();
Input.Injector = batch => { calls.Add(batch); return (uint)batch.Length; };
Input.Pointer(_ => { }, 10, 11, 3);
Check(calls.Single().Length == 2 && (calls[0][0].u.mi.dwFlags & 1) != 0 &&
    (calls[0][1].u.mi.dwFlags & 0x800) != 0 && (int)calls[0][1].u.mi.mouseData == -360, "park then wheel down");

foreach (var h in new nint[] { 0, Native.GetDesktopWindow(), Native.GetShellWindow(), Native.FindWindow("Shell_TrayWnd", null) })
{
    var pin = new TargetPin(win with { Handle = h }, lease);
    Refuses(() => CaptureGate.RefuseShellOrInvalid(h), "shell or desktop denied");
    Refuses(() => WgcCapture.Take(pin, geo, 1), "WGC refusal");
}
var methods = typeof(Input).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)).ToArray();
var imports = methods.Select(m => m.GetCustomAttribute<DllImportAttribute>()?.EntryPoint).OfType<string>().ToArray();
Check(imports.Contains("SendInput") && !imports.Intersect(new[] { "BitBlt", "StretchBlt", "GetDC", "GetWindowDC", "GetDCEx",
    "CreateDC", "CreateDCW", "CreateDCA", "MaskBlt", "PlgBlt", "PrintWindow" }).Any(), "no screen imports");
var assembly = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(typeof(Input).Assembly.Location));
Check(assembly.Contains("CreateCaptureSession") && !new[] { "CopyFromScreen", "CreateForMonitor", "TryCreateFromDisplayId",
    "CreateFromVisual", "PickSingleItemAsync" }.Any(assembly.Contains), "no screen capture calls");

var project = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, ".tmp", "test-" + Guid.NewGuid().ToString("N"))).FullName;
var root = Path.Combine(project, ".tmp", "desk");
const string sentinel = "SENTINEL_PRIVATE_INPUT";
using (var storage = new FrameStore(project))
{
    storage.Record("type", 25, "ok", sentinel);
    var line = File.ReadAllText(Directory.GetFiles(root, "*.jsonl").Single());
    var log = JsonSerializer.Deserialize<JsonElement>(line);
    Check(!line.Contains(sentinel) && log.GetProperty("length").GetInt32() == sentinel.Length &&
        log.GetProperty("sha256").GetString()!.Length == 8, "redacted log");
    var first = storage.Save([1]);
    for (int i = 0; i < 3; i++) storage.Save([2]);
    Check(!File.Exists(first) && Directory.GetFiles(root, "*.png", SearchOption.AllDirectories).Length == 3, "bounded frames");
    using var concurrent = new FrameStore(project);
    Check(Directory.GetFiles(root, "*.png", SearchOption.AllDirectories).Length == 3, "live session survives reaper");
}
Check(!Directory.EnumerateDirectories(root).Any(), "cleanup");
var abandoned = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
File.WriteAllText(Path.Combine(abandoned, ".active"), "");
File.WriteAllBytes(Path.Combine(abandoned, Guid.NewGuid().ToString("N") + ".png"), [1]);
using (var reaper = new FrameStore(project)) Check(!Directory.Exists(abandoned), "startup reaper");

using var child = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"))
{
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
    WorkingDirectory = project, ArgumentList = { "--targets", "", "--project", project }
})!;
try
{
    JsonElement Request(int id, string method, object parameters)
    {
        child.StandardInput.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
        var line = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
        return JsonSerializer.Deserialize<JsonElement>(line!).GetProperty("result");
    }
    Check(Request(1, "initialize", new { protocolVersion = "2025-06-18" }).GetProperty("serverInfo")
        .GetProperty("name").GetString() == "desk-control", "stdio initialize");
    child.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
    var names = Request(2, "tools/list", new { }).GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString());
    Check(names.SequenceEqual(["screenshot", "scroll", "scroll_to_end", "type", "click", "key", "wait_settled", "status", "end"]), "exact tools");
    var denied = Request(3, "tools/call", new { name = "screenshot", arguments = new { inline = true } });
    var content = denied.GetProperty("content");
    Check(denied.GetProperty("isError").GetBoolean() && content.GetArrayLength() == 1 &&
        content[0].GetProperty("text").GetString()!.Contains("no approved window"), "no approved window, no image");
    var bad = Request(4, "tools/call", new { name = "screenshot", arguments = new { hwnd = 0 } });
    Check(bad.GetProperty("isError").GetBoolean(), "arbitrary HWND rejected");
    child.StandardInput.Close();
    Check(child.WaitForExit(5000) && child.ExitCode == 0, "clean EOF");
}
finally
{
    if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
}
Check(!Directory.EnumerateDirectories(root).Any(), "child cleanup");
Console.WriteLine($"{count} checks passed");
