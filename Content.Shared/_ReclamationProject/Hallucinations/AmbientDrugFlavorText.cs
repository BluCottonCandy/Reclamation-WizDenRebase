using Content.Shared.EntityEffects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Shared._ReclamationProject.Hallucinations;

/// <summary>Private sensations while a Reclamation chem metabolizes.</summary>
public sealed partial class AmbientDrugFlavorText : EntityEffectBase<AmbientDrugFlavorText>
{
    [DataField(required: true)] public List<LocId> MessageKeys = new();
    [DataField(required: true)] public string CooldownId = string.Empty;
    [DataField] public float Cooldown = 15f;

    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}
