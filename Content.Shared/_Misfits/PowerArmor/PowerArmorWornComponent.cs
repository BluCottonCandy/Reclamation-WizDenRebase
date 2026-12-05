namespace Content.Shared._Misfits.PowerArmor;

/// <summary>Identifies the equipped suit for interactions that depend on the wearer's power armor.</summary>
[RegisterComponent]
public sealed partial class PowerArmorWornComponent : Component
{
    [DataField]
    public EntityUid Armor;
}
