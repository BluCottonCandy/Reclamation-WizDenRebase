using Content.Shared.FixedPoint;
using Content.Shared.Mobs;

namespace Content.Shared._Reclamation.Bunkers;

/// <summary>Wildlife and domestic animals eligible for bunker storage while exclusively NPCs.</summary>
[RegisterComponent]
public sealed partial class BunkerAnimalComponent : Component
{
    [DataField] public bool KeepAfterDeath;
    [DataField] public bool WasPlayerControlled;
    // Damageable does not write its live damage dictionary to map saves.
    [DataField] public Dictionary<string, FixedPoint2>? StoredDamage;
    [DataField] public MobState StoredState;
}
