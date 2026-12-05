using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Components;

/// <summary>Optical calibration of a removable power cell when used as laser ammunition.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class LaserCellComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Shot;

    [DataField]
    public float? FireCost;
}
