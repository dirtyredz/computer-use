namespace DeskControl;

/// <summary>Runs frame cleanups and remembers a failure so the next tool call can retry it before touching the screen.</summary>
internal sealed class CleanupGuard(Action purge)
{
    volatile bool failed;

    public void Run(Action clean)
    {
        try { clean(); }
        catch { failed = true; }
    }

    /// <summary>True when no stale frames remain: retries a failed purge and clears the flag on success.</summary>
    public bool Recover()
    {
        if (!failed) return true;
        try { purge(); failed = false; return true; }
        catch { return false; }
    }
}
