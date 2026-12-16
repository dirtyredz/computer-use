namespace DeskControl.Owner;

/// <summary>
/// Decides when the owner has taken the mouse from the agent. Injected events are the tool's own; real events count
/// only inside an action window (opened when a batch starts, closed ActionTailMs after the last injected event or
/// batch). A real click/wheel, or MoveThresholdPx of cumulative real movement inside the window, is one takeover.
/// The first pauses the in-flight action; a second within RepeatWindowMs ends control.
/// </summary>
internal sealed class MouseTakeover(Func<long> now, Action endControl)
{
    public const long ActionTailMs = 1200;
    public const double MoveThresholdPx = 12;
    public const long RepeatWindowMs = 10_000;

    public enum Kind { Move, Click, Wheel }

    readonly object sync = new();
    bool open, pending, haveLast;
    long lastActivity;
    long? lastTakeover;
    double moved;
    int lastX, lastY, count;

    public int Count { get { lock (sync) return count; } }

    bool IsOpen => open && now() - lastActivity <= ActionTailMs;

    /// <summary>The agent is about to inject a batch: open (or extend) the action window.</summary>
    public void Begin()
    {
        lock (sync)
        {
            if (!IsOpen) moved = 0;
            open = true;
            lastActivity = now();
        }
    }

    /// <summary>Forget everything: a new pick starts a new control session.</summary>
    public void Reset()
    {
        lock (sync) { open = pending = false; moved = 0; count = 0; lastTakeover = null; }
    }

    public void Feed(bool injected, Kind kind, int x, int y)
    {
        var end = false;
        lock (sync)
        {
            var dx = haveLast ? x - lastX : 0;
            var dy = haveLast ? y - lastY : 0;
            (lastX, lastY, haveLast) = (x, y, true);
            if (!IsOpen) { open = false; return; }
            if (injected) { lastActivity = now(); return; }
            if (kind == Kind.Move) moved += Math.Sqrt((double)dx * dx + (double)dy * dy);
            if (kind == Kind.Move && moved < MoveThresholdPx) return;
            open = false;
            moved = 0;
            count++;
            end = lastTakeover is long t && now() - t <= RepeatWindowMs;
            lastTakeover = end ? null : now();
            pending = !end;
        }
        if (end) endControl();
    }

    /// <summary>Throws the interference refusal once for the call that was interrupted.</summary>
    public void ThrowIfPending()
    {
        lock (sync)
        {
            if (!pending) return;
            pending = false;
        }
        throw new Refusal("owner interference, no further input until you retry or pick_target again", "covered");
    }
}
