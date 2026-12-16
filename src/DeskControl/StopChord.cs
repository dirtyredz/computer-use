namespace DeskControl;

/// <summary>
/// Swallow decisions for the low-level hook. Only the chord's final key (Backspace, while Ctrl+Alt+Shift are held)
/// is swallowed, down, repeats and up, so it never reaches an RDP guest; the modifiers pass and are released after.
/// </summary>
internal sealed class StopChord
{
    public const uint VkBack = 0x08;
    bool _swallowing;

    public readonly record struct Decision(bool Trip, bool Swallow);

    public Decision Feed(uint vk, bool down, bool ctrl, bool alt, bool shift)
    {
        if (vk != VkBack) return new(false, false);
        if (down)
        {
            if (_swallowing) return new(false, true);
            if (!(ctrl && alt && shift)) return new(false, false);
            _swallowing = true;
            return new(true, true);
        }
        if (!_swallowing) return new(false, false);
        _swallowing = false;
        return new(false, true);
    }
}
