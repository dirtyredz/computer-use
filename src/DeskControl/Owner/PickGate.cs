namespace DeskControl.Owner;

/// <summary>
/// Serializes Stop against pin publication. A pick takes a ticket when it opens; Stop invalidates every ticket
/// issued so far, so a click that lands after Stop cannot publish a pin until a new pick_target call begins.
/// </summary>
internal sealed class PickGate
{
    readonly object sync = new();
    long generation;

    public long Begin() { lock (sync) return generation; }

    public void Cancel() { lock (sync) generation++; }

    /// <summary>Runs publish only if the ticket is still valid; Stop cannot interleave with it.</summary>
    public bool TryPublish(long ticket, Action publish)
    {
        lock (sync)
        {
            if (ticket != generation) return false;
            publish();
            return true;
        }
    }
}
