using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Traits;

/// <summary>Innate protection acquired from perks, applied alongside species and worn armor.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class PerkArmorComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<ProtoId<DamageModifierSetPrototype>> Modifiers = [];
}

public sealed partial class PerkArmorSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnDamageModify(Entity<PerkArmorComponent> ent, ref DamageModifyEvent args)
    {
        foreach (var id in ent.Comp.Modifiers)
            args.Damage = DamageSpecifier.ApplyModifierSet(args.Damage, ProtoMan.Index(id));
    }
}
