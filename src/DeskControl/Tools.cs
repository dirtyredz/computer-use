using System.Text.Json;
using DeskControl.Capture;
using DeskControl.Owner;

namespace DeskControl;

internal sealed class Tools(FrameStore store, TimeSpan idle, bool observeOnly, CancellationToken cancellation) : IDisposable
{
    static readonly HashSet<string> InputTools = ["type", "click", "key", "scroll", "scroll_to_end"];
    OwnerUi? ui;
    TargetPin? Pin => ui?.Pin;
    TargetPin? seen;
    Frame? latest;
    byte[]? lastPixels;
    bool clicked;
    int focusGeneration;
    volatile bool ended;
    volatile bool cleanupFailed;

    void Cleanup(Action clean)
    {
        try { clean(); }
        catch { cleanupFailed = true; }
    }

    public void Dispose()
    {
        ended = true;
        ui?.Dispose();
        Cleanup(store.Dispose);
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

    public object Call(string name, JsonElement args)
    {
        var started = Environment.TickCount64;
        var tool = Catalog.All.FirstOrDefault(t => t.name == name);
        var fields = new Dictionary<string, object?>();
        string? image = null, error = null, text = null;
        string state = "ok";
        int? x = null, y = null, amount = null;
        try
        {
            if (tool == null || !Catalog.Valid(tool.inputSchema, args)) throw new Refusal("invalid tool or arguments");
            if (observeOnly && InputTools.Contains(name))
                throw new Refusal("observe-only mode: input tools are disabled (restart without --observe-only)", Pin == null ? "lost" : "ok");
            if (name == "end")
            {
                Dispose();
                state = "lost";
                fields["ended"] = true;
            }
            else
            {
                cancellation.ThrowIfCancellationRequested();
                if (name == "pick_target" && !ended)
                {
                    ui ??= new OwnerUi(() => Cleanup(store.Purge));
                    ui.Pick(() => new Lease(() => Environment.TickCount64, (long)idle.TotalMilliseconds), cancellation);
                }
                if (ui is { Alive: false }) throw new Refusal("owner UI stopped, no input until restart", "lost");
                if (Pin is not { } pin || ended) throw new Refusal("no target: call pick_target, then click the window");
                using var registration = cancellation.Register(() => pin.Lease.Stop());
                pin.Lease.Require();
                pin.Lease.Touch();
                if (seen != pin)
                {
                    seen = pin;
                    clicked = false;
                    latest = null;
                    lastPixels = null;
                    focusGeneration = pin.FocusGeneration;
                }
                int? Int(string k) => args.TryGetProperty(k, out var v) ? v.GetInt32() : null;
                string? Str(string k) => args.TryGetProperty(k, out var v) ? v.GetString() : null;
                text = Str("text");
                amount = Int("amount");
                x = Int("x");
                y = Int("y");
                int timeout = Int("timeout") ?? 4000;
                if (timeout is < 250 or > 15000) throw new Refusal("invalid timeout");
                using var before = Sample.Settled(pin, timeout);
                if (focusGeneration != pin.FocusGeneration)
                {
                    clicked = false;
                    latest = null;
                    lastPixels = null;
                    focusGeneration = pin.FocusGeneration;
                }
                var geo = before.Geometry;
                var layout = pin.Layout;
                void Gate(Native.POINT? at)
                {
                    ui!.Takeover.ThrowIfPending();
                    if (focusGeneration != pin.FocusGeneration) throw new Refusal("focus changed", "covered");
                    pin.BeforeBatch(geo, layout, at);
                    ui.Takeover.Begin();
                }
                void Publish(Sample shot)
                {
                    Rectangle? crop = args.TryGetProperty("region", out var r) ? new Rectangle(r.GetProperty("x").GetInt32(),
                        r.GetProperty("y").GetInt32(), r.GetProperty("width").GetInt32(), r.GetProperty("height").GetInt32()) : null;
                    var frame = Frame.Create(shot.Geometry, crop, args.TryGetProperty("scale", out var s) ? s.GetDouble() : 1);
                    var png = frame.Encode(shot.Image);
                    pin.Check(geo);
                    fields["path"] = store.Save(png);
                    fields["frame_id"] = frame.Id;
                    fields["width"] = frame.Size.Width;
                    fields["height"] = frame.Size.Height;
                    fields["client_width"] = geo.Client.Width;
                    fields["client_height"] = geo.Client.Height;
                    if (args.TryGetProperty("inline", out var inline) && inline.GetBoolean()) image = Convert.ToBase64String(png);
                    latest = frame;
                    lastPixels = shot.Pixels;
                }

                Point PointForInput()
                {
                    if (x == null && y == null && Str("frame_id") == null && name != "click")
                        return new(geo.Client.X + geo.Client.Width / 2, geo.Client.Y + geo.Client.Height / 2);
                    if (latest == null || lastPixels == null || !ScreenGuard.Stable(lastPixels, before.Pixels) ||
                        x == null || y == null || Str("frame_id") is not string id) throw new Refusal("fresh frame and point required");
                    return latest.Map(id, geo, x.Value, y.Value);
                }

                void LogInput(string action)
                {
                    latest = null;
                    lastPixels = null;
                    store.Record(action, Environment.TickCount64 - started, "attempt", text, x, y, amount, pin.Lease.Age);
                }

                switch (name)
                {
                    case "screenshot": Publish(before); break;
                    case "wait_settled": fields["settled"] = true; break;
                    case "status": case "pick_target":
                        var locks = LockKeys.Read();
                        fields["process"] = pin.ProcessName;
                        fields["observe_only"] = observeOnly;
                        fields["caps_lock"] = locks.Caps;
                        fields["num_lock"] = locks.Num;
                        fields["scroll_lock"] = locks.Scroll;
                        fields["settled"] = true;
                        break;
                    case "click":
                        var point = PointForInput();
                        LogInput(name);
                        Input.Pointer(Gate, point.X, point.Y);
                        Interlocked.Exchange(ref ui!.ClickTime, Environment.TickCount64);
                        clicked = true;
                        break;
                    case "scroll": case "scroll_to_end":
                        var park = PointForInput();
                        amount ??= 5;
                        if (amount == 0 || amount is < -20 or > 20) throw new Refusal("invalid amount");
                        var previous = before.Pixels;
                        int limit = name == "scroll" ? 1 : 20;
                        for (int step = 1; step <= limit; step++)
                        {
                            x = park.X; y = park.Y;
                            LogInput("wheel");
                            Input.Pointer(Gate, park.X, park.Y, amount.Value);
                            Thread.Sleep(260);
                            using var after = Sample.Settled(pin, expected: geo);
                            var unchanged = ScreenGuard.Stable(previous, after.Pixels);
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
                    case "type": case "key":
                        if (pin.Remote && !clicked) throw new Refusal("click remote target first", "ok");
                        if (name == "key")
                        {
                            var key = Typing.Named(Str("key")!);
                            LogInput(name);
                            Input.SendBatch(Gate, key);
                            break;
                        }
                        LockKeys.RequireCapsOff(args.TryGetProperty("allowCapsLock", out var caps) && caps.GetBoolean());
                        var plan = Typing.Plan(text!, Str("newline") ?? "shift_enter", layout);
                        var previousText = !plan.Unicode || pin.Remote ? before.Readback :
                            ScreenGuard.Read(before.Pixels, before.Image.Size);
                        LogInput(name);
                        foreach (var batch in plan.Batches)
                        {
                            Input.SendBatch(Gate, batch);
                            if (plan.Unicode) Thread.Sleep(25);
                        }
                        if (plan.Unicode)
                        {
                            Thread.Sleep(260);
                            using var check = Sample.Settled(pin, readText: true, expected: geo);
                            Publish(check);
                            var verified = ScreenGuard.NewText(previousText, check.Readback, text!) &&
                                !ScreenGuard.Stable(before.Pixels, check.Pixels);
                            fields["unicode_verified"] = verified;
                            if (!verified) error = "Unicode unconfirmed. Inspect frame before continuing. Do not retry blindly.";
                        }
                        break;
                }
                ui!.Takeover.ThrowIfPending();
                pin.Check(geo);
            }
        }
        catch (Refusal e)
        {
            error = e.Message;
            state = e.State;
            if (state is "locked" or "disconnected" || e.Message == "short delivery" ||
                e.Message is "target changed" or "cannot verify target" or "missing window")
                Pin?.Lease.Stop(state);
        }
        catch { error = "operation failed"; state = "lost"; Pin?.Lease.Stop(); }
        if (state != "ok")
        {
            clicked = false;
            latest = null;
            lastPixels = null;
            fields.Clear();
            if (name == "end") fields["ended"] = true;
        }
        fields["interference_count"] = ui?.Takeover.Count ?? 0;
        try { store.Record(tool?.name ?? "unknown", Environment.TickCount64 - started, state, text, x, y, amount, Pin?.Lease.Age); }
        catch { Pin?.Lease.Stop(); return Result("lost", "log unavailable"); }
        if (cleanupFailed) return Result("lost", "frame cleanup failed");
        if (state == "ok" && Pin?.Lease.Reason is string reason) return Result("lost", reason, Pin.Lease);
        return Result(state, error, Pin?.Lease, fields, image);
    }
}
