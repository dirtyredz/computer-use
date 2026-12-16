namespace DeskControl.Owner;

/// <summary>
/// Decides when the owner has taken the mouse from the agent. Injected events are the tool's own; real events count
/// only inside an action window (opened when a batch starts, closed ActionTailMs after the last injected event or
/// batch). A real click or wheel press, or MoveBurst real moves inside MoveBurstMs, is one takeover. The first pauses
/// the in-flight action; a second within RepeatWindowMs ends control, even inside the same action tail.
/// </summary>
internal sealed class MouseTakeover(Func<long> now, Action endControl)
{
    public const long ActionTailMs = 1200;
    public const int MoveBurst = 3;
    public const long MoveBurstMs = 250;
    public const long GestureMs = 50;
    public const long RepeatWindowMs = 10_000;

    public enum Kind { Move, Click, Wheel }

    readonly object sync = new();
    readonly Queue<long> moves = new();
    bool open, pending, haveLast;
    long lastActivity;
    readonly long?[] lastReal = new long?[3];
    long? lastTakeover;
    int lastX, lastY, count;

    public int Count { get { lock (sync) return count; } }

    bool IsOpen => open && now() - lastActivity <= ActionTailMs;

    /// <summary>The agent is about to inject a batch: open (or extend) the action window.</summary>
    public void Begin()
    {
        lock (sync)
        {
            if (!IsOpen) moves.Clear();
            open = true;
            lastActivity = now();
        }
    }

    /// <summary>Forget everything: a physically chosen replacement pin starts a new control session.</summary>
    public void Reset()
    {
        lock (sync) { open = pending = false; moves.Clear(); count = 0; lastTakeover = null; }
    }

    public void Feed(bool injected, Kind kind, int x, int y)
    {
        var end = false;
        lock (sync)
        {
            var moved = haveLast && (x != lastX || y != lastY);
            (lastX, lastY, haveLast) = (x, y, true);
            if (!IsOpen) { open = false; return; }
            var t = now();
            if (injected) { lastActivity = t; return; }
            if (kind == Kind.Move)
            {
                if (!moved) return;
                while (moves.Count > 0 && t - moves.Peek() > MoveBurstMs) moves.Dequeue();
                moves.Enqueue(t);
                if (moves.Count < MoveBurst) return;
                moves.Clear();
            }
            else
            {
                var sameGesture = lastReal[(int)kind] is long prevReal && t - prevReal <= GestureMs;
                lastReal[(int)kind] = t;
                if (sameGesture) return;
            }
            count++;
            end = lastTakeover is long prev && t - prev <= RepeatWindowMs;
            lastTakeover = end ? null : t;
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
