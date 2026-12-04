using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._ReclamationProject.Hallucinations;

[ByRefEvent]
public readonly record struct HallucinationConsciousnessChangedEvent(EntityUid Patient);

public sealed partial class HallucinationPainSystem : EntitySystem
{
    private static readonly EntProtoId Collapse = "ReclamationHallucinationCollapse";
    private static readonly EntProtoId Rainbow = "StatusEffectSeeingRainbow";
    private static readonly EntProtoId DrugHigh = "ReclamationDrugHigh";
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly MobStateSystem _mob = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly MobThresholdSystem _thresholds = default!;
    [Dependency] private readonly StatusEffectsSystem _effects = default!;

    public override void Initialize()
    {
        SubscribeNetworkEvent<HallucinationEncounterStartedEvent>((msg, args) =>
        {
            if (args.SenderSession.AttachedEntity is {} user)
                Begin(user, msg.Encounter);
        });
        SubscribeNetworkEvent<HallucinationHitEvent>((msg, args) =>
        {
            if (args.SenderSession.AttachedEntity is {} user)
                Hit(user, msg.Encounter, msg.Ranged);
        });
        SubscribeNetworkEvent<HallucinationEncounterEndedEvent>((msg, args) =>
        {
            if (args.SenderSession.AttachedEntity is {} user)
                Finish(user, msg.Encounter);
        });
        SubscribeLocalEvent<HallucinationCollapseComponent, StatusEffectAppliedEvent>(
            (Entity<HallucinationCollapseComponent> _, ref StatusEffectAppliedEvent ev) => NotifyMedics(ev.Target));
        SubscribeLocalEvent<HallucinationCollapseComponent, StatusEffectRemovedEvent>(OnAwake);
    }

    private void OnAwake(Entity<HallucinationCollapseComponent> effect, ref StatusEffectRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Target))
            return;
        NotifyMedics(args.Target);
        if (!TryComp<HallucinationPainComponent>(args.Target, out var pain))
            return;
        pain.Collapsing = false;
        Finish(args.Target, pain.Encounter);
    }

    private void NotifyMedics(EntityUid patient)
    {
        var ev = new HallucinationConsciousnessChangedEvent(patient);
        RaiseLocalEvent(ref ev);
    }

    public bool Begin(EntityUid user, Guid encounter)
    {
        if (encounter == Guid.Empty || !CanExperience(user) || HasComp<HallucinationPainComponent>(user))
            return false;
        var pain = EnsureComp<HallucinationPainComponent>(user);
        pain.Encounter = encounter;
        pain.Expires = _timing.CurTime + TimeSpan.FromSeconds(22);
        return true;
    }

    private bool CanExperience(EntityUid user) =>
        _mob.IsAlive(user) && !HasComp<SleepingComponent>(user) && !HasComp<HallucinationSuppressionComponent>(user) &&
        !HasComp<GodmodeComponent>(user) &&
        (HasComp<UnstableComponent>(user) || !HasComp<DrugHallucinationResistanceComponent>(user) &&
            (_effects.TryGetStatusEffect(user, Rainbow, out _) || _effects.TryGetStatusEffect(user, DrugHigh, out _)));

    public bool Hit(EntityUid user, Guid encounter, bool ranged)
    {
        if (!TryComp<HallucinationPainComponent>(user, out var pain) || pain.Encounter != encounter || pain.Collapsing ||
            _timing.CurTime >= pain.Expires || _timing.CurTime < pain.NextHitAt || !CanExperience(user) ||
            !_thresholds.TryGetThresholdForState(user, MobState.Critical, out var threshold))
            return false;
        var real = _damage.GetTotalDamage(user).Float();
        if (real >= threshold.Value.Float())
            return false;
        pain.NextHitAt = _timing.CurTime + TimeSpan.FromSeconds(0.15);
        pain.Amount += ranged ? 10f : 25f;
        Dirty(user, pain);
        if (real + pain.Amount >= threshold.Value.Float())
        {
            pain.Amount = 0;
            pain.Collapsing = _effects.TryUpdateStatusEffectDuration(user, Collapse, TimeSpan.FromSeconds(1));
            Dirty(user, pain);
            _thresholds.VerifyThresholds(user);
            if (!pain.Collapsing)
                Finish(user, encounter);
        }
        else
            _thresholds.VerifyThresholds(user);
        return true;
    }

    public void Finish(EntityUid user, Guid encounter)
    {
        if (!TryComp<HallucinationPainComponent>(user, out var pain) || pain.Encounter != encounter || pain.Collapsing)
            return;
        RemComp<HallucinationPainComponent>(user);
        _thresholds.VerifyThresholds(user);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<HallucinationPainComponent>();
        while (query.MoveNext(out var user, out var pain))
        {
            if (_timing.CurTime >= pain.Expires)
                Finish(user, pain.Encounter);
        }
    }
}
