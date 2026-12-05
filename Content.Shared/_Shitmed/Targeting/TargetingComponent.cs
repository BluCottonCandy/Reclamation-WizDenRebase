using Robust.Shared.GameStates;

namespace Content.Shared._Shitmed.Targeting;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class TargetingComponent : Component
{
    [DataField, AutoNetworkedField]
    public TargetBodyPart Target = TargetBodyPart.Torso;
}
