using System.Text.Json;
using DeskControl.Capture;
using DeskControl.Owner;

namespace DeskControl;

internal sealed class Tools(FrameStore store, TimeSpan idle, bool observeOnly) : IDisposable
{
    static readonly HashSet<string> InputTools = ["type", "click", "key", "scroll", "scroll_to_end"];
    OwnerUi? ui;
    Session? Current => ui?.Current;
    volatile bool ended;
    internal Func<Action, string, OwnerUi> CreateOwnerUi { get; init; } = (purge, root) => new(purge, root);
    internal Func<Native.POINT?, InputWindow?> ProbeWindow { get; init; } = WindowProbe.Read;
    internal Func<Bitmap> CaptureBitmap { get; init; } = ScreenCapture.Take;

    /// <summary>HTTP mode: once the owner stopped the last session, refuse to start another (stdio keeps restarting).</summary>
    public bool StickyOwnerStop { get; init; }
    readonly CleanupGuard cleanup = new(store.Purge);

    public void Dispose()
    {
        ended = true;
        ui?.Dispose();
        cleanup.Run(store.Dispose);
    }

    public static object Result(string state, string? error, Lease? lease = null,
        Dictionary<string, object?>? fields = null, string? image = null)
    {
        fields ??= new();
        fields["target_state"] = state;
        fields["idle_remaining_s"] = lease?.Remaining ?? 0;
        fields["expired"] = lease?.Reason == Lease.IdleTimeout;
        if (error != null) fields["error"] = error;
        var content = new List<object> { new { type = "text", text = JsonSerializer.Serialize(fields) } };
        if (state == "ok" && image != null) content.Add(new { type = "image", mimeType = "image/png", data = image });
        return new { content, isError = error != null };
    }

    /// <summary>Screenshot pixel to physical virtual-desktop point; before any screenshot, coordinates are virtual-screen pixels.</summary>
    internal static Point MapPoint(Frame? frame, Rectangle screen, int x, int y) =>
        frame?.Map(x, y) ?? new(screen.X + x, screen.Y + y);

