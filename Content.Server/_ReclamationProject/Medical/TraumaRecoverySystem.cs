// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's TraumaSystem.Healing.
using System.Linq;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Bed.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._ReclamationProject.Medical;

[RegisterComponent]
public sealed partial class TraumaRegenerationComponent : Component;

[RegisterComponent]
public sealed partial class TraumaBodyComponent : Component
{
    [DataField] public bool ExpectsLiver;
    [DataField] public bool ExpectsKidneys;
}

[RegisterComponent]
public sealed partial class RecoveringLimbComponent : Component
{
    // Carry fractional damage forward so small or mixed injuries heal at the correct rate.
    [DataField] public float UnspentHealing;
}

public sealed partial class TraumaRecoverySystem : EntitySystem
{
    [Dependency] private InitialBodySystem _anatomy = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly BodySystem _body = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    private TimeSpan _nextRecovery;

    public override void Initialize()
    {
        InitializeInjuries();
        InitializeSplints();
        SubscribeLocalEvent<TraumaBodyComponent, OrganInsertedIntoEvent>(OnFilterInserted);
        SubscribeLocalEvent<TraumaBodyComponent, OrganRemovedFromEvent>(OnFilterRemoved);
        SubscribeLocalEvent<HumanoidProfileComponent, PlayerAttachedEvent>((uid, _, _) => InitializeBody(uid));
        SubscribeLocalEvent<TraumaRegenerationComponent, ComponentStartup>((uid, _, _) => InitializeBody(uid));
        SubscribeLocalEvent<LimbIntegrityComponent, DamageChangedEvent>(OnLimbDamage);
        SubscribeLocalEvent<LimbIntegrityComponent, OrganGotInsertedEvent>(OnInserted, after: [typeof(HandOrganSystem)]);
    }

    public void InitializeBody(EntityUid uid)
    {
        if (HasComp<TraumaBodyComponent>(uid) || !HasComp<HumanoidProfileComponent>(uid) ||
            !_body.EnumerateOrgans<LungComponent>(uid).Any())
            return;

        var trauma = EnsureComp<TraumaBodyComponent>(uid);
        _rotting.SetRotDelay(uid, TimeSpan.FromHours(1));
        if (TryComp<InitialBodyComponent>(uid, out var anatomy))
        {
            trauma.ExpectsLiver = _anatomy.ExpectsOrgan((uid, anatomy), "Liver");
            trauma.ExpectsKidneys = _anatomy.ExpectsOrgan((uid, anatomy), "Kidneys");
        }
        RefreshFilters((uid, trauma), recordAnatomy: true);
        foreach (var limb in _body.EnumerateOrgans<LimbIntegrityComponent>(uid))
            TrackIfInjured(limb.Owner, uid);
    }

    private void OnLimbDamage(Entity<LimbIntegrityComponent> limb, ref DamageChangedEvent args)
    {
        if ((!args.DamageIncreased && args.DamageDelta != null) || !TryComp<OrganComponent>(limb, out var organ) ||
            organ.Body is not {} body || !HasComp<TraumaBodyComponent>(body))
            return;

        TrackIfInjured(limb, body);
        if (_applyingFailure)
            return;

        if (args.DamageIncreased && args.DamageDelta is {} hit)
        {
            QueueInjury(limb, hit);
            if (IsExtremity(organ.Category?.Id) && _damage.GetTotalDamage((limb.Owner, args.Damageable)) >= limb.Comp.CriticalDamage)
            {
                WearLimb(limb, limb.Comp);
                RefreshFractureSupport(body);
            }
        }
    }

    private void OnInserted(Entity<LimbIntegrityComponent> limb, ref OrganGotInsertedEvent args)
        => TrackIfInjured(limb, args.Target);

    private void TrackIfInjured(EntityUid limb, EntityUid body)
    {
        if (HasComp<TraumaBodyComponent>(body) && TryComp<DamageableComponent>(limb, out var damage) &&
            _damage.GetTotalDamage((limb, damage)) > 0)
            EnsureComp<RecoveringLimbComponent>(limb);
    }

    public float RecoveryPerMinute(EntityUid patient)
    {
        if (HasComp<SleepingComponent>(patient) && TryComp<BuckleComponent>(patient, out var buckle) &&
            buckle.BuckledTo is {} bed && HasComp<HealOnBuckleComponent>(bed))
            return 5;

        return HasComp<TraumaRegenerationComponent>(patient) ? 3 : 1;
    }

    public override void Update(float frameTime)
    {
        ProcessHits();
        if (_timing.CurTime < _nextRecovery)
            return;
        _nextRecovery = _timing.CurTime + TimeSpan.FromSeconds(1);
        HealInjuries();
        var query = EntityQueryEnumerator<RecoveringLimbComponent, LimbIntegrityComponent, OrganComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var recovery, out var integrity, out var organ, out var damage))
        {
            if (organ.Body is not {} patient || !HasComp<TraumaBodyComponent>(patient) || _damage.GetTotalDamage((uid, damage)) == 0)
            {
                RemCompDeferred<RecoveringLimbComponent>(uid);
                continue;
            }
            if (_mobs.IsDead(patient))
                continue;

            recovery.UnspentHealing += integrity.CriticalDamage * RecoveryPerMinute(patient) / 6000f;
            if (recovery.UnspentHealing < 0.01f)
                continue;
            var applied = _damage.HealDistributed((uid, damage), -recovery.UnspentHealing);
            recovery.UnspentHealing = Math.Max(0, recovery.UnspentHealing + applied.GetTotal().Float());
            if (TryComp<ScarredLimbComponent>(uid, out var scar) && scar.Failed && scar.MaximumHealth > 0 &&
                _damage.GetTotalDamage((uid, damage)) < integrity.CriticalDamage && !HasComp<FractureComponent>(uid))
            {
                scar.Failed = false;
                RefreshFractureSupport(patient);
            }
        }
    }
}
