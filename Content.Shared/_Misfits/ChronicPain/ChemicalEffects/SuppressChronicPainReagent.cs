using Content.Shared._Misfits.ChronicPain.Components;
using Content.Shared._Misfits.ChronicPain.EntitySystems;
using Content.Shared.EntityEffects;

namespace Content.Shared._Misfits.ChronicPain.ChemicalEffects;

public sealed partial class SuppressChronicPainReagent : EntityEffectBase<SuppressChronicPainReagent>
{
    [DataField] public TimeSpan SuppressionTime;
}

public sealed partial class SuppressChronicPainSystem : EntityEffectSystem<ChronicPainComponent, SuppressChronicPainReagent>
{
    [Dependency] private SharedChronicPainSystem _pain = default!;

    protected override void Effect(Entity<ChronicPainComponent> entity, ref EntityEffectEvent<SuppressChronicPainReagent> args)
    {
        _pain.TrySuppressChronicPain(entity.AsNullable(), args.Effect.SuppressionTime);
    }
}
