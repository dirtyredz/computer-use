namespace DeskControl.Owner;

/// <summary>
/// The owner-facing UI thread: stop-chord watcher, pointer glow and mouse takeover watcher. Holds the current
/// session; the first tool call after a stop or idle timeout starts a new one. Frames are purged whenever a session stops.
/// </summary>
internal sealed class OwnerUi : IDisposable
{
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly Action purge;
    StopWatcher? stop;
    MouseWatcher? mouse;
    public MouseTakeover Takeover { get; }
    Glow? glow;
    Session? session;
    public Session? Current => Volatile.Read(ref session);
    public long ClickTime;
    public nint PillHandle => glow?.StopHandle ?? 0;
    public bool Alive => thread.IsAlive;

    public OwnerUi(Action purge)
    {
        this.purge = purge;
        Takeover = new(() => Environment.TickCount64, () => Current?.Lease.Stop(Lease.OwnerTakeover));
        thread = new(() =>
        {
            try
            {
                stop = new StopWatcher(() => Current?.StopByChord());
                glow = new Glow(this);
                mouse = new MouseWatcher(Takeover);
                ready.Set();
                Application.Run(new ApplicationContext());
            }
            catch { }
            finally
            {
                Current?.Lease.Stop();
                mouse?.Dispose();
                glow?.Dispose();
                stop?.Dispose();
                ready.Set();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        if (glow == null || mouse == null) throw new Refusal("indicator or stop key unavailable");
    }

    /// <summary>The live session, or a new one when there is none or the last one ended. No owner step is needed.</summary>
    public Session Begin(Func<Lease> lease)
    {
        if (Current is { Lease.Reason: null } live) return live;
        if (Current != null) purge();
        Takeover.Reset();
        var next = new Session(lease());
        Volatile.Write(ref session, next);
        stop!.Reinstall();
        return next;
    }

    public void StopPressed() => Current?.Lease.Stop(Lease.StoppedByButton);

    public void Stopped() => purge();

    public void Dispose()
    {
        Current?.Lease.Stop();
        if (glow is { IsHandleCreated: true }) glow.BeginInvoke(Application.ExitThread);
        thread.Join();
    }
}
