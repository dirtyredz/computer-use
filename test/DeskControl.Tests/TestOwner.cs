using DeskControl;
using DeskControl.Owner;

internal sealed class TestOwner : IOwnerUi
{
    public Session? Current { get; private set; }
    public MouseTakeover Takeover { get; }
    public bool Alive => true;
    public bool CaptureExcluded => true;
    public long Time;
    public TestOwner() => Takeover = new(() => Time, () => Current?.Lease.Stop(Lease.OwnerTakeover));

    public Session Begin(Func<Lease> lease)
    {
        if (Current is { Lease.Reason: null }) return Current;
        Takeover.Reset();
        return Current = new Session(lease());
    }

    public void MarkClick() { }
    public void Dispose() => Current?.Lease.Stop();
}
