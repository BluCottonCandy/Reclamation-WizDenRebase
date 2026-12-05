using Robust.Shared.GameStates;

namespace Content.Shared._Misfits.Traits;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GibModifierComponent : Component
{
    [DataField, AutoNetworkedField] public float GibThresholdMultiplier = 1f;
    [DataField, AutoNetworkedField] public float SeverThresholdMultiplier = 1f;
    [DataField, AutoNetworkedField] public bool Ungibbable;
}
