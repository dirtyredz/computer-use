using System.Text;

namespace DeskControl;

/// <summary>Host toggle keys. An RDP guest follows them, so CapsLock on would type inverted case.</summary>
internal readonly record struct LockKeys(bool Caps, bool Num, bool Scroll)
{
    internal static Func<LockKeys> Reader = () =>
        new((Native.GetKeyState(0x14) & 1) != 0, (Native.GetKeyState(0x90) & 1) != 0, (Native.GetKeyState(0x91) & 1) != 0);

    public static LockKeys Read() => Reader();

    public static void RequireCapsOff(bool allowed)
    {
        if (!allowed && Read().Caps)
            throw new Refusal("CapsLock is on: the target would type inverted case. Ask the owner to turn it off, or pass allowCapsLock:true.", "ok");
    }
}

internal sealed record Typing(List<Native.INPUT[]> Batches, bool Unicode)
{
    public static Native.INPUT[] Named(string name)
    {
        var (code, ext) = name.ToLowerInvariant() switch
        {
            "enter" => (28, false), "shift_enter" => (28, false), "tab" => (15, false),
            "escape" => (1, false), "backspace" => (14, false), "space" => (57, false),
            "up" => (72, true), "down" => (80, true), "left" => (75, true), "right" => (77, true),
            "pageup" => (73, true), "pagedown" => (81, true), "home" => (71, true),
            "end" => (79, true), "delete" => (83, true),
            _ => throw new Refusal("unsupported key")
        };
        var flags = Native.KEYEVENTF_SCANCODE | (ext ? Native.KEYEVENTF_EXTENDEDKEY : 0);
        var down = Input.Key(0, (ushort)code, flags);
        var up = Input.Key(0, (ushort)code, flags | Native.KEYEVENTF_KEYUP);
        return name.Equals("shift_enter", StringComparison.OrdinalIgnoreCase)
            ? [Input.Key(0, 42, 8), down, up, Input.Key(0, 42, 10)] : [down, up];
    }

    public static Typing Plan(string text, string newline, nint layout)
    {
        if (text.Length is 0 or > 4096 || newline is not ("shift_enter" or "enter"))
            throw new Refusal("invalid text length or newline");
        var result = new List<Native.INPUT[]>();
        bool unicode = false;
        text = text.Replace("\r\n", "\n");
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n') { result.Add(Named(newline)); continue; }
            if (char.IsControl(c) || !Rune.TryGetRuneAt(text, i, out var rune))
                throw new Refusal("invalid character");
            if (rune.IsBmp && Input.ScanBatch(c, layout) is { } scan) result.Add(scan);
            else
            {
                unicode = true;
                var batch = Input.UnicodeBatch(c);
                if (!rune.IsBmp) batch = [.. batch, .. Input.UnicodeBatch(text[++i])];
                result.Add(batch);
            }
        }
        return new(result, unicode);
    }

    public const int PaceMs = 15;
    internal static Action<int> Pause = Thread.Sleep;

    /// <summary>
    /// One character per SendInput batch, paced. Every batch re-runs the gate (owner takeover, focus, lease, modifiers);
    /// any refusal stops immediately and says how many characters were typed. Batches are atomic, so nothing stays held.
    /// </summary>
    public void Send(Action<Native.POINT?> gate)
    {
        for (int typed = 0; typed < Batches.Count; typed++)
        {
            try { Input.SendBatch(gate, Batches[typed]); }
            catch (Refusal e) { throw new Refusal(e.Message, e.State) { Note = $"typed {typed} of {Batches.Count} characters before stopping" }; }
            if (typed < Batches.Count - 1) Pause(PaceMs);
        }
    }
}
