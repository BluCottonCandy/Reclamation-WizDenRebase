using Robust.Shared.GameStates;

namespace Content.Shared.Flash.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FlashSensitivityComponent : Component
{
    [DataField, AutoNetworkedField] public float DurationMultiplier = 1f;
    [DataField, AutoNetworkedField] public float EyeDamageChance;
    [DataField, AutoNetworkedField] public int EyeDamage;
}
