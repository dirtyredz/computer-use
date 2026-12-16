namespace DeskControl;

internal sealed class Refusal(string message, string state = "lost") : Exception(message)
{
    public string State => state;
}

internal sealed class Lease(Func<long> now)
{
    readonly long start = now();
    string? reason;
    public long Age => now() - start;
    public bool Expired => Age >= 900_000;
    public string? Reason => Volatile.Read(ref reason) ?? (Expired ? "expired" : null);
    public int Remaining => Reason == null ? (int)Math.Ceiling((900_000 - Age) / 1000d) : 0;
    public void Stop(string cause = "stopped") => Interlocked.CompareExchange(ref reason, cause, null);
    public void Require()
    {
        if (Reason is string why) throw new Refusal(why, why is "locked" or "disconnected" ? why : "lost");
    }
}
