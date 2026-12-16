namespace DeskControl;

internal sealed class Refusal(string message, string state = "lost") : Exception(message)
{
    public string State => state;
    public string? Note { get; init; }
    public string? Code { get; init; }
}

/// <summary>Control of one picked target. Ends on stop, lock or after idleMs without an action (default IdleReleaseSeconds); Touch renews it.</summary>
internal sealed class Lease(Func<long> now, long idleMs)
{
    /// <summary>The agent is assumed done when it makes no tool call for this long; control is released so the pill and glow go away.</summary>
    public const int IdleReleaseSeconds = 60;
    public const string IdleTimeout = "idle timeout";
    public const string StoppedByButton = "stopped:button";
    public const string OwnerTakeover = "stopped:takeover";
    readonly long start = now();
    long last = now();
    string? reason;
    public long Age => now() - start;
    long Idle => now() - Volatile.Read(ref last);
    public string? Reason => Volatile.Read(ref reason) ?? (Idle >= idleMs ? IdleTimeout : null);
    public int Remaining => Reason == null ? (int)Math.Ceiling((idleMs - Idle) / 1000d) : 0;
    public void Touch()
    {
        if (Reason == null) Volatile.Write(ref last, now());
    }
    public void Stop(string cause = "stopped") => Interlocked.CompareExchange(ref reason, cause, null);
    public void Require()
    {
        if (Reason is string why) throw new Refusal(why, why is "locked" or "disconnected" ? why : "lost");
    }
}
