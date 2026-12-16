namespace DeskControl.Owner;

/// <summary>
/// Swallow decisions for the low-level hook. The chord is Ctrl+Alt+Shift+ScrollLock: ScrollLock does nothing in an
/// RDP guest, so a leak past a later-installed client hook is harmless. Only the final key is swallowed (down,
/// repeats and up); the modifiers pass and are released after. A ScrollLock down that was forwarded because the
/// modifiers were not yet held keeps forwarding its repeats and its up, so the guest never sees a down without an up.
/// </summary>
internal sealed class StopChord
{
    public const uint VkFinal = 0x91;
    enum Held { None, Swallowed, Forwarded }
    Held held;

    public readonly record struct Decision(bool Trip, bool Swallow);

    public Decision Feed(uint vk, bool down, bool ctrl, bool alt, bool shift)
    {
        if (vk != VkFinal) return new(false, false);
        var was = held;
        if (!down)
        {
            held = Held.None;
            return new(false, was == Held.Swallowed);
        }
        if (was == Held.Swallowed) return new(false, true);
        if (was == Held.Forwarded || !(ctrl && alt && shift))
        {
            held = Held.Forwarded;
            return new(false, false);
        }
        held = Held.Swallowed;
        return new(true, true);
    }
}