    public object Call(string name, JsonElement args, CancellationToken cancellation)
    {
        var started = Environment.TickCount64;
        var tool = Catalog.All.FirstOrDefault(t => t.name == name);
        var fields = new Dictionary<string, object?>();
        string? image = null, error = null, text = null, code = null;
        string state = "ok";
        int? x = null, y = null, amount = null;
        try
        {
            if (tool == null || !Catalog.Valid(tool.inputSchema, args)) throw new Refusal("invalid tool or arguments") { Code = "args" };
            if (observeOnly && InputTools.Contains(name))
                throw new Refusal("observe-only mode: input tools are disabled (restart without --observe-only)", Current == null ? "lost" : "ok") { Code = "observe-only" };
            if (name is "end" or "release")
            {
                Current?.Lease.Stop("ended");
                cleanup.Run(store.Purge);
                state = "lost";
                fields["ended"] = true;
            }
            else
            {
                cancellation.ThrowIfCancellationRequested();
                if (ended) throw new Refusal("session ended") { Code = "ended" };
                ui ??= CreateOwnerUi(() => cleanup.Run(store.Purge), store.Root);
                if (!ui.Alive) throw new Refusal("owner UI stopped, no input until restart", "lost") { Code = "ui:dead" };
                if (StickyOwnerStop && Current is { OwnerStopped: true }) throw new Refusal("owner stopped control; do not start another session until the owner re-enables it", "lost") { Code = "owner:stopped" };
                var session = ui.Begin(() => new Lease(() => Environment.TickCount64, (long)idle.TotalMilliseconds));
                if (!cleanup.Recover()) throw new Refusal("frame cleanup failed, no screenshots until stale frames can be deleted", "lost") { Code = "cleanup:failed" };
                using var registration = cancellation.Register(() => session.Lease.Stop());
                session.Lease.Require();
                session.Lease.Touch();
                int? Int(string k) => args.TryGetProperty(k, out var v) ? v.GetInt32() : null;
                string? Str(string k) => args.TryGetProperty(k, out var v) ? v.GetString() : null;
                text = Str("text");
                amount = Int("amount");
                x = Int("x");
                y = Int("y");
                int timeout = Int("timeout") ?? 4000;
                if (timeout is < 250 or > 15000) throw new Refusal("invalid timeout") { Code = "args" };
                var screen = ScreenCapture.Bounds;
                WindowIdentity? capturedForeground = null;
                Frame? published = null;
                string? declaredTarget = null;

                Bitmap TakeFrame()
                {
                    var before = ProbeWindow(null)?.Identity;
                    var bitmap = CaptureBitmap();
                    var after = ProbeWindow(null)?.Identity;
                    capturedForeground = before == after ? before : null;
                    return bitmap;
                }

                void Gate(Native.POINT? at)
                {
                    InputGuard.Require(session, ProbeWindow, at);
                    ui.Takeover.ThrowIfPending();
                    session.Lease.Require();
                    session.Lease.Touch();
                    ui.Takeover.Begin();
                }
                void Publish(Sample shot)
                {
                    Rectangle? crop = args.TryGetProperty("region", out var r) ? new Rectangle(r.GetProperty("x").GetInt32(),
                        r.GetProperty("y").GetInt32(), r.GetProperty("width").GetInt32(), r.GetProperty("height").GetInt32()) : null;
                    var frame = Frame.Create(screen, crop, args.TryGetProperty("scale", out var s) ? s.GetDouble() : 1);
                    var png = frame.Encode(shot.Image);
                    fields["path"] = store.Save(png);
                    fields["frame_id"] = frame.Id;
                    fields["width"] = frame.Size.Width;
                    fields["height"] = frame.Size.Height;
                    fields["screen_width"] = screen.Width;
                    fields["screen_height"] = screen.Height;
                    if (args.TryGetProperty("inline", out var inline) && inline.GetBoolean()) image = Convert.ToBase64String(png);
                    published = frame;
                }
                Point PointForInput() => x == null || y == null
                    ? new(screen.X + screen.Width / 2, screen.Y + screen.Height / 2)
                    : MapPoint(session.LatestFrame, screen, x.Value, y.Value);
                void LogInput(string action) =>
                    store.Record(action, Environment.TickCount64 - started, "attempt", text, x, y, amount, session.Lease.Age);

                switch (name)
                {
                    case "screenshot": case "pick_target":
                        declaredTarget = InputGuard.ValidateTarget(Str("remote_target"));
                        using (var shot = Sample.Settled(timeout, TakeFrame)) Publish(shot);
                        break;
                    case "wait_settled":
                        using (Sample.Settled(timeout, CaptureBitmap)) fields["settled"] = true;
                        break;
                    case "status":
                        var locks = LockKeys.Read();
                        fields["observe_only"] = observeOnly;
                        fields["capture_exclusion"] = ui.CaptureExcluded;
                        fields["caps_lock"] = locks.Caps;
                        fields["num_lock"] = locks.Num;
                        fields["scroll_lock"] = locks.Scroll;
                        break;
                    case "click":
                        var button = (Str("button") ?? "left") switch
                        {
                            "left" => MouseButton.Left,
                            "right" => MouseButton.Right,
                            "middle" => MouseButton.Middle,
                            _ => throw new Refusal("invalid button: use left, right or middle") { Code = "args" },
                        };
                        var point = PointForInput();
                        LogInput(name);
                        Input.Pointer(Gate, point.X, point.Y, 0, button);
                        Interlocked.Exchange(ref ui.ClickTime, Environment.TickCount64);
                        break;
                    case "scroll": case "scroll_to_end":
                        var park = PointForInput();
                        amount ??= 5;
                        if (amount == 0 || amount is < -20 or > 20) throw new Refusal("invalid amount") { Code = "args" };
                        byte[]? previous = null;
                        int limit = name == "scroll" ? 1 : 20;
                        for (int step = 1; step <= limit; step++)
                        {
                            LogInput("wheel");
                            Input.Pointer(Gate, park.X, park.Y, amount.Value);
                            Thread.Sleep(260);
                            using var after = Sample.Settled(4000, TakeFrame);
                            var unchanged = previous != null && ScreenGuard.Stable(previous, after.Pixels);
                            previous = after.Pixels;
                            if (unchanged || step == limit)
                            {
                                fields["steps"] = step;
                                fields["unchanged"] = unchanged;
                                Publish(after);
                                break;
                            }
                        }
                        break;
                    case "key":
                        LogInput(name);
                        Input.SendBatch(Gate, Typing.Chord(Str("key")!));
                        break;
                    case "type":
                        LockKeys.RequireCapsOff(args.TryGetProperty("allowCapsLock", out var caps) && caps.GetBoolean());
                        var plan = Typing.Plan(text!, Str("newline") ?? "shift_enter");
                        LogInput(name);
                        plan.Send(Gate);
                        break;
                }
                ui.Takeover.ThrowIfPending();
                session.Lease.Require();
                if (published != null)
                {
                    session.LatestFrame = published;
                    session.ScreenshotForeground = capturedForeground;
                }
                if (declaredTarget != null) session.RemoteTarget = declaredTarget;
                session.Lease.Touch();
            }
        }
        catch (Refusal e)
        {
            error = e.Note == null ? e.Message : e.Message + "; " + e.Note;
            state = e.State;
            code = e.Code;
            if (state is "locked" or "disconnected" || e.Message == "short delivery") Current?.Lease.Stop(state);
        }
        catch { error = "operation failed"; state = "lost"; Current?.Lease.Stop(); }
        if (state != "ok") fields.Clear();
        if (name is "end" or "release" && state != "ok") fields["ended"] = true;
        fields["interference_count"] = ui?.Takeover.Count ?? 0;
        try { store.Record(tool?.name ?? "unknown", Environment.TickCount64 - started, state, text, x, y, amount, Current?.Lease.Age, code); }
        catch { Current?.Lease.Stop(); return Result("lost", "log unavailable"); }
        if (state == "ok" && Current?.Lease.Reason is string reason) return Result("lost", reason, Current.Lease);
        return Result(state, error, Current?.Lease, fields, image);
    }
}
