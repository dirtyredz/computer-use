namespace DeskControl.Owner;

/// <summary>
/// The owner-facing UI thread: stop-chord watcher, pointer glow and the pick banner. Holds the current target; a new
/// pick replaces it at any time. Frames are purged whenever a target stops.
/// </summary>
internal sealed class OwnerUi : IDisposable
{
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly Action purge;
    StopWatcher? stop;
    Glow? glow;
    TargetPin? pin;
    public TargetPin? Pin => Volatile.Read(ref pin);
    public long ClickTime;

    public OwnerUi(Action purge)
    {
        this.purge = purge;
        thread = new(() =>
        {
            try
            {
                stop = new StopWatcher(() => Pin?.StopByChord(Native.GetForegroundWindow()));
                glow = new Glow(this);
                ready.Set();
                Application.Run(new ApplicationContext());
            }
            catch { }
            finally
            {
                Pin?.Lease.Stop();
                glow?.Dispose();
                stop?.Dispose();
                ready.Set();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        if (glow == null) throw new Refusal("indicator or stop key unavailable");
    }

    /// <summary>Shows the pick banner and blocks until the owner clicks a window, cancels, or 60 seconds pass.</summary>
    public TargetPin Pick(Func<Lease> lease, CancellationToken token)
    {
        var choice = new TaskCompletionSource<Window?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Picker? prompt = null;
        glow!.Invoke(() => { prompt = new Picker(choice); prompt.Show(); });
        try
        {
            if (!choice.Task.Wait(TimeSpan.FromSeconds(60), token) || choice.Task.Result is not Window win)
                throw new Refusal("no window picked");
            Pin?.Lease.Stop("retargeted");
            var next = new TargetPin(win, lease()) { GlowHandle = glow.Handle, StopHandle = glow.StopHandle };
            Volatile.Write(ref pin, next);
            stop!.Reinstall();
            return next;
        }
        finally { glow.BeginInvoke(() => prompt?.Close()); }
    }

    /// <summary>Called by the glow when the target regains focus: an RDP client may have hooked the keyboard after us.</summary>
    public void TargetFocused() => stop?.Reinstall();

    public void Stopped() => purge();

    public void Dispose()
    {
        Pin?.Lease.Stop();
        if (glow is { IsHandleCreated: true }) glow.BeginInvoke(Application.ExitThread);
        thread.Join();
    }
}
