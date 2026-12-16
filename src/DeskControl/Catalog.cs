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
    static readonly object Bool = new { type = "boolean" };
    static readonly object Real = new { type = "number" };
    static readonly Schema Region = new(new() { ["x"] = Number, ["y"] = Number, ["width"] = Number, ["height"] = Number },
        "x", "y", "width", "height");
    public static readonly Tool[] All =
    [
        new("pick_target", "Owner clicks the window to control (60 seconds). Call again any time to switch windows, or after a stop or idle timeout.",
            new(new())),
        new("screenshot", "Settled client PNG path and frame_id. Region uses physical client pixels. Scale capped at 1280 long edge.",
            new(new() { ["region"] = Region, ["scale"] = Real, ["inline"] = Bool })),
        new("scroll", "Wheel notches, positive down, 1-20 either way. Ensure center is safe content or specify frame_id,x,y. Returns settled frame.",
            new(new() { ["amount"] = Number, ["frame_id"] = Text, ["x"] = Number, ["y"] = Number }, "amount")),
        new("scroll_to_end", "Wheel down until stable or 20 steps. Ensure center is safe content or specify frame_id,x,y.",
            new(new() { ["frame_id"] = Text, ["x"] = Number, ["y"] = Number })),
        new("type", "Type up to 4096 characters. Default newline shift_enter. Use key for send. Inspect Unicode readback before continuing. Refused while CapsLock is on unless allowCapsLock.",
            new(new() { ["text"] = Text, ["newline"] = new { type = "string", @enum = new[] { "shift_enter", "enter" } }, ["allowCapsLock"] = Bool }, "text")),
        new("click", "Left click on latest screenshot within 30 seconds. Click remote editor before typing.",
            new(new() { ["frame_id"] = Text, ["x"] = Number, ["y"] = Number }, "frame_id", "x", "y")),
        new("key", "Enter, shift_enter, Tab, Escape, Backspace, Space, Up, Down, Left, Right, PageUp, PageDown, Home, End or Delete.",
            new(new() { ["key"] = Text }, "key")),
        new("wait_settled", "Wait for stable client pixels. Timeout in milliseconds (250-15000).", new(new() { ["timeout"] = Number })),
        new("status", "Target state, idle time left, lock keys (caps/num/scroll) and observe-only mode.", new(new())),
        new("end", "Revoke and remove session images.", new(new()))
    ];

    public static bool Valid(Schema schema, JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object || schema.required.Any(k => !args.TryGetProperty(k, out _))) return false;
        foreach (var p in args.EnumerateObject())
        {
            if (!schema.properties.TryGetValue(p.Name, out var spec)) return false;
            if (spec is Schema nested) { if (!Valid(nested, p.Value)) return false; }
            else if (spec == Text ? p.Value.ValueKind != JsonValueKind.String :
                spec == Number ? p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetInt32(out _) :
                spec == Bool ? p.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False) :
                spec == Real ? p.Value.ValueKind != JsonValueKind.Number :
                p.Value.ValueKind != JsonValueKind.String || p.Value.GetString() is not ("enter" or "shift_enter")) return false;
        }
        return true;
    }
}
