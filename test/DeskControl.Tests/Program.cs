using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DeskControl;
using DeskControl.Capture;
using DeskControl.Owner;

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
var lease = new Lease(() => time, 1_800_000);
Check(lease.Remaining == 1800, "30 minute idle timeout");
time += 1_799_999;
lease.Require();
Check(lease.Remaining == 1, "idle countdown");
lease.Touch();
Check(lease.Remaining == 1800, "any action resets idle");
time += 1_800_000;
Refuses(lease.Require, "idle expiry");
Check(lease.Reason == Lease.IdleTimeout, "idle reason");
lease.Touch();
Refuses(lease.Require, "expired lease is not revived");
var stopped = new Lease(() => time, 1_800_000);
stopped.Stop("locked");
stopped.Stop();
Refuses(stopped.Require, "first revocation wins", "locked");
lease = new Lease(() => time, 1_800_000);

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
const uint scroll = StopChord.VkFinal;
Check(!chord.Feed(8, true, true, true, true).Trip, "backspace no longer stops");
Check(!chord.Feed(scroll, true, true, true, false).Swallow, "plain scroll lock passes");
Check(!chord.Feed(scroll, false, true, true, false).Swallow, "its release passes");
Check(chord.Feed(scroll, true, true, true, true) == new StopChord.Decision(true, true), "swallow and trip");
Check(chord.Feed(scroll, true, false, false, false) == new StopChord.Decision(false, true), "repeat swallowed");
Check(chord.Feed(scroll, false, false, false, false).Swallow, "swallow release");
Check(!chord.Feed(scroll, false, false, false, false).Swallow, "release resets");
Check(chord.Feed(scroll, true, true, false, false) == default, "early down forwarded");
Check(chord.Feed(scroll, true, true, true, true) == default, "forwarded repeat stays forwarded");
Check(chord.Feed(scroll, false, true, true, true) == default, "up of a forwarded down passes");
Check(chord.Feed(scroll, true, true, true, true).Trip, "next press trips");
chord.Feed(scroll, false, true, true, true);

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

var stopPin = new TargetPin(win, new Lease(() => time, 1_800_000));
calls.Clear();
stopPin.StopByChord(1234);
Thread.Sleep(300);
Check(stopPin.Lease.Reason == "stopped" && calls.Count == 0, "stop in another window injects nothing");
stopPin = new TargetPin(win, new Lease(() => time, 1_800_000));
stopPin.StopByChord(win.Handle, () => win.Handle);
for (int i = 0; i < 50 && calls.Count == 0; i++) Thread.Sleep(20);
Check(stopPin.Lease.Reason == "stopped" && calls.SelectMany(c => c).All(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0) &&
    calls.Count == 1 && calls[0].Length == 3, "stop in the target releases modifiers");

LockKeys.Reader = () => new(true, false, false);
Refuses(() => LockKeys.RequireCapsOff(false), "CapsLock refuses typing", "ok");
LockKeys.RequireCapsOff(true);
LockKeys.Reader = () => new(false, true, true);
LockKeys.RequireCapsOff(false);
Check(true, "CapsLock override and off pass");
var typeSchema = Catalog.All.Single(t => t.name == "type").inputSchema;
Check(Catalog.Valid(typeSchema, JsonSerializer.SerializeToElement(new { text = "a", allowCapsLock = true })) &&
    !Catalog.Valid(typeSchema, JsonSerializer.SerializeToElement(new { text = "a", allowCapsLock = "yes" })), "allowCapsLock is boolean");

using (var watcher = new StopWatcher(() => { }))
{
    watcher.Reinstall();
    for (int i = 0; i < 50 && watcher.Installs < 2; i++) Thread.Sleep(20);
    Check(watcher.Installs == 2, "stop hook re-installs on top");
}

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
    storage.Purge();
    Check(Directory.GetFiles(root, "*.png", SearchOption.AllDirectories).Length == 0 && storage.Save([3]) != null, "stop purges frames, session continues");
}
Check(!Directory.EnumerateDirectories(root).Any(), "cleanup");
var abandoned = Directory.CreateDirectory(Path.Combine(root, Guid.NewGuid().ToString("N"))).FullName;
File.WriteAllText(Path.Combine(abandoned, ".active"), "");
File.WriteAllBytes(Path.Combine(abandoned, Guid.NewGuid().ToString("N") + ".png"), [1]);
using (var reaper = new FrameStore(project)) Check(!Directory.Exists(abandoned), "startup reaper");

