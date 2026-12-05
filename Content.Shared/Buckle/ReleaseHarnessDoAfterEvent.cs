using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Buckle;

[Serializable, NetSerializable]
public sealed partial class ReleaseHarnessDoAfterEvent : DoAfterEvent
{
    [DataField] public NetEntity Strap;
    [DataField] public TimeSpan? Boarded;

    public ReleaseHarnessDoAfterEvent() { }

    public ReleaseHarnessDoAfterEvent(NetEntity strap, TimeSpan? boarded)
    {
        Strap = strap;
        Boarded = boarded;
    }

    public override DoAfterEvent Clone() => new ReleaseHarnessDoAfterEvent(Strap, Boarded);
}
