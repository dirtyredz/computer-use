namespace DeskSpike;

/// <summary>
/// Swallow decisions for the low-level hook. Only the chord's final key (Backspace, while Ctrl+Alt+Shift are held)
/// is swallowed, down, repeats and up, so it never reaches an RDP guest; the modifiers pass and are released after.
/// A Backspace down that was forwarded (modifiers not yet held) keeps forwarding its repeats and its up, so the guest
/// never sees a down without an up.
/// </summary>
internal sealed class StopChord
{
    public const uint VkBack = 0x08;
    enum Held { None, Swallowed, Forwarded }
    Held _held;

    public readonly record struct Decision(bool Trip, bool Swallow);

    public Decision Feed(uint vk, bool down, bool ctrl, bool alt, bool shift)
    {
        if (vk != VkBack) return new(false, false);
        var was = _held;
        if (!down)
        {
            _held = Held.None;
            return new(false, was == Held.Swallowed);
        }
        if (was == Held.Swallowed) return new(false, true);
        if (was == Held.Forwarded || !(ctrl && alt && shift))
        {
            _held = Held.Forwarded;
            return new(false, false);
        }
        _held = Held.Swallowed;
        return new(true, true);
    }
}
