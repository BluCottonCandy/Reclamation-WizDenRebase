using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Misfits.Hallucinations;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class MisfitsParacusiaComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan StartTime;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEvent;

    [DataField] public int CurrentLevel;

    // Kept only on the server, on the body that actually heard these lines.
    public readonly Queue<(string Speaker, string Words)> Heard = new();
    public readonly Dictionary<string, Queue<int>> LineOrder = new();
    public (string Speaker, string Words)? LastEcho;
}
