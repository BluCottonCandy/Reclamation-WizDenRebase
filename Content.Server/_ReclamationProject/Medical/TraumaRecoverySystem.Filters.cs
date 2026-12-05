// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's TraumaSystem.FilterFailure.
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Metabolism;

namespace Content.Server._ReclamationProject.Medical;

public sealed partial class TraumaRecoverySystem
{
    private bool IsFilter(EntityUid part) =>
        TryComp<OrganComponent>(part, out var organ) && organ.Category?.Id is "Liver" or "Kidneys";

    private void OnFilterInserted(Entity<TraumaBodyComponent> patient, ref OrganInsertedIntoEvent args)
    {
        if (IsFilter(args.Organ))
            RefreshFilters(patient.AsNullable());
    }

    private void OnFilterRemoved(Entity<TraumaBodyComponent> patient, ref OrganRemovedFromEvent args)
    {
        if (!TerminatingOrDeleted(patient) && IsFilter(args.Organ))
            RefreshFilters(patient.AsNullable());
    }

    private void RefreshFilters(Entity<TraumaBodyComponent?> patient, bool recordAnatomy = false)
    {
        if (!Resolve(patient, ref patient.Comp, false))
            return;

        var expectsLiver = patient.Comp.ExpectsLiver;
        var expectsKidneys = patient.Comp.ExpectsKidneys;
        var hasLiver = false;
        var hasKidneys = false;
        foreach (var part in _body.EnumerateOrgans<OrganComponent>(patient.Owner))
        {
            if (part.Comp1.Category?.Id is not ("Liver" or "Kidneys"))
                continue;
            var functional = !TryComp<TraumaOrganComponent>(part.Owner, out var injury) ||
                (!injury.Failed && injury.Damage < injury.MaximumHealth);
            if (part.Comp1.Category?.Id == "Liver")
            {
                expectsLiver = true;
                hasLiver |= functional;
            }
            else
            {
                expectsKidneys = true;
                hasKidneys |= functional;
            }
        }

        if (recordAnatomy)
        {
            patient.Comp.ExpectsLiver = expectsLiver;
            patient.Comp.ExpectsKidneys = expectsKidneys;
        }
        var failures = (expectsLiver && !hasLiver ? 1 : 0) + (expectsKidneys && !hasKidneys ? 1 : 0);
        if (failures == 0)
            RemComp<FailedMetabolicFiltersComponent>(patient);
        else
            EnsureComp<FailedMetabolicFiltersComponent>(patient).Count = failures;
    }

    private void ApplyFilterPoison()
    {
        var patients = EntityQueryEnumerator<FailedMetabolicFiltersComponent>();
        while (patients.MoveNext(out var patient, out var failure))
        {
            if (_mobs.IsDead(patient))
                continue;
            _damage.ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Poison"] = failure.Count } },
                ignoreResistances: true, interruptsDoAfters: false, ignoreGlobalModifiers: true);
        }
    }
}
