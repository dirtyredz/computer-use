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

internal sealed record Typing(List<Native.INPUT[]> Batches)
{
    public static Native.INPUT[] Named(string name)
    {
        var (code, ext) = name.ToLowerInvariant() switch
        {
            "enter" => (28, false), "shift_enter" => (28, false), "tab" => (15, false),
            "escape" or "esc" => (1, false), "backspace" => (14, false), "space" => (57, false),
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

    /// <summary>A key or a modifier chord (ctrl/alt/shift + key) as ONE batch: mods down in order, key down/up, mods up reversed.</summary>
    public static Native.INPUT[] Chord(string spec)
    {
        var parts = spec.Split('+');
        if (parts.Length == 1 && !IsVkKey(parts[0]) && !IsPunctuation(parts[0])) return Named(spec);
        var mods = new List<ushort>();
        foreach (var m in parts[..^1])
        {
            ushort vk = m.ToLowerInvariant() switch { "ctrl" => 0x11, "alt" => 0x12, "shift" => 0x10, _ => throw new Refusal("unsupported modifier (ctrl, alt, shift only)") };
            if (mods.Contains(vk)) throw new Refusal("duplicate modifier");
            mods.Add(vk);
        }
        var last = parts[^1];
        Native.INPUT[] key;
        if (IsVkKey(last))
        {
            var vk = VkOf(last);
            key = [ScanKey(vk, 0), ScanKey(vk, Native.KEYEVENTF_KEYUP)];
        }
        else if (IsPunctuation(last))
        {
            var vk = PunctuationVk(last);
            key = [ScanKey(vk, 0), ScanKey(vk, Native.KEYEVENTF_KEYUP)];
        }
        else if (last.Equals("shift_enter", StringComparison.OrdinalIgnoreCase)) throw new Refusal("unsupported key");
        else key = Named(last);
        return [.. mods.Select(v => ScanKey(v, 0)), .. key, .. Enumerable.Reverse(mods).Select(v => ScanKey(v, Native.KEYEVENTF_KEYUP))];
    }

    /// <summary>Scan-code event (wVk 0) like the named keys: an RDP client forwards the scan code to the guest.</summary>
    static Native.INPUT ScanKey(ushort vk, uint flags) => Input.Key(0, Input.ScanOf(vk), Native.KEYEVENTF_SCANCODE | flags);

    static bool IsVkKey(string k) =>
        k.Length == 1 && char.IsAsciiLetterOrDigit(k[0]) ||
        k.Length is 2 or 3 && k[0] is 'f' or 'F' && k[1..].All(char.IsAsciiDigit) && int.Parse(k[1..]) is >= 1 and <= 12;

    static bool IsPunctuation(string k) => k.Length == 1 && k[0] is > ' ' and < (char)127 && !char.IsAsciiLetterOrDigit(k[0]) && k[0] != '+';

    /// <summary>Virtual key of a punctuation character on the current layout; refuses characters that need Shift or are not on the layout.</summary>
    static ushort PunctuationVk(string k)
    {
        var scan = Native.VkKeyScanEx(k[0], Native.GetKeyboardLayout(0));
        if (scan == -1) throw new Refusal("unsupported key");
        if ((scan >> 8 & 0xFF) != 0) throw new Refusal($"{k} needs Shift on this layout: send shift+<the key that types it> instead");
        return (ushort)(scan & 0xFF);
    }

    static ushort VkOf(string k) => k.Length == 1 ? char.ToUpperInvariant(k[0]) : (ushort)(0x6F + int.Parse(k[1..]));

    /// <summary>Printable text goes out as Unicode (never as key chords, so apps cannot read it as shortcuts); newline and tab are keys.</summary>
    public static Typing Plan(string text, string newline)
    {
        if (text.Length is 0 or > 4096 || newline is not ("shift_enter" or "enter"))
            throw new Refusal("invalid text length or newline");
        var result = new List<Native.INPUT[]>();
        text = text.Replace("\r\n", "\n");
        for (int i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\n') { result.Add(Named(newline)); continue; }
            if (c == '\t') { result.Add(Named("tab")); continue; }
            if (char.IsControl(c) || !Rune.TryGetRuneAt(text, i, out var rune))
                throw new Refusal("invalid character");
            result.Add(rune.IsBmp ? Input.UnicodeBatch(c) : Input.UnicodeBatch(c, text[++i]));
        }
        return new(result);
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
