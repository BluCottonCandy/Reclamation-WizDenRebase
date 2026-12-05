using Robust.Shared.GameStates;

namespace Content.Shared.Strip.Components;

/// <summary>Subtle stripping still shows the target a small anonymous notification.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class PickpocketComponent : Component
{
    [DataField, AutoNetworkedField] public float StripTimeMultiplier = 1f;
}
