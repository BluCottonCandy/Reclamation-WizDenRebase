namespace Content.Shared._Shitmed.Targeting;

/// <summary>Reclamation injury thresholds for an external body part.</summary>
[RegisterComponent]
public sealed partial class LimbIntegrityComponent : Component
{
    [DataField] public float CriticalDamage = 90f;
    [DataField] public float SeverDamage = 150f;
    [DataField] public bool NormallySeverable = true;
}
