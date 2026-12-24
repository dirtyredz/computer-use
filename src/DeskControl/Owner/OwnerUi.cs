using System.Runtime.InteropServices;

namespace DeskControl.Owner;

internal interface IOwnerUi : IDisposable
{
    Session? Current { get; }
    MouseTakeover Takeover { get; }
    bool Alive { get; }
    bool CaptureExcluded { get; }
    Session Begin(Func<Lease> lease);
    void MarkClick();
}

/// <summary>
/// The owner-facing UI thread: stop-chord watcher, pointer glow and mouse takeover watcher. Holds the current
/// session; the first tool call after a stop or idle timeout starts a new one. Frames are purged whenever a session stops.
/// </summary>
internal sealed class OwnerUi : IOwnerUi
{
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly Action purge;
    StopWatcher? stop;
    IDisposable? mouse;
    public MouseTakeover Takeover { get; }
    Glow? glow;
    readonly string? logDir;
    string? failure;
    Session? session;
    public Session? Current => Volatile.Read(ref session);
    public long ClickTime;
    public void MarkClick() => Interlocked.Exchange(ref ClickTime, Environment.TickCount64);
    public nint PillHandle => glow?.StopHandle ?? 0;
    public bool Alive => thread.IsAlive;

    public bool CaptureExcluded => glow?.CaptureExcluded ?? false;

    public OwnerUi(Action purge, string? logDir = null, Func<nint, bool>? exclude = null,
        Func<MouseTakeover, IDisposable>? watchMouse = null)
    {
        this.purge = purge;
        this.logDir = logDir;
        Takeover = new(() => Environment.TickCount64, () => Current?.Lease.Stop(Lease.OwnerTakeover));
        thread = new(() =>
        {
            try
            {
                stop = Component("stop watcher", () => new StopWatcher(() => Current?.StopByChord()));
                glow = Component("glow", () => new Glow(this, exclude ?? Glow.ExcludeFromCapture));
                if (!glow.CaptureExcluded) Report("capture exclusion unavailable: glow and Stop pill may appear in screenshots (capture_exclusion=false)");
                mouse = Component("mouse watcher", () => watchMouse?.Invoke(Takeover) ?? new MouseWatcher(Takeover));
                ready.Set();
                Application.Run(new ApplicationContext());
            }
            catch (Exception e) { failure = e.Message; Report($"owner UI startup failed: {e}"); }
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
        if (glow == null || mouse == null) throw new Refusal("indicator or stop key unavailable: " + (failure ?? "unknown"));
    }

    /// <summary>Builds one startup component; a failure is rethrown naming the component, exception type and Win32 error.</summary>
    internal static T Component<T>(string name, Func<T> make)
    {
        try { return make(); }
        catch (Exception e)
        {
            var detail = e is Refusal ? e.Message : $"{e.GetType().Name}: {e.Message}";
            throw new Refusal($"{name} failed ({detail}; hresult 0x{e.HResult:X8}, win32 {Marshal.GetLastWin32Error()})");
        }
    }

    void Report(string message)
    {
        var line = $"{DateTime.Now:O} {message}";
        Console.Error.WriteLine(line);
        try
        {
            if (logDir != null) File.AppendAllText(Path.Combine(logDir, "startup-error.log"), line + Environment.NewLine);
        }
        catch { }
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
