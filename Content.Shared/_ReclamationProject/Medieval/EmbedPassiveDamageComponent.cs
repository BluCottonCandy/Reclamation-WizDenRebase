namespace Content.Shared._ReclamationProject.Medieval;

[RegisterComponent]
public sealed partial class EmbedPassiveDamageComponent : Component
{
    [DataField] public float ThrowingDamageMultiplier = 0.05f;
}
