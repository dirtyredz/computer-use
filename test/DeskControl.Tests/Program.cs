using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using DeskControl;
using DeskControl.Capture;
using DeskControl.Owner;

bool headless = Environment.GetEnvironmentVariable("DESK_TEST_HEADLESS") == "1";
if (headless) Console.WriteLine("Headless run skips live hooks, windows and desktop child smokes.");
if (headless) Input.IsDown = _ => false;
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

using (var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "desk-control.runtimeconfig.json"))))
{
    Check(config.RootElement.GetProperty("runtimeOptions").TryGetProperty("rollForward", out var rollForward) &&
        rollForward.GetString() == "Major", "desk-control.runtimeconfig.json must set rollForward to Major");
}

try { OwnerUi.Component<int>("glow", () => throw new Refusal("capture exclusion failed")); }
catch (Refusal e) { Check(e.Message.StartsWith("glow failed (capture exclusion failed;"), "failing component is named"); }
Check(OwnerUi.Component("mouse watcher", () => 7) == 7, "working component passes through");

long time = 1000;
const long idleMs = Lease.IdleReleaseSeconds * 1000L;
Check(Lease.IdleReleaseSeconds == 60, "idle release is 60 seconds");
var lease = new Lease(() => time, idleMs);
time += idleMs - 1;
lease.Require();
lease.Touch();
time += idleMs - 1;
Check(lease.Reason == null, "action renews the full idle period");
time++;
Refuses(lease.Require, "idle expiry");
Check(lease.Reason == Lease.IdleTimeout, "idle reason");
lease.Touch();
Refuses(lease.Require, "expired lease is not revived");
var stopped = new Lease(() => time, idleMs);
stopped.Stop("locked");
stopped.Stop();
Refuses(stopped.Require, "first revocation wins", "locked");
lease = new Lease(() => time, idleMs);

var screen = new Rectangle(-1920, 0, 3840, 1080);
var region = Frame.Create(screen, new(100, 100, 400, 200), 1);
Check(region.Map(10, 20) == new Point(-1810, 120), "negative-origin monitor: region offset and pixel center");
var scaled = Frame.Create(new(0, 0, 1920, 1080), null, 1);
Check(scaled.Size == new Size(1280, 720) && scaled.Map(640, 360) == new Point(960, 540), "125% DPI screen: downscaled screenshot maps to physical pixels");
Refuses(() => Frame.Create(screen, new(int.MaxValue, 0, 3, 5), 1), "crop overflow");
var changed = new byte[1024];
changed.AsSpan(0, 300).Fill(1);
Check(!ScreenGuard.Stable(new byte[1024], changed), "unstable pixels");

var beacon = StopPill.Placement(new(0, 0, 1920, 1080), 96);
Check(beacon == new Rectangle(854, 13, 212, 40), "Beacon centered on primary with top gap");
Check(StopPill.Placement(new(-1600, -100, 1601, 900), 120) == new Rectangle(-932, -84, 265, 50),
    "Beacon scales size and gap at 125% with monitor offset");
Check(StopPill.Hit(beacon.Size, new(25, 20)) && StopPill.Hit(beacon.Size, new(185, 20)),
    "both status and Stop are clickable");
Check(!StopPill.Hit(beacon.Size, new(2, 2)) && !StopPill.Hit(beacon.Size, new(212, 20))
    && !StopPill.Hit(new(424, 80), new(420, 79)), "Beacon excludes transparent corners and outside edges");
