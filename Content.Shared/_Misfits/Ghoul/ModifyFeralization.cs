using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Misfits.Ghoul;

/// <summary>Change feralization per metabolism cycle, down to the medicine's minimum threshold.</summary>
public sealed partial class ModifyFeralization : EntityEffectBase<ModifyFeralization>
{
    [DataField(required: true)] public float Delta;
    [DataField] public float MinimumThreshold;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("reagent-effect-guidebook-modify-feralization", ("delta", Delta), ("threshold", MinimumThreshold));
}

public sealed partial class ReverseGhoulification : EntityEffectBase<ReverseGhoulification>
{
    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) =>
        Loc.GetString("reagent-effect-guidebook-ghoul-reversal", ("chance", Probability));
}
