using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Content.Shared.Radio;

namespace Content.Shared._NC.Radio;

/// <summary>The public dial is independent of the channels supplied by encryption keys.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TunableRadioComponent : Component
{
    public static readonly ProtoId<RadioChannelPrototype> PublicChannel = "Handheld";
    public const int DefaultFrequency = 1330;
    public const int MinFrequency = 1000;
    public const int MaxFrequency = 3000;

    [DataField, AutoNetworkedField]
    public int Frequency = DefaultFrequency;
}
