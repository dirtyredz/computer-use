using System.Text.Json;
using DeskControl;
using DeskControl.Capture;
using DeskControl.Owner;

internal static class HoldTests
{
    public static void Run(string project, Action<bool, string> check)
    {
        var saved = (Input.Injector, Input.ClickThrough, Input.OwnerModifiersHeld, Input.Clock, HoldRunner.Now, HoldRunner.Wait, HoldRunner.Exiting, Input.IsDown);
        try
        {
            Exercise(project, check);
            StuckRelease(project, check);
        }
        finally
        {
            (Input.Injector, Input.ClickThrough, Input.OwnerModifiersHeld, Input.Clock, HoldRunner.Now, HoldRunner.Wait, HoldRunner.Exiting, Input.IsDown) = saved;
        }
    }

    static void StuckRelease(string project, Action<bool, string> check)
    {
        var sent = new List<Native.INPUT>();
        var down = new HashSet<int>();
        Input.ClickThrough = _ => { };
        Input.Injector = batch => { sent.AddRange(batch); return (uint)batch.Length; };
        Input.IsDown = down.Contains;
        var args = JsonSerializer.SerializeToElement(new { });
        using var store = new FrameStore(project);
        void NewSession(bool observeOnly = false)
        {
            var owner = new TestOwner();
            using var tools = new Tools(store, TimeSpan.FromMinutes(1), observeOnly) { CreateOwnerUi = (_, _) => owner };
            tools.Call("status", args, default);
            tools.Call("status", args, default);
        }

        NewSession();
        check(sent.Count == 0, "new lease injects nothing when nothing reads down");
        down.UnionWith([0x01, 0x04, 'W', 0x26, 0x10]);
        NewSession(observeOnly: true);
        check(sent.Count == 0, "observe-only lease injects nothing");
        NewSession();
        const uint up = Native.KEYEVENTF_SCANCODE | Native.KEYEVENTF_KEYUP;
        check(sent.Count == 4 && sent.All(i => i.type == Native.INPUT_MOUSE
                ? i.u.mi.dwExtraInfo == Input.Tag : i.u.ki.dwExtraInfo == Input.Tag) &&
            sent.Take(2).Select(i => i.u.mi.dwFlags).SequenceEqual([Native.MOUSEEVENTF_LEFTUP, Native.MOUSEEVENTF_MIDDLEUP]) &&
            sent.Skip(2).Select(i => (i.u.ki.wScan, i.u.ki.dwFlags)).SequenceEqual(
                [(Input.ScanOf(0x26), up | Native.KEYEVENTF_EXTENDEDKEY), (Input.ScanOf('W'), up)]),
            "new lease releases only what reads down, once");
    }

