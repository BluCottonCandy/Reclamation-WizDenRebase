using Content.Shared._ReclamationProject.Medieval;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Timing;

namespace Content.Server._ReclamationProject.Medieval;

[RegisterComponent]
public sealed partial class EmbeddedWeaponInjuryComponent : Component
{
    public TimeSpan NextDamage;
    public DamageSpecifier Damage = new();
}

/// <summary>Only weapons currently lodged in a body need recurring damage updates.</summary>
public sealed partial class EmbeddedWeaponSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly AimedHitSystem _aim = default!;
    [Dependency] private readonly MobStateSystem _mob = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<EmbedPassiveDamageComponent, EmbedEvent>(OnEmbed);
        SubscribeLocalEvent<EmbedPassiveDamageComponent, EmbedDetachEvent>(
            (Entity<EmbedPassiveDamageComponent> ent, ref EmbedDetachEvent _) => RemComp<EmbeddedWeaponInjuryComponent>(ent));
    }

    private void OnEmbed(Entity<EmbedPassiveDamageComponent> ent, ref EmbedEvent args)
    {
        if (!HasComp<DamageableComponent>(args.Embedded) || !TryComp<DamageOtherOnHitComponent>(ent, out var hit))
            return;
        var injury = EnsureComp<EmbeddedWeaponInjuryComponent>(ent);
        injury.Damage = hit.Damage * ent.Comp.ThrowingDamageMultiplier;
        injury.NextDamage = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<EmbeddedWeaponInjuryComponent, EmbeddableProjectileComponent>();
        while (query.MoveNext(out var uid, out var wound, out var embed))
        {
            if (wound.NextDamage > _timing.CurTime)
                continue;
            wound.NextDamage = _timing.CurTime + TimeSpan.FromSeconds(1);
            if (embed.EmbeddedIntoUid is not {} patient || TerminatingOrDeleted(patient))
            {
                RemCompDeferred<EmbeddedWeaponInjuryComponent>(uid);
                continue;
            }
            if (_mob.IsDead(patient))
                continue;
            var applied = _damage.ChangeDamage(patient, wound.Damage, interruptsDoAfters: false, reportApplied: true);
            if (applied.AnyPositive() && embed.TargetBodyPart is {} part && _aim.TryFindLimb(patient, part, out var limb))
                _damage.DamageLimb(limb, applied);
        }
    }
}
