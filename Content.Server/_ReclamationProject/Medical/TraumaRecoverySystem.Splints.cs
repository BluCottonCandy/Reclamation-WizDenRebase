// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's TraumaSystem.Splints.
using Content.Shared._ReclamationProject.Medical;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Verbs;

namespace Content.Server._ReclamationProject.Medical;

public sealed partial class TraumaRecoverySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private void InitializeSplints()
    {
        SubscribeLocalEvent<TraumaSplintComponent, AfterInteractEvent>(OnSplintInteract);
        SubscribeLocalEvent<TraumaBodyComponent, GetVerbsEvent<Verb>>(OnSplintVerb);
        SubscribeLocalEvent<TraumaSplintComponent, TraumaSplintDoAfterEvent>(OnSplintFinished);
    }

    private void OnSplintInteract(EntityUid splint, TraumaSplintComponent component, AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not {} patient || !HasComp<TraumaBodyComponent>(patient))
            return;

        args.Handled = true;
        StartSplint(splint, args.User, patient);
    }

    private void OnSplintVerb(EntityUid patient, TraumaBodyComponent component, GetVerbsEvent<Verb> args)
    {
        if (args.CanAccess && args.CanInteract && args.Using is {} splint && HasComp<TraumaSplintComponent>(splint))
            args.Verbs.Add(new Verb { Text = Loc.GetString("trauma-splint-apply-verb"), Act = () => StartSplint(splint, args.User, patient) });
    }

    private void StartSplint(EntityUid splint, EntityUid user, EntityUid patient)
    {
        EntityUid? target = null;
        foreach (var part in _body.EnumerateOrgans<LimbIntegrityComponent>(patient))
        {
            if (DisabledLeg(part, part.Comp1))
            {
                target = part.Owner;
                break;
            }
            if (target == null && HasComp<FractureComponent>(part.Owner))
                target = part.Owner;
        }
        if (target is not {} broken)
        {
            _popup.PopupEntity(Loc.GetString("trauma-splint-no-fracture"), patient, user);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(8),
            new TraumaSplintDoAfterEvent { Part = GetNetEntity(broken) }, splint, patient, splint)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private bool DisabledLeg(EntityUid part, OrganComponent organ) =>
        organ.Category?.Id is "LegLeft" or "LegRight" && TryComp<ScarredLimbComponent>(part, out var scar) &&
        TryComp<LimbIntegrityComponent>(part, out var limb) && scar.Failed &&
        (HasComp<FractureComponent>(part) || scar.MaximumHealth <= 0 || _damage.GetTotalDamage(part) >= limb.CriticalDamage);

    private void OnSplintFinished(EntityUid splint, TraumaSplintComponent component, TraumaSplintDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not {} patient || !HasComp<TraumaBodyComponent>(patient) ||
            !TryGetEntity(args.Part, out var target) || target is not {} part ||
            !TryComp<OrganComponent>(part, out var organ) || organ.Body != patient)
            return;

        // During application a second medic may have treated or removed the chosen limb.
        var disabledLeg = DisabledLeg(part, organ);
        if (!HasComp<FractureComponent>(part) && !disabledLeg)
            return;

        if (disabledLeg && TryComp<ScarredLimbComponent>(part, out var scar) &&
            TryComp<LimbIntegrityComponent>(part, out var limb) && TryComp<DamageableComponent>(part, out var damage))
        {
            scar.MaximumHealth = Math.Max(10, scar.MaximumHealth);
            var fraction = scar.MaximumHealth / 100;
            limb.CriticalDamage = scar.OriginalCritical * fraction;
            limb.SeverDamage = scar.OriginalSever * fraction;
            var targetDamage = FixedPoint2.New(scar.OriginalCritical * (scar.MaximumHealth - 10) / 100);
            var existing = _damage.GetTotalDamage((part, damage));
            if (existing > targetDamage)
                _damage.HealDistributed((part, damage), targetDamage - existing);
            scar.Failed = false;
        }
        RemComp<FractureComponent>(part);
        RefreshFractureSupport(patient);
        _popup.PopupEntity(Loc.GetString("trauma-splint-applied"), patient, args.User);
        args.Handled = true;
        QueueDel(splint);
    }
}
