using Content.Shared._Shitmed.Targeting;
using Content.Shared._Misfits.Traits;
using Content.Shared.Body;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Content.Shared._Misfits.Talents;
using Content.Shared._Misfits.Talents.Components;
using Content.Shared.Damage.Components;

namespace Content.Shared.Damage.Systems;

public sealed partial class DamageableSystem
{
    private static readonly ProtoId<DamageModifierSetPrototype> PartDamage = "PartDamage";

    public DamageSpecifier ChangeWeaponDamage(Entity<DamageableComponent?> target, DamageSpecifier damage,
        EntityUid? origin, bool ignoreResistances = false)
    {
        if (origin is not {} attacker || attacker == target.Owner || !damage.AnyPositive())
            return ChangeDamage(target, damage, ignoreResistances, origin: origin);

        if (EntityManager.System<CombatTalentSystem>().IsEnraged(attacker))
        {
            var positive = new DamageSpecifier(damage);
            positive.ClampMin(0);
            damage += positive * 0.2f;
        }

        // Reserve the saved strike before dealing damage. A kill on this hit can earn the next one.
        var spend = TryComp<TraitFortunesFavorComponent>(attacker, out var fortune) && fortune.BonusStrikeReady;
        if (spend)
            fortune!.BonusStrikeReady = false;

        var aim = EntityManager.System<AimedHitSystem>();
        var aimed = aim.TryResolveAim(attacker, target.Owner, out var part, out var organ);
        if (aimed)
            damage *= AimedHitSystem.Multiplier(part);

        DamageSpecifier Strike()
        {
            var dealt = ChangeDamage(target, damage, ignoreResistances, origin: attacker, reportApplied: true);
            if (aimed && dealt.AnyPositive() && !TerminatingOrDeleted(organ))
                DamageLimb(organ, dealt, attacker);
            return dealt;
        }

        var result = Strike();
        if (!spend)
            return result;

        if (!result.AnyPositive())
            fortune!.BonusStrikeReady = true;
        else if (!TerminatingOrDeleted(target.Owner))
            result += Strike();

        Dirty(attacker, fortune!);
        return result;
    }

    public Entity<DamageableComponent> EnsureLimbDamageable(EntityUid organ)
    {
        if (!TryComp<InjurableComponent>(organ, out var injurable))
        {
            injurable = EnsureComp<InjurableComponent>(organ);
            injurable.DamageContainer = "OrganicPart";
            Dirty(organ, injurable);
        }
        return (organ, EnsureComp<DamageableComponent>(organ));
    }

    public void DamageLimb(EntityUid organ, DamageSpecifier applied, EntityUid? origin = null)
    {
        var injury = EnsureLimbDamageable(organ);
        var damage = DamageSpecifier.ApplyModifierSet(applied, ProtoMan.Index(PartDamage));
        var dealt = ChangeDamage(injury.AsNullable(), damage, ignoreResistances: true, interruptsDoAfters: false,
            origin: origin, ignoreGlobalModifiers: true, reportApplied: true);
        if (!dealt.AnyPositive() ||
            !TryComp<LimbIntegrityComponent>(organ, out var integrity) ||
            !TryComp<OrganComponent>(organ, out var anatomy) || anatomy.Body is not {} patient ||
            anatomy.Category?.Id == "Torso" || !HasComp<TargetingComponent>(patient))
            return;

        TryComp<GibModifierComponent>(patient, out var modifier);
        if (modifier?.Ungibbable == true || (modifier == null && !integrity.NormallySeverable))
            return;

        var threshold = integrity.SeverDamage * (modifier?.SeverThresholdMultiplier ?? 1f);
        if (GetTotalDamage(injury.AsNullable()).Float() < threshold)
            return;

        foreach (var (type, amount) in dealt.DamageDict)
        {
            if (amount > 0 && type.Id is "Slash" or "Piercing" or "Blunt" or "Heat" or "Caustic" or "Cold")
            {
                EntityManager.System<DetachableOrganSystem>().Detach(organ);
                return;
            }
        }
    }

    public bool TryChangeWeaponDamage(Entity<DamageableComponent?> target, DamageSpecifier damage,
        out DamageSpecifier dealt, bool ignoreResistances = false, EntityUid? origin = null)
    {
        dealt = ChangeWeaponDamage(target, damage, origin, ignoreResistances);
        return !dealt.Empty;
    }
}