void Serve(string test, string[] arguments, Action<Func<int, string, object, JsonElement>> body)
{
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"))
    {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
        WorkingDirectory = project
    };
    foreach (var a in arguments.Concat(["--project", project])) start.ArgumentList.Add(a);
    using var child = Process.Start(start)!;
    try
    {
        JsonElement Request(int id, string method, object parameters)
        {
            child.StandardInput.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
            var line = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            return JsonSerializer.Deserialize<JsonElement>(line!).GetProperty("result");
        }
        Check(Request(1, "initialize", new { protocolVersion = "2025-06-18" }).GetProperty("serverInfo")
            .GetProperty("name").GetString() == "desk-control", test + ": stdio initialize");
        child.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        body(Request);
        child.StandardInput.Close();
        Check(child.WaitForExit(5000) && child.ExitCode == 0, test + ": clean EOF");
    }
    finally
    {
        if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
    }
    Check(!Directory.EnumerateDirectories(root).Any(), test + ": child cleanup");
}
string Text(JsonElement result) => result.GetProperty("content")[0].GetProperty("text").GetString()!;

Serve("default", [], request =>
{
    var names = request(2, "tools/list", new { }).GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString());
    Check(names.SequenceEqual(["pick_target", "screenshot", "scroll", "scroll_to_end", "type", "click", "key", "wait_settled", "status", "end"]), "exact tools");
    var denied = request(3, "tools/call", new { name = "screenshot", arguments = new { inline = true } });
    Check(denied.GetProperty("isError").GetBoolean() && denied.GetProperty("content").GetArrayLength() == 1 &&
        Text(denied).Contains("call pick_target"), "no target, no image");
    var bad = request(4, "tools/call", new { name = "screenshot", arguments = new { hwnd = 0 } });
    Check(bad.GetProperty("isError").GetBoolean(), "arbitrary HWND rejected");
});
Serve("observe-only", ["--observe-only", "--idle-minutes", "5"], request =>
{
    foreach (var (tool, arguments) in new (string, object)[] { ("type", new { text = "a" }), ("click", new { frame_id = "f", x = 1, y = 1 }),
        ("key", new { key = "Enter" }), ("scroll", new { amount = 1 }), ("scroll_to_end", new { }) })
    {
        var refused = request(5, "tools/call", new { name = tool, arguments });
        Check(refused.GetProperty("isError").GetBoolean() && Text(refused).Contains("observe-only"), "observe-only refuses " + tool);
    }
    Check(Text(request(6, "tools/call", new { name = "status", arguments = new { } })).Contains("call pick_target"), "observe-only still observes");
});
var invalid = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"), ["--idle-minutes", "0"])
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })!;
Check(invalid.WaitForExit(5000) && invalid.ExitCode == 2, "invalid idle minutes rejected");

var gate = new PickGate();
var t1 = gate.Begin();
gate.Cancel();
var published = false;
Check(!gate.TryPublish(t1, () => published = true) && !published, "click after stop cannot publish the first pick");
var t2 = gate.Begin();
gate.Cancel();
Check(!gate.TryPublish(t2, () => published = true) && !published, "click after stop cannot publish a replacement pick");
Check(gate.TryPublish(gate.Begin(), () => published = true) && published, "a new pick publishes");

var ident = new Identity(1, 1, "mstsc.exe");
var pinLease = new Lease(() => 0, 1000);
var targetPin = new TargetPin(new Window(77, "c", ident, ident), pinLease);
Action? worker = null;
var injected = 0;
nint focus = 77;
targetPin.StopByChord(77, () => focus, a => worker = a, () => injected++);
focus = 99;
worker!();
Check(pinLease.Reason == "stopped" && injected == 0, "focus change before the worker injects nothing");
focus = 77;
worker!();
Check(injected == 1, "target still foreground injects the release");
targetPin.StopByChord(5, () => 77, a => throw new InvalidOperationException("queued"), () => injected++);
Check(injected == 1, "stop while another window is foreground queues nothing");

