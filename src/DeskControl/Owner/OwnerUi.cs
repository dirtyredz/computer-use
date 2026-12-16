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
    MouseWatcher? mouse;
    public MouseTakeover Takeover { get; }
    Glow? glow;
    TargetPin? pin;
    readonly PickGate picks = new();
    readonly List<Picker> open = [];
    public TargetPin? Pin => Volatile.Read(ref pin);
    public long ClickTime;
    public bool Alive => thread.IsAlive;

    public OwnerUi(Action purge)
    {
        this.purge = purge;
        Takeover = new(() => Environment.TickCount64, () => Pin?.Lease.Stop("owner took over"));
        thread = new(() =>
        {
            try
            {
                stop = new StopWatcher(() => { CancelPick(); Pin?.StopByChord(Native.GetForegroundWindow()); });
                glow = new Glow(this);
                mouse = new MouseWatcher(Takeover);
                ready.Set();
                Application.Run(new ApplicationContext());
            }
            catch { }
            finally
            {
                Pin?.Lease.Stop();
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

    /// <summary>Shows the pick banner and blocks until the owner clicks a window, cancels, or 60 seconds pass.</summary>
    public TargetPin Pick(Func<Lease> lease, CancellationToken token)
    {
        var choice = new TaskCompletionSource<Window?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Picker? prompt = null;
        var ticket = picks.Begin();
        glow!.Invoke(() =>
        {
            var p = prompt = new Picker(choice);
            open.Add(p);
            p.FormClosed += (_, _) => open.Remove(p);
            p.Show();
        });
        try
        {
            if (!choice.Task.Wait(TimeSpan.FromSeconds(60), token) || choice.Task.Result is not Window win)
                throw new Refusal("no window picked");
            TargetPin? next = null;
            if (!picks.TryPublish(ticket, () =>
            {
                Takeover.Reset();
                Pin?.Lease.Stop("retargeted");
                next = new TargetPin(win, lease()) { GlowHandle = glow.Handle, StopHandle = glow.StopHandle };
                Volatile.Write(ref pin, next);
            })) throw new Refusal("stopped");
            stop!.Reinstall();
            return next!;
        }
        finally { glow.BeginInvoke(() => prompt?.Close()); }
    }

    /// <summary>Stop pressed (UI thread): no pending pick may publish afterwards, and open banners close.</summary>
    void CancelPick()
    {
        picks.Cancel();
        foreach (var p in open.ToArray()) p.Close();
    }

    public void StopPressed()
    {
        CancelPick();
        Pin?.Lease.Stop();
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
