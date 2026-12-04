// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's TraumaSystem.Effects, TraumaSystem.Healing and TraumaSystem.PermanentHealth.
using System.Linq;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Random;

namespace Content.Server._ReclamationProject.Medical;

[RegisterComponent]
public sealed partial class FractureComponent : Component
{
    [DataField] public float HealingProgress;
    [DataField] public bool Splinted;
}

[RegisterComponent]
public sealed partial class ScarredLimbComponent : Component
{
    [DataField] public float MaximumHealth = 100;
    [DataField] public float OriginalCritical;
    [DataField] public float OriginalSever;
    [DataField] public bool Failed;
}

[RegisterComponent]
public sealed partial class TraumaOrganComponent : Component
{
    [DataField] public float Damage;
    [DataField] public float MaximumHealth = 100;
    [DataField] public bool Failed;
}

[RegisterComponent]
public sealed partial class InternalBleedingComponent : Component
{
    [DataField] public float Rate;
}

public sealed partial class TraumaRecoverySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly BloodstreamSystem _blood = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _move = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    // One roll per burst on a body part; pellets in the same burst share a deadline.
    private bool _applyingFailure;
    private readonly Dictionary<EntityUid, (DamageSpecifier Damage, TimeSpan Due)> _hits = new();
    private readonly List<EntityUid> _ready = new();
    private static readonly TimeSpan Burst = TimeSpan.FromSeconds(0.15);

    private void InitializeInjuries()
    {
        SubscribeLocalEvent<TraumaBodyComponent, RefreshMovementSpeedModifiersEvent>(OnMovement);
        SubscribeLocalEvent<TraumaBodyComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<FractureComponent, OrganGotInsertedEvent>(OnFractureInserted, after: [typeof(HandOrganSystem)]);
        SubscribeLocalEvent<FractureComponent, OrganGotRemovedEvent>(OnFractureRemoved);
    }

    private void QueueInjury(EntityUid limb, DamageSpecifier hit)
    {
        var positive = new DamageSpecifier(hit);
        positive.ClampMin(0);
        if (_hits.TryGetValue(limb, out var existing))
            _hits[limb] = (existing.Damage + positive, existing.Due);
        else
            _hits.Add(limb, (positive, _timing.CurTime + Burst));
    }

    private void ProcessHits()
    {
        if (_hits.Count == 0)
            return;
        foreach (var (part, pending) in _hits)
        {
            if (pending.Due <= _timing.CurTime)
                _ready.Add(part);
        }
        foreach (var part in _ready)
        {
            _hits.Remove(part, out var pending);
            if (TerminatingOrDeleted(part) || MetaData(part).EntityPaused ||
                !TryComp<OrganComponent>(part, out var organ) || organ.Body is not {} patient ||
                !HasComp<TraumaBodyComponent>(patient) || _mobs.IsDead(patient))
                continue;

            var damage = pending.Damage;
            var blunt = damage.DamageDict.GetValueOrDefault("Blunt").Float();
            var pierce = damage.DamageDict.GetValueOrDefault("Piercing").Float();
            var slash = damage.DamageDict.GetValueOrDefault("Slash").Float();
            var total = damage.GetTotal().Float();
            var cross = Math.Clamp((total - 8) * 0.001f, 0, 0.05f);
            var category = organ.Category?.Id;
            if (category is "ArmLeft" or "ArmRight" or "HandLeft" or "HandRight" or "LegLeft" or "LegRight" or "FootLeft" or "FootRight" &&
                !HasComp<FractureComponent>(part) &&
                _random.Prob(Math.Max(cross, Math.Clamp((blunt * 1.4f + pierce * 0.2f + slash * 0.15f - 8) * 0.018f, 0, 0.85f))))
                Fracture(patient, part);

            if (category == "Torso" && _random.Prob(Math.Max(cross, Math.Clamp((blunt * 0.15f + pierce + slash * 0.8f - 2) * 0.02f, 0, 0.8f))))
                AddInternalBleeding(patient, Math.Clamp(total * 0.04f, 0.25f, 1.5f));

            if (TryComp<ParentOrganComponent>(part, out var parent) &&
                _random.Prob(Math.Max(cross, Math.Clamp((blunt * 1.4f + pierce * 0.6f + slash * 0.3f - 10) * 0.015f, 0, 0.8f))))
            {
                var candidates = parent.Children.Where(child => IsInternalOrgan(child, patient)).ToArray();
                if (candidates.Length != 0)
                    InjureOrgan(patient, _random.Pick(candidates), Math.Clamp(total * 0.75f, 5, 45));
            }
        }
        _ready.Clear();
    }

    private bool IsInternalOrgan(EntityUid uid, EntityUid patient) =>
        TryComp<OrganComponent>(uid, out var organ) && organ.Body == patient &&
        organ.Category?.Id is "Lungs" or "Heart" or "Liver" or "Kidneys" or "Eyes" or "Stomach";

    public void Fracture(EntityUid patient, EntityUid part)
    {
        if (!HasComp<TraumaBodyComponent>(patient) || !TryComp<OrganComponent>(part, out var organ) ||
            organ.Body != patient || HasComp<FractureComponent>(part))
            return;
        if (!IsExtremity(organ.Category?.Id))
            return;
        EnsureComp<FractureComponent>(part);
        if (TryComp<LimbIntegrityComponent>(part, out var integrity))
            WearLimb(part, integrity);
        RefreshFractureSupport(patient);
        _popup.PopupEntity(Loc.GetString("reclamation-bone-fracture", ("part", part)), patient, patient);
    }

    private static bool IsExtremity(string? category) => category is "ArmLeft" or "ArmRight" or "HandLeft" or
        "HandRight" or "LegLeft" or "LegRight" or "FootLeft" or "FootRight";

    private void WearLimb(EntityUid uid, LimbIntegrityComponent integrity)
    {
        var scar = EnsureComp<ScarredLimbComponent>(uid);
        if (scar.Failed || scar.MaximumHealth <= 0)
            return;
        if (scar.OriginalCritical == 0)
        {
            scar.OriginalCritical = integrity.CriticalDamage;
            scar.OriginalSever = integrity.SeverDamage;
        }

        scar.Failed = true;
        scar.MaximumHealth = Math.Clamp(scar.MaximumHealth - _random.Next(10, 26), 0, 15);
        var fraction = Math.Max(0.00001f, scar.MaximumHealth / 100);
        integrity.CriticalDamage = scar.OriginalCritical * fraction;
        integrity.SeverDamage = scar.OriginalSever * fraction;
        var injury = _damage.EnsureLimbDamageable(uid);
        var missing = FixedPoint2.NewCeiling(integrity.CriticalDamage) - _damage.GetTotalDamage(injury.AsNullable());
        if (missing <= 0)
            return;
        _applyingFailure = true;
        try
        {
            _damage.ChangeDamage(injury.AsNullable(), new DamageSpecifier { DamageDict = { ["Blunt"] = missing } },
                ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }
        finally
        {
            _applyingFailure = false;
        }
    }

    public void InjureOrgan(EntityUid patient, EntityUid part, float amount)
    {
        if (!HasComp<TraumaBodyComponent>(patient) || !IsInternalOrgan(part, patient) || amount <= 0)
            return;
        var organ = EnsureComp<TraumaOrganComponent>(part);
        organ.Damage = Math.Clamp(organ.Damage + amount, 0, organ.MaximumHealth);
        if (organ.Damage >= organ.MaximumHealth && !organ.Failed)
        {
            organ.Failed = true;
            organ.MaximumHealth = Math.Max(0, organ.MaximumHealth - _random.Next(25, 86));
            organ.Damage = organ.MaximumHealth;
            if (IsFilter(part))
                RefreshFilters(patient);
        }
    }

    public void AddInternalBleeding(EntityUid patient, float amount)
    {
        if (!HasComp<TraumaBodyComponent>(patient) || amount <= 0)
            return;
        var bleeding = EnsureComp<InternalBleedingComponent>(patient);
        bleeding.Rate = Math.Min(4, bleeding.Rate + amount);
    }

    private void HealInjuries()
    {
        var fractures = EntityQueryEnumerator<FractureComponent, OrganComponent>();
        while (fractures.MoveNext(out var part, out var fracture, out var organ))
        {
            if (organ.Body is not {} patient || !HasComp<TraumaBodyComponent>(patient) || _mobs.IsDead(patient))
                continue;
            fracture.HealingProgress += RecoveryPerMinute(patient) / 60f;
            if (fracture.HealingProgress < 100)
                continue;
            RemComp<FractureComponent>(part);
            if (TryComp<ScarredLimbComponent>(part, out var scar) && scar.MaximumHealth > 0 &&
                TryComp<LimbIntegrityComponent>(part, out var integrity) && _damage.GetTotalDamage(part) < integrity.CriticalDamage)
                scar.Failed = false;
            RefreshFractureSupport(patient);
        }
        var organs = EntityQueryEnumerator<TraumaOrganComponent, OrganComponent>();
        while (organs.MoveNext(out var part, out var injury, out var organ))
        {
            if (injury.Damage <= 0 || organ.Body is not {} patient || !HasComp<TraumaBodyComponent>(patient) || _mobs.IsDead(patient))
                continue;
            injury.Damage = Math.Max(0, injury.Damage - RecoveryPerMinute(patient) / 60f);
            if (injury.Damage == 0)
            {
                var wasFailed = injury.Failed;
                injury.Failed = false;
                if (wasFailed && IsFilter(part))
                    RefreshFilters(patient);
                if (injury.MaximumHealth == 100)
                    RemCompDeferred<TraumaOrganComponent>(part);
            }
            else if (organ.Category?.Id is not ("Kidneys" or "Liver"))
                injury.Failed = false;
        }
        ApplyFilterPoison();
        var bleeds = EntityQueryEnumerator<InternalBleedingComponent>();
        while (bleeds.MoveNext(out var patient, out var bleeding))
        {
            if (_mobs.IsDead(patient))
                continue;
            bleeding.Rate = Math.Max(0, bleeding.Rate - 0.04f * RecoveryPerMinute(patient) / 60f);
            if (bleeding.Rate > 0)
                _blood.TryModifyBloodLevel(patient, FixedPoint2.New(-bleeding.Rate));
            else
                RemCompDeferred<InternalBleedingComponent>(patient);
        }
    }

    private void OnMovement(Entity<TraumaBodyComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var factor = 1f;
        foreach (var limb in _body.EnumerateOrgans<FractureComponent>(ent.Owner))
        {
            if (limb.Comp1.Category?.Id is "LegLeft" or "LegRight" or "FootLeft" or "FootRight")
                factor = Math.Min(factor, limb.Comp2.Splinted ? 0.85f : 0.7f);
        }
        args.ModifySpeed(factor);
    }

    private void OnFractureInserted(Entity<FractureComponent> ent, ref OrganGotInsertedEvent args) => RefreshFractureSupport(args.Target);
    private void OnFractureRemoved(Entity<FractureComponent> ent, ref OrganGotRemovedEvent args) => RefreshFractureSupport(args.Target);

    private void RefreshFractureSupport(EntityUid patient)
    {
        _move.RefreshMovementSpeedModifiers(patient);
        foreach (var hand in _body.EnumerateOrgans<HandOrganComponent>(patient))
        {
            var broken = Unusable(hand.Owner) ||
                (TryComp<ChildOrganComponent>(hand.Owner, out var child) && child.Parent is {} arm && Unusable(arm));
            var present = _hands.TryGetHand(patient, hand.Comp2.HandID, out _);
            if (broken && present)
                _hands.RemoveHand(patient, hand.Comp2.HandID);
            else if (!broken && !present)
                _hands.AddHand(patient, hand.Comp2.HandID, hand.Comp2.Data);
        }
    }

    private bool Unusable(EntityUid limb) => HasComp<FractureComponent>(limb) ||
        (TryComp<ScarredLimbComponent>(limb, out var scar) && scar.Failed);

    private void OnRejuvenate(Entity<TraumaBodyComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<InternalBleedingComponent>(ent);
        foreach (var part in _body.EnumerateOrgans<OrganComponent>(ent.Owner))
        {
            _hits.Remove(part.Owner);
            RemComp<FractureComponent>(part.Owner);
            RemComp<TraumaOrganComponent>(part.Owner);
            if (TryComp<ScarredLimbComponent>(part.Owner, out var scar) && TryComp<LimbIntegrityComponent>(part.Owner, out var limb))
            {
                limb.CriticalDamage = scar.OriginalCritical;
                limb.SeverDamage = scar.OriginalSever;
                RemComp<ScarredLimbComponent>(part.Owner);
            }
            if (HasComp<RecoveringLimbComponent>(part.Owner))
                _damage.ClearAllDamage(part.Owner);
        }
        RefreshFractureSupport(ent);
        RefreshFilters((ent.Owner, ent.Comp));
    }
}
