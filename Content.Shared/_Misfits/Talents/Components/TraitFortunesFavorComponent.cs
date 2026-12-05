using Robust.Shared.GameStates;

namespace Content.Shared._Misfits.Talents.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TraitFortunesFavorComponent : Component
{
    [DataField] public float BaseKillChance = 0.1f;
    [DataField, AutoNetworkedField] public bool BonusStrikeReady;
}