    static void Exercise(string project, Action<bool, string> check)
    {
        var owner = new TestOwner();
        var events = new List<(long Time, Native.INPUT Input)>();
        var attempts = new List<int>();
        var captures = new List<int>();
        Func<int, int, int> accept = (_, size) => size;
        Action tick = () => { };
        bool modifier = false, throwProbe = false, tailClosed = false;
        int pointerChecks = 0;
        Input.Clock = HoldRunner.Now = () => owner.Time;
        bool through = false;
        Input.ClickThrough = on => through = on;
        Input.OwnerModifiersHeld = () => modifier;
        Input.Injector = batch =>
        {
            attempts.Add(batch.Length);
            int sent = accept(attempts.Count, batch.Length);
            events.AddRange(batch.Take(sent).Select(i => (owner.Time, i)));
            return (uint)sent;
        };
        HoldRunner.Wait = ms =>
        {
            if (ms is < 1 or > 25) throw new InvalidOperationException("invalid hold poll interval");
            owner.Time += ms;
            if (!Input.Injecting) tailClosed = true;
            through = Input.Injecting; // the pill's own refresh timer
            tick();
        };

        static InputWindow Window(int id, string process) => new(new(id, 1, 1), "", [new(process, "", "")]);
        var local = Window(1, "game.exe");
        var remote = Window(2, "mstsc.exe");
        var pill = Window(9, "desk-control.exe");
        var foreground = local;
        var pointer = local;
        using var store = new FrameStore(project);
        using var tools = new Tools(store, TimeSpan.FromMinutes(1), false)
        {
            CreateOwnerUi = (_, _) => owner,
            ProbeWindow = point =>
            {
                if (throwProbe) throw new IOException();
                if (point == null) return foreground;
                pointerChecks++;
                return through ? pointer : pill; // the Stop pill covers the point unless click-through
            },
            CaptureBitmap = () =>
            {
                captures.Add(events.Count);
                var size = ScreenCapture.Bounds.Size;
                return new Bitmap(size.Width, size.Height);
            },
        };
        JsonElement Call(object args, CancellationToken token = default) =>
            JsonSerializer.SerializeToElement(tools.Call("hold", JsonSerializer.SerializeToElement(args), token));
        static bool Failed(JsonElement reply) => reply.GetProperty("isError").GetBoolean();
        void Reset()
        {
            owner.Time = 0;
            var session = owner.Begin(() => new Lease(() => owner.Time, 60000));
            session.LatestFrame = Frame.Create(ScreenCapture.Bounds, null, 1, local.Identity);
            events.Clear();
            attempts.Clear();
            captures.Clear();
            tick = () => { };
            accept = (_, size) => size;
            foreground = pointer = local;
            modifier = throwProbe = tailClosed = through = false;
            pointerChecks = 0;
        }
        object Mouse(string button = "left") => new { button, x = 1, y = 1, frame_id = owner.Current!.LatestFrame!.Id, duration_ms = 700 };
        var walk = new { key = "W", duration_ms = 3000, during = new { key = "D", after_ms = 1000, duration_ms = 1000 }, inline = true };
        var both = new { key = "W", duration_ms = 500, during = new { key = "D", after_ms = 0, duration_ms = 500 } };
        bool Keys(string order) => events.Count == order.Length && events.Select((e, i) =>
            e.Input.type == Native.INPUT_KEYBOARD && e.Input.u.ki.dwExtraInfo == Input.Tag &&
            e.Input.u.ki.wScan == Input.ScanOf(char.ToUpperInvariant(order[i])) &&
            e.Input.u.ki.dwFlags == (Native.KEYEVENTF_SCANCODE | (char.IsLower(order[i]) ? Native.KEYEVENTF_KEYUP : 0))).All(ok => ok);

        Reset();
        using (var observe = new Tools(new FrameStore(project), TimeSpan.FromMinutes(1), true))
            check(JsonSerializer.Serialize(observe.Call("hold", JsonSerializer.SerializeToElement(walk), default)).Contains("observe-only")
                && attempts.Count == 0, "hold respects observe-only");
        string id = owner.Current!.LatestFrame!.Id;
        foreach (object bad in new object[]
        {
            new { duration_ms = 1 }, new { key = "F", duration_ms = 0 }, new { key = "F", duration_ms = 10001 },
            new { key = "F", duration_ms = 1.5 }, new { key = "ctrl", duration_ms = 5 },
            new { key = "ctrl+s", duration_ms = 5 }, new { key = "shift_enter", duration_ms = 5 },
            new { key = "F", duration_ms = 5, x = 1 }, new { key = "F", duration_ms = 5, button = "left" },
            new { button = "left", duration_ms = 5, x = 1, y = 1 }, Mouse("back"),
            new { button = "left", duration_ms = 5, x = 0, y = -1, frame_id = id },
            new { button = "left", duration_ms = 5, x = 1280, y = 0, frame_id = id },
            new { button = "left", duration_ms = 5, x = 1, y = 1, frame_id = "old" },
            new { key = "esc", duration_ms = 5, during = new { key = "Escape", after_ms = 0, duration_ms = 1 } },
            new { key = "W", duration_ms = 5, during = new { key = "ctrl+D", after_ms = 0, duration_ms = 1 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = -1, duration_ms = 1 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = 5, duration_ms = 1 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = int.MaxValue, duration_ms = 1 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = 0, duration_ms = 0 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = 0 } },
            new { key = "W", duration_ms = 5, during = new { key = "D", after_ms = 0, duration_ms = 1, during = both } },
        }) check(Failed(Call(bad)) && attempts.Count == 0, "hold rejects before delivery " + bad);

        foreach (var (key, duration) in new[] { ("F", 700), ("W", 1), ("A", 10000), ("S", 47), ("D", 25) })
        {
            Reset();
            check(!Failed(Call(new { key, duration_ms = duration })) && Keys(key + key.ToLowerInvariant())
                && events[1].Time == duration, key + " single sustained scan-code hold");
        }
        Reset();
        check(!Failed(Call(new { key = "Up", duration_ms = 50 })) && events.Count == 2 &&
            events.All(e => (e.Input.u.ki.dwFlags & Native.KEYEVENTF_EXTENDEDKEY) != 0), "hold retains extended flag");
        Reset();
        var result = Call(walk);
        check(!Failed(result) && Keys("WDdw") && events.Select(e => e.Time).SequenceEqual([0L, 1000, 2000, 3000])
            && captures.Count > 0 && captures.All(n => n == 4) && result.GetProperty("content").GetArrayLength() == 2,
            "diagonal walk releases before inline capture");
        Reset();
        var opened = Window(5, "menu.exe");
        accept = (n, size) =>
        {
            if (n == 4) foreground = opened;
            return size;
        };
        result = Call(walk);
        check(!Failed(result) && Keys("WDdw") && result.GetProperty("content").GetArrayLength() == 2 &&
            owner.Current!.LatestFrame!.Foreground == opened.Identity, "window opened by the release is returned as a frame");
        foreach (var (button, down, up) in new[] { ("left", 2u, 4u), ("right", 8u, 16u), ("middle", 32u, 64u) })
        {
            Reset();
            check(!Failed(Call(Mouse(button))) && events.Count == 3 && events[2].Time == 700 && tailClosed &&
                events.All(e => e.Input.u.mi.dwExtraInfo == Input.Tag) && pointerChecks >= 28 &&
                events.Select(e => e.Input.u.mi.dwFlags & 127).SequenceEqual([1u, down, up]) &&
                captures.First() == 3 && !through, button + " hold polls pointer and leaves Stop clickable");
        }

        Reset();
        tick = () => { if (!Input.Injecting) pointer = remote; };
        var covered = Call(Mouse());
        check(Failed(covered) && covered.ToString().Contains("remote desktop") && events.Count == 3 &&
            events[2].Time == Input.PassthroughTailMs && captures.Count == 0 && !through,
            "blocked window beneath Stop releases the button and leaves Stop clickable");

        Reset();
        var mouseWalk = new { button = "left", x = 1, y = 1, frame_id = owner.Current!.LatestFrame!.Id, duration_ms = 700,
            during = new { key = "F", after_ms = 50, duration_ms = 600 } };
        check(!Failed(Call(mouseWalk)) && events.Select(e => e.Time).SequenceEqual([0L, 0, 50, 650, 700]) &&
            events[2].Input.u.ki.wScan == Input.ScanOf('F') && (events[3].Input.u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0 &&
            (events[4].Input.u.mi.dwFlags & Native.MOUSEEVENTF_LEFTUP) != 0, "timed key during a mouse hold");

        void Interrupted(Action change, string reason, object? request = null)
        {
            tick = change;
            var reply = Call(request ?? walk);
            check(Failed(reply) && reply.ToString().Contains(reason) && events.Count == (request == null ? 2 : 3)
                && captures.Count == 0 && (request != null || Keys("Ww")), "hold cleanup on " + reason);
            Reset();
        }
        Reset();
        Interrupted(() => modifier = true, "modifier");
        Interrupted(() => throwProbe = true, "operation failed");
        Interrupted(() => throw new IOException(), "operation failed");
        Interrupted(() => foreground = Window(2, "game.exe"), "screenshot");
        Interrupted(() => foreground = remote, "remote desktop");
        Interrupted(() => pointer = remote, "remote desktop", Mouse());
        Interrupted(() => foreground = Window(3, "LogonUI.exe"), "credential");
        Interrupted(() => owner.Time = 2500, "missed during");
        Interrupted(() => owner.Current!.Lease.Stop(Lease.StoppedByButton), Lease.StoppedByButton);
        Interrupted(() => owner.Time = 60001, Lease.IdleTimeout);
        tick = () =>
        {
            if (owner.Time != 1500) return;
            for (int x = 0; x <= MouseTakeover.MoveBurst; x++) owner.Takeover.Feed(false, MouseTakeover.Kind.Move, x, 1);
        };
        check(Call(walk).ToString().Contains("owner interference") && Keys("WDdw") && events.Last().Time == 1500,
            "takeover remains active past the action tail");
        tick = () => owner.Takeover.Feed(false, MouseTakeover.Kind.Click, 1, 1);
        check(Failed(Call(walk)) && owner.Current!.Lease.Reason == Lease.OwnerTakeover, "second takeover ends control");

        Reset();
        tick = () => { if (owner.Time == 700) foreground = Window(2, "game.exe"); };
        var late = Call(new { key = "F", duration_ms = 700 });
        check(Failed(late) && late.ToString().Contains("screenshot") && Keys("Ff") && captures.Count == 0,
            "focus change during the final wait releases once and refuses");

        Reset();
        accept = (_, _) => 1;
        check(Failed(Call(Mouse())) && attempts.Count == 1 && events.Count == 1, "move-only delivery needs no button up");
        Reset();
        accept = (n, size) => n == 2 ? 0 : size;
        check(Failed(Call(both)) && Keys("Ww"), "missed secondary down releases primary only");
        Reset();
        accept = (_, _) => 1;
        check(!Failed(Call(both)) && Keys("WDdw") && attempts.SequenceEqual([1, 1, 2, 1]), "retry only unsent release suffix");
        Reset();
        accept = (n, size) => n >= 3 ? 0 : size;
        check(Call(both).ToString().Contains("short delivery") && attempts.Count == 5 && captures.Count == 0
            && owner.Current!.Lease.Reason != null, "exhausted releases revoke lease");

        foreach (string stop in new[] { "cancel", "release", "shutdown" })
        {
            Reset();
            var server = new McpServer(tools);
            server.Handle("""{"id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""").Wait();
            using var waiting = new ManualResetEventSlim();
            var lease = owner.Current!.Lease;
            tick = () =>
            {
                waiting.Set();
                if (!SpinWait.SpinUntil(() => lease.Reason != null, 3000)) throw new TimeoutException();
            };
            Task<string?> Request(string name) => server.Handle(JsonSerializer.Serialize(new
                { id = 2, method = "tools/call", @params = new { name, arguments = name == "hold" ? (object)both : new { } } }));
            var pending = Request("hold");
            check(waiting.Wait(3000) && Request("status").Result!.Contains("busy"), "concurrent tools refused during " + stop);
            if (stop == "shutdown") server.Shutdown();
            else if (stop == "release") Request("release").Wait();
            else server.Handle("""{"method":"notifications/cancelled","params":{"requestId":2}}""").Wait();
            check(pending.Result!.Contains("\"isError\":true") && Keys("WDdw") && captures.Count == 0, stop + " releases exactly once");
            server.Shutdown();
        }

        Reset();
        tick = () =>
        {
            Input.ClickThrough = _ => throw new IOException();
            HoldRunner.OnExit();
            HoldRunner.OnExit();
        };
        check(Failed(Call(both)) && Keys("WDdw") && events.Last().Time == 25 && captures.Count == 0,
            "exit drains both keys once without the owner UI");
    }
}