long clock = 0;
var ended = 0;
var take = new MouseTakeover(() => clock, () => ended++);
bool Pending() { try { take.ThrowIfPending(); return false; } catch (Refusal) { return true; } }
take.Begin();
take.Feed(true, MouseTakeover.Kind.Click, 10, 10);
take.Feed(true, MouseTakeover.Kind.Move, 500, 500);
Check(take.Count == 0 && !Pending(), "injected events are ignored");
clock = 100_000;
take.Feed(false, MouseTakeover.Kind.Move, 100, 100);
take.Feed(false, MouseTakeover.Kind.Move, 400, 400);
Check(take.Count == 0, "real movement outside an action window is not interference");
take.Begin();
take.Feed(false, MouseTakeover.Kind.Move, 405, 402);
clock += 300;
take.Feed(false, MouseTakeover.Kind.Move, 405, 402);
take.Feed(false, MouseTakeover.Kind.Move, 405, 402);
Check(take.Count == 0 && !Pending(), "moves of zero pixels are ignored");
take.Feed(false, MouseTakeover.Kind.Move, 400, 400);
clock += 100;
take.Feed(false, MouseTakeover.Kind.Move, 405, 402);
Check(take.Count == 0 && !Pending(), "two real moves inside 250 ms are not a takeover");
clock += 300;
take.Feed(false, MouseTakeover.Kind.Move, 400, 400);
Check(take.Count == 0, "moves further apart than 250 ms do not accumulate");
clock += 100;
take.Feed(false, MouseTakeover.Kind.Move, 410, 410);
clock += 100;
take.Feed(false, MouseTakeover.Kind.Move, 420, 420);
Check(take.Count == 1 && Pending() && ended == 0, "three real moves inside 250 ms are a takeover");
calls.Clear();
Input.Injector = batch => { calls.Add(batch); return (uint)batch.Length; };
take.Reset();
clock += 50_000;
take.Begin();
take.Feed(false, MouseTakeover.Kind.Click, 0, 0);
Check(take.Count == 1 && Pending(), "a click interrupts immediately");
take.Begin();
clock += 100;
take.Feed(false, MouseTakeover.Kind.Click, 0, 0);
Check(calls.Count == 0, "takeover aborts the next batch with nothing held");
Check(take.Count == 2 && ended == 1, "second takeover within 10 s ends control");
take.Reset();
clock += 20_000;
take.Begin();
take.Feed(false, MouseTakeover.Kind.Click, 0, 0);
clock += 10;
take.Feed(false, MouseTakeover.Kind.Click, 0, 0);
Check(take.Count == 1 && ended == 1, "events within one gesture count once");
Refuses(() => Input.SendBatch(_ => take.ThrowIfPending(), Typing.Named("enter")), "takeover refuses the next batch", "covered");
clock += 300;
take.Feed(false, MouseTakeover.Kind.Click, 0, 0);
Check(take.Count == 2 && ended == 2, "second click inside the same action tail ends control");
take.Reset();
clock = 200_000;
take.Begin();
take.Feed(false, MouseTakeover.Kind.Wheel, 1, 1);
Check(take.Count == 1 && Pending(), "real wheel is a takeover");
clock += MouseTakeover.RepeatWindowMs + 1;
take.Begin();
take.Feed(false, MouseTakeover.Kind.Click, 1, 1);
Check(take.Count == 2 && ended == 2 && Pending(), "second takeover after 10 s counts as a first");
clock += MouseTakeover.ActionTailMs + 1;
take.Feed(false, MouseTakeover.Kind.Click, 1, 1);
Check(take.Count == 2, "window closes after the tail");
take.Begin();
clock += 1000;
take.Feed(true, MouseTakeover.Kind.Move, 5, 5);
clock += 1000;
take.Feed(false, MouseTakeover.Kind.Click, 5, 5);
Check(take.Count == 3, "injected events extend the window");
{
    var wheelEnded = 0;
    var wt = new MouseTakeover(() => clock, () => wheelEnded++);
    clock += 100_000;
    wt.Begin();
    foreach (var dt in new[] { 0, 40, 40, 40 })
    {
        clock += dt;
        wt.Feed(false, MouseTakeover.Kind.Wheel, 1, 1);
    }
    Check(wt.Count == 1, "wheel events at 0/40/80/120 ms count once");
    clock += 30;
    wt.Feed(false, MouseTakeover.Kind.Click, 1, 1);
    Check(wt.Count == 2 && wheelEnded == 1, "click 30 ms after a wheel is a distinct strike and ends control");
}
{
    // A pick that never publishes (cancelled) must not clear the strike counter; only a published pin does.
    var pickGate = new PickGate();
    var strikes = 0;
    var strikeTake = new MouseTakeover(() => clock, () => strikes++);
    clock += 100_000;
    strikeTake.Begin();
    strikeTake.Feed(false, MouseTakeover.Kind.Click, 0, 0);
    var pickTicket = pickGate.Begin();
    pickGate.Cancel();
    Check(!pickGate.TryPublish(pickTicket, strikeTake.Reset), "cancelled pick does not publish");
    clock += 5_000;
    strikeTake.Begin();
    strikeTake.Feed(false, MouseTakeover.Kind.Click, 0, 0);
    Check(strikeTake.Count == 2 && strikes == 1, "strike state survives a cancelled pick");
    Check(pickGate.TryPublish(pickGate.Begin(), strikeTake.Reset) && strikeTake.Count == 0, "published pick resets strikes");
}
{
    Input.OwnerModifiersHeld = () => false;
    Check(MouseWatcher.IsOurs(Native.LLMHF_INJECTED, Input.Tag), "tagged injected is ours");
    Check(!MouseWatcher.IsOurs(Native.LLMHF_INJECTED, 0), "untagged injected is not ours");
    Check(!MouseWatcher.IsOurs(0, Input.Tag), "tag without injected flag is not ours");
    var tagged = new List<Native.INPUT[]>();
    Input.Injector = b => { tagged.Add(b); return (uint)b.Length; };
    Input.Pointer(_ => { }, 5, 5);
    Input.SendBatch(_ => { }, Typing.Named("shift_enter"));
    Check(tagged.SelectMany(b => b).All(i => (i.type == Native.INPUT_KEYBOARD ? i.u.ki.dwExtraInfo : i.u.mi.dwExtraInfo) == Input.Tag),
        "every mouse and key event is tagged");
    var tc = 100_000L;
    var tt = new MouseTakeover(() => tc, () => { });
    tt.Begin();
    tt.Feed(MouseWatcher.IsOurs(Native.LLMHF_INJECTED, Input.Tag), MouseTakeover.Kind.Click, 1, 1);
    Check(tt.Count == 0, "tagged injected ignored by takeover");
    tt.Feed(MouseWatcher.IsOurs(Native.LLMHF_INJECTED, 0), MouseTakeover.Kind.Click, 1, 1);
    Check(tt.Count == 1, "untagged injected counts as real owner input");

    var plan = Typing.Plan("abcd", "enter", layout);
    var sent = new List<Native.INPUT[]>();
    var sleeps = new List<int>();
    Input.Injector = b => { sent.Add(b); return (uint)b.Length; };
    Typing.Pause = sleeps.Add;
    plan.Send(_ => { });
    Check(sent.Count == 4 && sent.All(b => b.Length == 2 || b.Length == 4) && sleeps.SequenceEqual([15, 15, 15]),
        "one character per batch with 15 ms pacing");

    string Typed(Action<int> gateAt)
    {
        sent.Clear();
        var n = 0;
        try { plan.Send(_ => gateAt(n++)); }
        catch (Refusal e) { return e.Note ?? ""; }
        return "none";
    }
    Check(Typed(i => { if (i == 2) throw new Refusal("focus lost", "covered"); }) == "typed 2 of 4 characters before stopping" && sent.Count == 2,
        "typing aborts mid-string when focus changes");
    Check(Typed(i => { if (i == 1) throw new Refusal("owner interference", "covered"); }).StartsWith("typed 1 of 4"), "typing aborts on takeover pending");
    var stopLease = new Lease(() => time, 1_800_000);
    Check(Typed(i => { if (i == 3) stopLease.Stop(); stopLease.Require(); }).StartsWith("typed 3 of 4"), "typing aborts when the lease stops");

    var held = true;
    Input.OwnerModifiersHeld = () => held;
    sent.Clear();
    Refuses(() => Input.SendBatch(_ => { }, Typing.Named("enter")), "modifier held refuses key", "covered");
    Refuses(() => Input.Pointer(_ => { }, 1, 1), "modifier held refuses click", "covered");
    Check(sent.Count == 0, "nothing injected while a modifier is held");
    var polls = 0;
    Input.OwnerModifiersHeld = () => polls++ >= 2;
    sent.Clear();
    var note = "";
    try { plan.Send(_ => { }); } catch (Refusal e) { note = e.Note ?? ""; }
    Check(sent.Count == 2 && note.StartsWith("typed 2 of 4"), "typing aborts when a modifier becomes held");
    Input.OwnerModifiersHeld = () => false;
    Typing.Pause = Thread.Sleep;
}
Console.WriteLine($"{count} checks passed");
