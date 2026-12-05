// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's TraitModifyUnarmed, TraitStatModifierSystem and TraitAmputateLimb.
using System.Linq;
using Content.Shared.Body;
using Content.Shared.Language;
using Content.Server.Language;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Traits;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Traits;

public sealed partial class AddPerkArmorSpecial : JobSpecial
{
    [DataField(required: true)] public List<ProtoId<DamageModifierSetPrototype>> DamageModifierSets = [];

    public override void AfterEquip(EntityUid mob)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        var armor = entities.EnsureComponent<PerkArmorComponent>(mob);
        foreach (var id in DamageModifierSets)
        {
            if (!armor.Modifiers.Contains(id))
                armor.Modifiers.Add(id);
        }
        entities.Dirty(mob, armor);
    }
}

public sealed partial class ModifyUnarmedSpecial : JobSpecial
{
    [DataField] public DamageSpecifier? Damage;
    [DataField] public float RangeModifier = 1f;
    [DataField] public float AttackRateModifier = 1f;

    public override void AfterEquip(EntityUid mob)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        if (!entities.TryGetComponent<MeleeWeaponComponent>(mob, out var melee))
            return;
        if (Damage != null)
            melee.Damage = new DamageSpecifier(Damage);
        melee.Range *= RangeModifier;
        melee.AttackRate *= AttackRateModifier;
        entities.Dirty(mob, melee);
    }
}

public sealed partial class ModifyThresholdSpecial : JobSpecial
{
    [DataField] public int Critical;
    [DataField] public int Dead;

    public override void AfterEquip(EntityUid mob)
    {
        var thresholds = IoCManager.Resolve<IEntityManager>().System<MobThresholdSystem>();
        if (Critical != 0 && thresholds.TryGetThresholdForState(mob, MobState.Critical, out var crit))
            thresholds.SetMobStateThreshold(mob, crit.Value + Critical, MobState.Critical);
        if (Dead != 0 && thresholds.TryGetThresholdForState(mob, MobState.Dead, out var death))
            thresholds.SetMobStateThreshold(mob, death.Value + Dead, MobState.Dead);
    }
}

public sealed partial class AmputateLimbSpecial : JobSpecial
{
    [DataField(required: true)] public ProtoId<OrganCategoryPrototype> Limb;

    public override void AfterEquip(EntityUid mob)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        var relations = entities.System<OrganRelationSystem>();
        var containers = entities.System<SharedContainerSystem>();
        if (!containers.TryGetContainer(mob, BodyComponent.ContainerID, out var organs))
            return;
        var limbs = entities.System<BodySystem>().EnumerateOrgans<ChildOrganComponent>(mob)
            .Where(organ => organ.Comp1.Category == Limb).Select(organ => organ.Owner).ToArray();
        foreach (var limb in limbs)
        {
            // Removing the hand/foot before its limb raises the ordinary body and inventory events.
            var parts = relations.AllChildren(limb).Select(child => child.Owner).Reverse().Append(limb).ToArray();
            foreach (var part in parts)
            {
                if (containers.Remove(part, organs, force: true))
                    entities.DeleteEntity(part);
            }
        }
    }
}

public sealed partial class LearnLanguagesSpecial : JobSpecial
{
    [DataField] public List<ProtoId<LanguagePrototype>> LanguagesSpoken = [];
    [DataField] public List<ProtoId<LanguagePrototype>> LanguagesUnderstood = [];

    public override void AfterEquip(EntityUid mob)
    {
        var languages = IoCManager.Resolve<IEntityManager>().System<LanguageSystem>();
        foreach (var id in LanguagesSpoken.Union(LanguagesUnderstood))
            languages.AddLanguage(mob, id, LanguagesSpoken.Contains(id), LanguagesUnderstood.Contains(id));
    }
}
