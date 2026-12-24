using System.Text.Json;
using DeskControl.Capture;

namespace DeskControl;

internal sealed record HoldPlan(Native.INPUT[] Primary, Native.POINT? Point, int Duration, HoldPlan.Overlap? During)
{
    internal sealed record Overlap(Native.INPUT Down, int Start, int End);

    static Refusal Invalid(string message) => new(message) { Code = "args" };

    static Native.INPUT Key(JsonElement value)
    {
        var pair = Typing.Chord(value.GetString()!);
        if (pair.Length != 2 || pair[0].u.ki.wScan == 0)
            throw Invalid("hold requires a single nonmodifier key");
        return pair[0];
    }

    public static HoldPlan Create(JsonElement args, Frame? frame)
    {
        int duration = args.GetProperty("duration_ms").GetInt32();
        if (duration is < 1 or > 10000) throw Invalid("hold duration must be 1-10000 ms");
        Native.INPUT[] primary;
        Native.POINT? at = null;
        if (args.TryGetProperty("key", out var key))
        {
            if (args.EnumerateObject().Any(p => p.Name is "button" or "x" or "y" or "frame_id"))
                throw Invalid("choose a key or a button");
            primary = [Key(key)];
        }
        else
        {
            if (!args.TryGetProperty("button", out var button) || !args.TryGetProperty("x", out var x) ||
                !args.TryGetProperty("y", out var y) || !args.TryGetProperty("frame_id", out var id))
                throw Invalid("provide a key or button with x, y and frame_id");
            if (frame == null || frame.Id != id.GetString()) throw InputGuard.ScreenshotRequired();
            if ((uint)x.GetInt32() >= frame.Size.Width || (uint)y.GetInt32() >= frame.Size.Height)
                throw Invalid("point outside screenshot");
            var point = frame.Map(x.GetInt32(), y.GetInt32());
            at = new Native.POINT { X = point.X, Y = point.Y };
            primary = Input.PointerBatch(point.X, point.Y, 0, Input.ParseButton(button.GetString()!));
        }

        Overlap? overlap = null;
        if (args.TryGetProperty("during", out var during))
        {
            int start = during.GetProperty("after_ms").GetInt32();
            int length = during.GetProperty("duration_ms").GetInt32();
            if (start < 0 || length < 1 || start > duration - length)
                throw Invalid("during must fit inside the hold");
            var down = Key(during.GetProperty("key"));
            if (at == null && primary[0].u.ki.wScan == down.u.ki.wScan && primary[0].u.ki.dwFlags == down.u.ki.dwFlags)
                throw Invalid("during requires a different key");
            overlap = new(down, start, start + length);
        }
        return new(primary, at, duration, overlap);
    }
}