int stopClicks = 0;
var pill = new PillInteraction(() => stopClicks++);
pill.Reset(true);
Check(pill.State == PillState.Rest, "Beacon starts at rest");
pill.Move(true);
Check(pill.State == PillState.Hover, "Beacon hover");
pill.Down(true);
Check(pill.State == PillState.Pressed, "Beacon pressed");
pill.Up(true);
pill.Up(true);
Check(stopClicks == 1 && pill.State == PillState.Hover, "Beacon fires once per click");
pill.Down(true);
pill.Up(false);
Check(stopClicks == 1 && pill.State == PillState.Rest, "release outside cancels Stop");
pill.Down(true);
pill.Reset(false);
pill.Up(true);
Check(stopClicks == 1 && pill.State == PillState.Hidden, "hiding cancels pending Stop");
pill.Reset(true);
pill.Down(true, Input.Tag);
pill.Up(true, Input.Tag);
Check(stopClicks == 1, "pill ignores mouse events tagged as our own injection");
pill.Down(true, 0);
pill.Up(true, 0);
Check(stopClicks == 2, "a normal owner click still stops once");
{
    long pillClock = 1000;
    var realClock = Input.Clock;
    var realInjector = Input.Injector;
    Input.Clock = () => pillClock;
    bool duringBatch = false;
    bool duringHold = false;
    Input.Sleep = _ => duringHold = Input.Injecting;
    int throughCalls = 0;
    bool throughBeforeInject = false;
    Input.ClickThrough = () => throughCalls++;
    Input.Injector = b => { duringBatch = Input.Injecting; throughBeforeInject = throughCalls > 0; return (uint)b.Length; };
    Check(!Input.Injecting, "pill is hit-testable before any agent input");
    Input.Pointer(_ => { }, 10, 10);
    Check(duringBatch && duringHold && throughBeforeInject && throughCalls >= 2, "pill goes click-through before each batch of a click and its hold");
    pillClock += Input.PassthroughTailMs - 1;
    Check(Input.Injecting, "pill stays click-through within the tail");
    pillClock += 1;
    Check(!Input.Injecting, "pill is hit-testable again after the tail");
    Input.ClickThrough = () => { };
    Input.Clock = realClock;
    Input.Injector = realInjector;
}
Check(Lease.StoppedByButton != Lease.OwnerTakeover && Lease.StoppedByButton == "stopped:button", "button stop and owner takeover have distinct reason codes");
using (var rest = StopPill.Render(beacon.Size, PillState.Rest, 0))
using (var pulse = StopPill.Render(beacon.Size, PillState.Rest, 800))
{
    Check(rest.Size == beacon.Size && rest.GetPixel(0, 0).A == 0 && rest.GetPixel(147, 20).A == 255,
        "Beacon renders a solid icon and transparent corners off-screen");
    Check(rest.GetPixel(31, 20) != pulse.GetPixel(31, 20) && rest.GetPixel(147, 20) == pulse.GetPixel(147, 20),
        "Beacon pulse changes the dot halo and leaves Stop steady");
}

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
Refuses(() => Typing.Plan("valid\u0001", "enter"), "bad suffix");
Check(calls.Count == 0, "no prefix sent");
Check(Typing.Plan("a\r\n", "shift_enter").Batches.Last().Length == 4, "shift enter");
Check(Typing.Plan("a\n", "enter").Batches.Last().Length == 2, "explicit enter");
{
    var uni = Typing.Plan("@Aé😀", "enter").Batches;
    Check(uni.Count == 4 && uni.All(b => b.All(i => i.u.ki.wVk == 0 && (i.u.ki.dwFlags & Native.KEYEVENTF_UNICODE) != 0 &&
        (i.u.ki.dwFlags & Native.KEYEVENTF_SCANCODE) == 0 && i.u.ki.dwExtraInfo == Input.Tag)) &&
        uni[0].Length == 2 && uni[0][0].u.ki.wScan == '@' && (uni[0][1].u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0 &&
        uni[1][0].u.ki.wScan == 'A' && uni[2][0].u.ki.wScan == 0xE9 && uni[3].Length == 4, "text is Unicode events, no Shift or VK, pair in one batch");
    Check(Typing.Plan("\t", "enter").Batches.Single().Length == 2, "tab stays a key");
    var cs = Typing.Chord("ctrl+s");
    Check(cs.Select(i => i.u.ki.wScan).SequenceEqual(new ushort[] { 0x1D, Input.ScanOf(0x53), Input.ScanOf(0x53), 0x1D }) &&
        cs.All(i => i.u.ki.wVk == 0 && (i.u.ki.dwFlags & Native.KEYEVENTF_SCANCODE) != 0 && i.u.ki.dwExtraInfo == Input.Tag) &&
        cs.Select(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0).SequenceEqual([false, false, true, true]), "ctrl+s one batch down/up order");
    var css = Typing.Chord("Ctrl+Shift+S");
    Check(css.Select(i => i.u.ki.wScan).SequenceEqual(new ushort[] { 0x1D, 0x2A, Input.ScanOf(0x53), Input.ScanOf(0x53), 0x2A, 0x1D }) &&
        css.Select(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0).SequenceEqual([false, false, false, true, true, true]), "ctrl+shift+s order, mods released reversed");
    var at = Typing.Chord("alt+Tab");
    Check(at.Length == 4 && at[0].u.ki.wScan == 0x38 && at[1].u.ki.wScan == 15 && at[3].u.ki.wScan == 0x38, "alt+Tab uses the named key");
    Check(Typing.Chord("ctrl+F5")[1].u.ki.wScan == Input.ScanOf(0x74), "function key chord");
    Check(Typing.Chord("Enter").Length == 2 && Typing.Chord("shift_enter").Length == 4, "single named keys unchanged");
    ushort SlashVk = (ushort)(Native.VkKeyScanEx('/', Native.GetKeyboardLayout(0)) & 0xFF);
    Check(Typing.Chord("/").Select(i => i.u.ki.wScan).SequenceEqual(new ushort[] { Input.ScanOf(SlashVk), Input.ScanOf(SlashVk) })
        && Typing.Chord("/").All(i => i.u.ki.wVk == 0 && (i.u.ki.dwFlags & Native.KEYEVENTF_SCANCODE) != 0), "slash key is sent as two scan-code events");
    Check(Typing.Chord("shift+/").Length == 4 && Typing.Chord("ctrl+/").Length == 4, "punctuation is allowed as the last chord key");
    Check(Typing.Chord("`").Length == 2, "backtick key");
    Refuses(() => Typing.Chord("?"), "punctuation that needs Shift is refused");
    Refuses(() => Typing.Chord("+"), "plus is not a key name");
    Refuses(() => Typing.Chord("win+x"), "win chord refused");
    Refuses(() => Typing.Chord("ctrl+win+x"), "win in chord refused");
    Refuses(() => Typing.Chord("ctrl+nope"), "unknown chord key refused");
    Refuses(() => Typing.Chord("ctrl+"), "empty chord key refused");
    Refuses(() => Typing.Chord("ctrl+ctrl+s"), "duplicate modifier refused");
    Refuses(() => Typing.Chord("ctrl+shift_enter"), "shift_enter not chordable");
    Refuses(() => Typing.Chord("nope"), "unknown key refused");
    Input.OwnerModifiersHeld = () => true;
    Refuses(() => Input.SendBatch(_ => { }, Typing.Chord("ctrl+s")), "owner modifiers refuse chords", "covered");
    Input.OwnerModifiersHeld = () => false;
}
{
    var held = Typing.Chord("ctrl+shift+s");
    Input.Injector = batch => { calls.Add(batch); return calls.Count == 1 ? 4u : (uint)batch.Length; };
    Refuses(() => Input.SendBatch(_ => { }, held), "short ctrl+shift+s");
    Check(calls.Count == 2 && calls[1].Length == 2 && calls[1][0].u.ki.wScan == 0x2A && calls[1][1].u.ki.wScan == 0x1D &&
        calls[1].All(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0), "cut chord releases shift then ctrl only");
    calls.Clear();
    Input.Injector = batch => { calls.Add(batch); return calls.Count == 1 ? (uint)batch.Length - 1 : (uint)batch.Length; };
}
Refuses(() => Input.SendBatch(_ => { }, Typing.Named("shift_enter")), "short chord");
Check(calls.Count == 2 && calls[1].Length == 1 && calls[1][0].u.ki.wScan == 42 &&
    (calls[1][0].u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0, "release held Shift only");
calls.Clear();
Input.Sleep = _ => { };
Input.Injector = batch => { calls.Add(batch); return calls.Count == 2 ? 0u : (uint)batch.Length; };
Refuses(() => Input.Pointer(_ => { }, 1, 1), "short click");
Check(calls.Count == 3 && (calls[2][0].u.mi.dwFlags & Native.MOUSEEVENTF_LEFTUP) != 0, "release button");
calls.Clear();
{
    var order = new List<string>();
    Input.Sleep = ms => order.Add("sleep" + ms);
    Input.Injector = batch => { order.Add((batch.Last().u.mi.dwFlags & Native.MOUSEEVENTF_LEFTDOWN) != 0 ? "down" : "up"); return (uint)batch.Length; };
    Input.Pointer(_ => { }, 2, 2);
    Check(Input.ClickHoldMs >= 66 && order.SequenceEqual(["down", "sleep" + Input.ClickHoldMs, "up"]), "click holds the button between down and up");
    foreach (var (btn, downFlag, upFlag) in new[] { (MouseButton.Right, Native.MOUSEEVENTF_RIGHTDOWN, Native.MOUSEEVENTF_RIGHTUP), (MouseButton.Middle, Native.MOUSEEVENTF_MIDDLEDOWN, Native.MOUSEEVENTF_MIDDLEUP) })
    {
        order.Clear();
        var flags = new List<uint>();
        Input.Sleep = ms => order.Add("sleep" + ms);
        Input.Injector = batch => { order.Add((batch.Last().u.mi.dwFlags & downFlag) != 0 ? "down" : "up"); flags.AddRange(batch.Select(i => i.u.mi.dwFlags & 0x7F)); return (uint)batch.Length; };
        Input.Pointer(_ => { }, 2, 2, 0, btn);
        Check(order.SequenceEqual(["down", "sleep" + Input.ClickHoldMs, "up"]) &&
            flags.SequenceEqual([Native.MOUSEEVENTF_MOVE, downFlag, upFlag]), btn + " click: move, down, hold, up with its own flags");
    }
    Input.Sleep = _ => { };
}
Check(new[] { "Escape", "esc", "escape" }.All(k => Typing.Chord(k) is [{ u.ki.wScan: 1 }, { u.ki.wScan: 1 }] && Typing.Chord(k)[1].u.ki.dwFlags == (Native.KEYEVENTF_SCANCODE | Native.KEYEVENTF_KEYUP)), "Escape and esc are named keys");
Input.Injector = batch => { calls.Add(batch); return 1; };
Input.ReleaseStopModifiers();
Check(calls.Select(c => c.Length).SequenceEqual([3, 2, 1]) &&
    calls.SelectMany(c => c).All(i => (i.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0), "retry outstanding releases only");
calls.Clear();
Input.Injector = batch => { calls.Add(batch); return (uint)batch.Length; };
Input.Pointer(_ => { }, 10, 11, 3);
Check(calls.Single().Length == 2 && (calls[0][0].u.mi.dwFlags & 1) != 0 &&
    (calls[0][1].u.mi.dwFlags & 0x800) != 0 && (int)calls[0][1].u.mi.mouseData == -360, "park then wheel down");

var stopSession = new Session(new Lease(() => time, idleMs));
var released = 0;
stopSession.StopByChord(a => a(), () => released++);
Check(stopSession.Lease.Reason == "stopped" && released == 1, "stop chord ends the session and releases the owner's modifiers");
Session.Desktop();
Check(true, "input desktop available");
var takeSession = new Session(new Lease(() => time, idleMs));
var takeEnded = new MouseTakeover(() => time, () => takeSession.Lease.Stop(Lease.OwnerTakeover));
takeEnded.Begin();
takeEnded.Feed(false, MouseTakeover.Kind.Click, 1, 1);
time += 1000;
takeEnded.Begin();
takeEnded.Feed(false, MouseTakeover.Kind.Click, 1, 1);
Refuses(takeSession.Lease.Require, "second takeover ends control", "lost");
Input.OwnerModifiersHeld = () => true;
Refuses(() => Input.SendBatch(_ => { }, Typing.Named("enter")), "owner modifiers refuse input", "covered");
Input.OwnerModifiersHeld = () => false;

LockKeys.Reader = () => new(true, false, false);
Refuses(() => LockKeys.RequireCapsOff(false), "CapsLock refuses typing", "ok");
LockKeys.RequireCapsOff(true);
LockKeys.Reader = () => new(false, true, true);
LockKeys.RequireCapsOff(false);
Check(true, "CapsLock override and off pass");
var typeSchema = Catalog.All.Single(t => t.name == "type").inputSchema;
Check(Catalog.Valid(typeSchema, JsonSerializer.SerializeToElement(new { text = "a", allowCapsLock = true })) &&
    !Catalog.Valid(typeSchema, JsonSerializer.SerializeToElement(new { text = "a", allowCapsLock = "yes" })), "allowCapsLock is boolean");

if (!headless)
using (var watcher = new StopWatcher(() => { }))
{
    watcher.Reinstall();
    for (int i = 0; i < 50 && watcher.Installs < 2; i++) Thread.Sleep(20);
    Check(watcher.Installs == 2, "stop hook re-installs on top");
}

var project = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, ".tmp", "test-" + Guid.NewGuid().ToString("N"))).FullName;
HoldTests.Run(Directory.CreateDirectory(Path.Combine(project, "hold")).FullName, Check);
InputGuardTests.Run(Directory.CreateDirectory(Path.Combine(project, "input-guard")).FullName, Check, headless);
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

{
    int attempts = 0;
    bool fails = true;
    var guard = new CleanupGuard(() => { attempts++; if (fails) throw new IOException("locked"); });
    Check(guard.Recover() && attempts == 0, "no failed purge, nothing to retry");
    guard.Run(() => throw new IOException("locked"));
    Check(!guard.Recover() && attempts == 1, "call refused while the retry still fails");
    fails = false;
    Check(guard.Recover() && attempts == 2, "next call retries the purge and recovers");
    Check(guard.Recover() && attempts == 2, "recovered flag stays cleared");
}
using (var locked = new FrameStore(project))
{
    var held = locked.Save([1]);
    using (File.Open(held, FileMode.Open, FileAccess.Read, FileShare.None))
        try { locked.Purge(); throw new InvalidOperationException("purge of a locked frame succeeded"); } catch (IOException) { Check(true, "locked frame fails the purge"); }
    locked.Purge();
    Check(!File.Exists(held), "a retried purge deletes the frame that failed");
}
if (!headless)
{
    int purges = 0;
    using var owner = new OwnerUi(() => purges++);
    var first = owner.Begin(() => new Lease(() => time, idleMs));
    Check(owner.Begin(() => new Lease(() => time, idleMs)) == first && purges == 0, "live session is reused without a purge");
    first.Lease.Stop();
    var second = owner.Begin(() => new Lease(() => time, idleMs));
    Check(second != first && purges == 1, "starting control after a stop purges the stopped session's frames");
}
if (!headless)
{
    long leaseClock = 0;
    using var owner = new OwnerUi(() => { });
    var first = owner.Begin(() => new Lease(() => leaseClock, 1000));
    first.Lease.Stop(Lease.OwnerTakeover);
    var afterTakeover = owner.Begin(() => new Lease(() => leaseClock, 1000));
    Check(afterTakeover != first && afterTakeover.Lease.Reason == null, "next call after a takeover stop starts a new session");
    leaseClock = 2000;
    try { afterTakeover.Lease.Require(); } catch (Refusal) { }
    Check(afterTakeover.Lease.Reason == Lease.IdleTimeout, "idle timeout stops the session");
    var afterIdle = owner.Begin(() => new Lease(() => leaseClock, 1000));
    Check(afterIdle != afterTakeover && afterIdle.Lease.Reason == null, "next call after an idle timeout starts a new session");
}

if (!headless)
{
    using var failing = new OwnerUi(() => { }, null, _ => false);
    Check(failing.Alive && !failing.CaptureExcluded, "failed capture exclusion: owner UI still starts, capture_exclusion=false");
    using var working = new OwnerUi(() => { }, null, _ => true);
    Check(working.CaptureExcluded, "successful capture exclusion reports capture_exclusion=true");
}
if (!headless)
{
    // Real windows: the pill lives on the owner UI thread, the agent injects from this thread (a different one).
    using var owner = new OwnerUi(() => { });
    owner.Begin(() => new Lease(() => Environment.TickCount64, 600_000));
    var pillWnd = owner.PillHandle;
    var rect = default(Native.RECT);
    nint Root(nint h) => Native.GetAncestor(h, 2);
    nint HitAtCenter() => Root(Native.WindowFromPoint(new Native.POINT { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 }));
    bool WaitFor(Func<bool> done) { for (int i = 0; i < 100 && !done(); i++) Thread.Sleep(20); return done(); }
    Check(WaitFor(() => Native.GetWindowRect(pillWnd, out rect) && Native.IsWindowVisible(pillWnd) && HitAtCenter() == pillWnd), "pill is the topmost window at its center for the owner");
    var pillPoint = new Native.POINT { X = (rect.Left + rect.Right) / 2, Y = (rect.Top + rect.Bottom) / 2 };
    Check(WindowProbe.Read(pillPoint)?.Identity.Process == (uint)Environment.ProcessId, "native hit test identifies the local pill process");
    var realInjector = Input.Injector;
    var realSleep = Input.Sleep;
    nint during = 0;
    Input.Sleep = Thread.Sleep;
    Input.Injector = b => { if (during == 0) during = HitAtCenter(); return (uint)b.Length; };
    Input.Pointer(_ => { }, (rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
    Check(during != 0 && during != pillWnd, "agent click under the pill does not hit the pill window");
    Input.Injector = realInjector;
    Input.Sleep = realSleep;
    Check(WaitFor(() => HitAtCenter() == pillWnd), "pill is hit-testable again after the tail");
}

Action<string> Raw = _ => { };
Func<string?> ReadRaw = () => null;
void Serve(string test, string[] arguments, Action<Func<int, string, object, JsonElement>> body)
{
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"))
    {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
        WorkingDirectory = project
    };
    foreach (var a in arguments.Concat(["--project", project])) start.ArgumentList.Add(a);
    using var child = Process.Start(start)!;
    Raw = child.StandardInput.WriteLine;
    ReadRaw = () => child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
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

string[] expectedTools = ["pick_target", "screenshot", "scroll", "scroll_to_end", "type", "click", "key", "hold", "wait_settled", "status", "release", "end"];
if (!headless) Serve("default", [], request =>
{
    var names = request(2, "tools/list", new { }).GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString());
    Check(names.SequenceEqual(expectedTools), "exact tools");
    var denied = request(3, "tools/call", new { name = "screenshot", arguments = new { scale = 0.1 } });
    Check(denied.GetProperty("content").GetArrayLength() == 1 &&
        Text(denied).Contains("path") && !denied.GetProperty("isError").GetBoolean(), "screenshot works with no pick");
    var bad = request(4, "tools/call", new { name = "screenshot", arguments = new { hwnd = 0 } });
    Check(bad.GetProperty("isError").GetBoolean(), "arbitrary HWND rejected");
    var badButton = request(5, "tools/call", new { name = "click", arguments = new { x = 1, y = 1, button = "back" } });
    Check(badButton.GetProperty("isError").GetBoolean(), "click: unknown button refused");
});
if (!headless) Serve("end", [], request =>
{
    bool Ok(int id, string tool, object args) => !request(id, "tools/call", new { name = tool, arguments = args }).GetProperty("isError").GetBoolean();
    Check(Ok(30, "screenshot", new { scale = 0.1 }), "end: screenshot before end");
    var ended = request(31, "tools/call", new { name = "end", arguments = new { } });
    Check(Text(ended).Contains("\"ended\":true"), "end: reports ended");
    Check(Ok(32, "status", new { }), "end: status after end starts a new session");
    Check(Ok(33, "screenshot", new { scale = 0.1 }), "end: screenshot after end saves frames again");
    request(34, "tools/call", new { name = "end", arguments = new { } });
    request(35, "tools/call", new { name = "end", arguments = new { } });
    Check(Ok(36, "pick_target", new { }), "end: pick_target after repeated end works");
});
if (!headless) Serve("cancel", [], request =>
{
    bool Shot(int id) => !request(id, "tools/call", new { name = "screenshot", arguments = new { scale = 0.1 } }).GetProperty("isError").GetBoolean();
    string Cancel(int id) => JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "notifications/cancelled", @params = new { requestId = id } });
    Check(Shot(20), "baseline call works");
    Raw(Cancel(20));
    Raw(Cancel(9999));
    Check(Shot(21) && Shot(22), "cancel of a finished or unknown request does nothing");
    child_cancel_inflight();
    Check(Shot(24) && Shot(25), "calls after a cancelled in-flight request still work");

    void child_cancel_inflight()
    {
        Raw(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 23, method = "tools/call", @params = new { name = "screenshot", arguments = new { scale = 0.1 } } }));
        Raw(Cancel(23));
        Check(ReadRaw() != null, "cancelled in-flight request is answered");
    }
});
var invalid = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"), ["--idle-seconds", "0"])
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true })!;
Check(invalid.WaitForExit(5000) && invalid.ExitCode == 2, "invalid idle seconds rejected");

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

    var plan = Typing.Plan("abcd", "enter");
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
    var stopLease = new Lease(() => time, idleMs);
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
{
    using var parityStore = new FrameStore(project);
    using var parityTools = new Tools(parityStore, TimeSpan.FromMinutes(30), false);
    var handler = new McpServer(parityTools);
    Check(handler.Handle("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""").Result!.Contains("Initialize first"), "Handle: tools/list before initialize is refused");
    var init = JsonSerializer.Deserialize<JsonElement>(handler.Handle("""{"jsonrpc":"2.0","id":2,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""").Result!);
    Check(init.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString() == "desk-control" && init.GetProperty("id").GetInt32() == 2, "Handle: initialize");
    Check(handler.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}""").Result == null, "Handle: notification has no reply");
    var list = JsonSerializer.Deserialize<JsonElement>(handler.Handle("""{"jsonrpc":"2.0","id":3,"method":"tools/list"}""").Result!);
    var names = list.GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString());
    Check(names.SequenceEqual(expectedTools), "Handle: tools/list");
    Check(handler.Handle("{bad").Result!.Contains("-32700"), "Handle: parse error");
    handler.Shutdown();
}
if (!headless)
{
    var ownerStoppedField = typeof(Tools).GetField("ui", BindingFlags.NonPublic | BindingFlags.Instance)!;
    string StatusAfterStop(bool sticky)
    {
        using var stickyStore = new FrameStore(project);
        using var stickyTools = new Tools(stickyStore, TimeSpan.FromMinutes(30), false) { StickyOwnerStop = sticky };
        var none = JsonSerializer.SerializeToElement(new { });
        stickyTools.Call("status", none, CancellationToken.None);
        ((OwnerUi)ownerStoppedField.GetValue(stickyTools)!).StopPressed();
        return JsonSerializer.Serialize(stickyTools.Call("status", none, CancellationToken.None));
    }
    Check(StatusAfterStop(true).Contains("owner stopped control"), "sticky stop: next session is refused in HTTP mode");
    Check(!StatusAfterStop(false).Contains("owner stopped control"), "stdio mode: next call after Stop starts a new session");
}
if (!headless)
{
    var tokenPath = Path.Combine(project, "token.txt");
    File.WriteAllText(tokenPath, "s3cret-token\n");
    int port;
    using (var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
    {
        probe.Start();
        port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
    }
    var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "desk-control.exe"))
        { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = project };
    foreach (var a in new[] { "--http", port.ToString(), "--token-file", tokenPath, "--project", project }) start.ArgumentList.Add(a);
    using var child = Process.Start(start)!;
    using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) };
    var url = $"http://127.0.0.1:{port}/mcp";
    System.Net.Http.HttpRequestMessage Post(string path, string? token, string body) => new(System.Net.Http.HttpMethod.Post, $"http://127.0.0.1:{port}{path}")
    {
        Content = new System.Net.Http.StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        Headers = { Authorization = token == null ? null : new("Bearer", token) }
    };
    try
    {
        const string initialize = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""";
        var up = false;
        for (int i = 0; i < 50 && !up; i++)
        {
            try { up = (int)client.Send(Post("/mcp", null, initialize)).StatusCode == 401; }
            catch (System.Net.Http.HttpRequestException) { Thread.Sleep(100); }
        }
        Check(up, "http: no token is 401");
        Check((int)client.Send(Post("/mcp", "wrong", initialize)).StatusCode == 401, "http: wrong token is 401");
        var ok = client.Send(Post("/mcp", "s3cret-token", initialize));
        Check((int)ok.StatusCode == 200 && ok.Content.ReadAsStringAsync().Result.Contains("desk-control"), "http: initialize with token");
        Check((int)client.Send(Post("/mcp", "s3cret-token", """{"jsonrpc":"2.0","method":"notifications/initialized"}""")).StatusCode == 202, "http: notification is 202");
        var tools = client.Send(Post("/mcp", "s3cret-token", """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")).Content.ReadAsStringAsync().Result;
        Check(tools.Contains("pick_target") && tools.Contains("screenshot"), "http: tools/list");
        var shot = client.Send(Post("/mcp", "s3cret-token", """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"screenshot","arguments":{"scale":0.1}}}""")).Content.ReadAsStringAsync().Result;
        Check(shot.Contains("target_state") && shot.Contains("ok"), "http: screenshot call");
        var get = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, url) { Headers = { Authorization = new("Bearer", "s3cret-token") } };
        Check((int)client.Send(get).StatusCode == 405, "http: GET is 405");
        Check((int)client.Send(Post("/stop", null, "")).StatusCode == 401 && !child.HasExited, "http: /stop without token is refused");
        Check((int)client.Send(Post("/stop", "s3cret-token", "")).StatusCode == 200, "http: /stop accepted");
        Check(child.WaitForExit(8000) && child.ExitCode == 0, "http: clean exit after /stop");
    }
    finally
    {
        if (!child.HasExited) { child.Kill(); child.WaitForExit(); }
    }
    Check(!Directory.EnumerateDirectories(root).Any(), "http: cleanup after /stop leaves no frames");
}
Console.WriteLine($"{count} checks passed");
