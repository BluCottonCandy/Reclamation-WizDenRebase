using Content.Shared._Misfits.Talents;
using Content.Shared._Misfits.Talents.Components;
using Content.Shared.Damage.Components;

namespace Content.Shared.Damage.Systems;

public sealed partial class DamageableSystem
{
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

        var result = ChangeDamage(target, damage, ignoreResistances, origin: attacker);
        if (!spend)
            return result;

        if (!result.AnyPositive())
            fortune!.BonusStrikeReady = true;
        else if (!TerminatingOrDeleted(target.Owner))
            result += ChangeDamage(target, damage, ignoreResistances, origin: attacker);

        Dirty(attacker, fortune!);
        return result;
    }

    public bool TryChangeWeaponDamage(Entity<DamageableComponent?> target, DamageSpecifier damage,
        out DamageSpecifier dealt, bool ignoreResistances = false, EntityUid? origin = null)
    {
        dealt = ChangeWeaponDamage(target, damage, origin, ignoreResistances);
        return !dealt.Empty;
    }
}
