namespace DeskControl;

internal static class HoldRunner
{
    // MCP serializes actions. Exit handlers can race the active action, including between delivery and bookkeeping.
    static readonly List<Native.INPUT> outstanding = new(2);
    internal static volatile bool Exiting;
    internal static Func<long> Now = () => (long)System.Diagnostics.Stopwatch.GetElapsedTime(0).TotalMilliseconds;
    internal static Action<int> Wait = Thread.Sleep;

    static void Release(int count)
    {
        var ups = outstanding.GetRange(0, count).ToArray();
        outstanding.RemoveRange(0, count);
        if (!Input.Release(ups, bypassUi: true)) throw new Refusal("short delivery");
    }

    public static void ReleaseAll()
    {
        lock (outstanding) Release(outstanding.Count);
    }

    public static void OnExit()
    {
        lock (outstanding)
        {
            Exiting = true;
            try { Release(outstanding.Count); }
            catch (Refusal) { Console.Error.WriteLine("short delivery"); }
        }
    }

    public static void Run(HoldPlan plan, Action<Native.POINT?> gate, CancellationToken cancellation)
    {
        long start = 0;
        void Check(Native.POINT? at)
        {
            cancellation.ThrowIfCancellationRequested();
            if (Exiting) throw new Refusal("session ended");
            if (Input.OwnerModifiersHeld()) throw new Refusal("owner is holding a modifier key, release it and retry", "covered");
            gate(at);
        }

        void Press(Native.INPUT[] batch, int? until = null)
        {
            Input.Inject(batch, Check, plan.Point, events =>
            {
                lock (outstanding)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (Exiting) throw new Refusal("session ended");
                    if (until == null) start = Now();
                    else if (Now() >= start + until) throw new Refusal("missed during interval");
                    uint sent = Input.Injector(events);
                    outstanding.InsertRange(0, Input.ReleasesFor(events.Take((int)sent)));
                    if (sent != events.Length) throw new Refusal("short delivery");
                    return sent;
                }
            });
        }

        void Poll()
        {
            if (plan.Point == null) Check(null);
            else Input.Beneath(() => Check(plan.Point));
        }

        void WaitUntil(int offset)
        {
            long deadline = start + offset;
            long poll;
            while ((poll = Now()) < deadline)
            {
                Poll();
                long remaining = Math.Min(deadline, poll + 25) - Now();
                if (remaining > 0) Wait((int)remaining);
            }
        }

        try
        {
            Press(plan.Primary);
            if (plan.During is { } during)
            {
                WaitUntil(during.Start);
                Press([during.Down], during.End);
                if (during.End < plan.Duration)
                {
                    WaitUntil(during.End);
                    lock (outstanding)
                        if (outstanding.Count == 2) Release(1);
                }
            }
            WaitUntil(plan.Duration);
            Poll(); // covers the final wait, while input is still held
        }
        finally { ReleaseAll(); }
        // No window check here: the release itself may open a new window, and the frame should show it.
        cancellation.ThrowIfCancellationRequested();
        if (Exiting) throw new Refusal("session ended");
    }
}
