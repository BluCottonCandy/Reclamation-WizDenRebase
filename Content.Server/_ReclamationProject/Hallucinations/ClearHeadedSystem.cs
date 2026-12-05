using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;

namespace Content.Server._ReclamationProject.Hallucinations;

public sealed partial class ClearHeadedSystem : EntitySystem
{
    private static readonly EntProtoId Rainbow = "StatusEffectSeeingRainbow";

    [Dependency] private readonly StatusEffectsSystem _effects = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<DrugHallucinationResistanceComponent, ComponentStartup>(OnResistanceAdded);
    }

    private void OnResistanceAdded(Entity<DrugHallucinationResistanceComponent> ent, ref ComponentStartup args)
    {
        _effects.TryRemoveStatusEffect(ent, Rainbow);
    }
}
