using System.Text.Json;

namespace DeskControl;

internal static class Catalog
{
    internal sealed record Tool(string name, string description, Schema inputSchema);
    internal sealed record Schema(Dictionary<string, object> properties, params string[] required)
    {
        public string type => "object";
        public bool additionalProperties => false;
    }
    static readonly object Number = new { type = "integer" };
    static readonly object Text = new { type = "string" };
    static readonly object RemoteTarget = new
    {
        type = "string",
        description = "Specific remote window title substring with at least four letters or digits. Only for a lead assigned to drive that remote machine.",
    };
    static readonly object Bool = new { type = "boolean" };
    static readonly object Button = new { type = "string", @enum = new[] { "left", "right", "middle" } };
    static readonly object Real = new { type = "number" };
    static readonly Schema Region = new(new() { ["x"] = Number, ["y"] = Number, ["width"] = Number, ["height"] = Number },
        "x", "y", "width", "height");
    const string InputRules = " Requires a screenshot in this session with the current foreground window. Remote desktop requires pick_target with a matching remote_target. Local lock and sign-in surfaces always refuse input.";
    const string PointerRules = " The window at the pointer is also checked.";
    public static readonly Tool[] All =
    [
        new("pick_target", "Returns a screenshot of the whole screen. Only a lead assigned to drive a remote machine may declare it using remote_target, a specific substring of its window title. The declaration expires with the session.",
            new(new() { ["remote_target"] = RemoteTarget })),
        new("screenshot", "Settled PNG of the whole screen (all monitors): path and frame_id. Region uses physical screen pixels. Scale capped at 1280 long edge. Take another screenshot after a foreground change before sending input.",
            new(new() { ["region"] = Region, ["scale"] = Real, ["inline"] = Bool })),
        new("scroll", "Wheel notches, positive down, 1-20 either way. Wheels at screen center, or at x,y in pixels of the latest screenshot image you were returned (may be downscaled; pass its frame_id). Returns settled frame." + InputRules + PointerRules,
            new(new() { ["amount"] = Number, ["frame_id"] = Text, ["x"] = Number, ["y"] = Number }, "amount")),
        new("scroll_to_end", "Wheel down until stable or 20 steps. Wheels at screen center, or at x,y in pixels of the latest screenshot image you were returned (may be downscaled; pass its frame_id)." + InputRules + PointerRules,
            new(new() { ["frame_id"] = Text, ["x"] = Number, ["y"] = Number })),
        new("type", "Types up to 4096 characters as Unicode text (not key chords), so apps do not treat text as shortcuts. Default newline shift_enter. Use key for send. Inspect Unicode readback before continuing. Refused while CapsLock is on unless allowCapsLock." + InputRules,
            new(new() { ["text"] = Text, ["newline"] = new { type = "string", @enum = new[] { "shift_enter", "enter" } }, ["allowCapsLock"] = Bool }, "text")),
        new("click", "Click at x,y: left by default, or button right/middle (right click opens context menus and disarms game debug tools; to cancel a tool or menu you can also send key Escape). Coordinates are pixels of the latest screenshot image you were returned (it may be downscaled); pass that screenshot's frame_id." + InputRules + PointerRules,
            new(new() { ["frame_id"] = Text, ["x"] = Number, ["y"] = Number, ["button"] = Button }, "x", "y")),
        new("key", "A key or chord: Enter, shift_enter, Tab, Escape, Backspace, Space, Up, Down, Left, Right, PageUp, PageDown, Home, End, Delete, F1-F12, a-z, 0-9, single punctuation keys that need no Shift such as / ` - = [ ] ; ' , . \\ (current layout; send ? as shift+/), or modifier chords like ctrl+s, ctrl+shift+s, shift+/, alt+Tab (ctrl, alt, shift only)." + InputRules,
            new(new() { ["key"] = Text }, "key")),
        new("hold", "Hold one nonmodifier key or a button with x,y and the latest frame_id for 1-10000 ms. Optional during holds a different key entirely within that interval. Returns a settled frame after release (inline:true for remote use)." + InputRules + PointerRules,
            new(new()
            {
                ["duration_ms"] = Number, ["key"] = Text, ["button"] = Button, ["x"] = Number, ["y"] = Number,
                ["frame_id"] = Text, ["inline"] = Bool,
                ["during"] = new Schema(new() { ["key"] = Text, ["after_ms"] = Number, ["duration_ms"] = Number },
                    "key", "after_ms", "duration_ms"),
            }, "duration_ms")),
        new("wait_settled", "Wait for a stable screen. Timeout in milliseconds (250-15000).", new(new() { ["timeout"] = Number })),
        new("status", "Session state, idle seconds left before auto-release, lock keys (caps/num/scroll), observe-only mode and capture_exclusion (false: the orange glow and the Stop pill can appear in screenshots; never click the pill).", new(new())),
        new("release", "Call this when you finish a run or no longer need the desktop: hides the Agent active pill, releases control and removes session images. Control also releases itself after 60 seconds without a tool call; the next call starts a fresh session.", new(new())),
        new("end", "Same as release: revoke control and remove session images. Prefer release.", new(new()))
    ];

    public static bool Valid(Schema schema, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object || schema.required.Any(k => !args.TryGetProperty(k, out _))) return false;
        foreach (var p in args.EnumerateObject())
        {
            if (!schema.properties.TryGetValue(p.Name, out var spec)) return false;
            if (spec is Schema nested) { if (!Valid(nested, p.Value)) return false; }
            else if (spec == Text || spec == Button || spec == RemoteTarget ? p.Value.ValueKind != JsonValueKind.String :
                spec == Number ? p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetInt32(out _) :
                spec == Bool ? p.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) :
                spec == Real ? p.Value.ValueKind != JsonValueKind.Number :
                p.Value.ValueKind != JsonValueKind.String || p.Value.GetString() is not ("enter" or "shift_enter")) return false;
        }
        return true;
    }
}
