#nullable enable annotations

using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.IntegrationTests.Fixtures;
using Content.Server._ReclamationProject.Medical;
using Content.Shared._Shitmed.Targeting;
using Content.Server._ReclamationProject.Medical.BioMonitor;
using Content.Shared._ReclamationProject.Medical.BioMonitor;
using Content.Shared.Body.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class TraumaRecoveryTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> N14UnnaturalRegId = "N14UnnaturalReg";

    private void SetRoomAir()
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(TestMap.MapUid, false, air);
    }

    [TestCase(false, null, false, 1)]
    [TestCase(true, null, false, 3)]
    [TestCase(true, "Bed", false, 3)]
    [TestCase(true, "Chair", true, 3)]
    [TestCase(false, "Mattress", true, 5)]
    [TestCase(true, "MedicalBed", true, 5)]
    [TestCase(true, "DogBed", true, 5)]
    public async Task AttachedLimbHealing(bool perk, string? bed, bool sleep, int expected)
    {
        await CreateTestMap();
        EntityUid patient = default;
        EntityUid limb = default;
        float initial = 0;
        float maximum = 0;
        await Server.WaitAssertion(() =>
        {
            SetRoomAir();
            patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var recovery = SEntMan.System<TraumaRecoverySystem>();
            if (perk)
            {
                var trait = SProtoMan.Index<TraitPrototype>(N14UnnaturalRegId);
                Assert.That(trait.Cost, Is.EqualTo(7));
                foreach (var special in trait.Specials)
                    special.AfterEquip(patient);
            }
            recovery.InitializeBody(patient);
            var leg = SEntMan.System<BodySystem>().EnumerateOrgans<LimbIntegrityComponent>(patient)
                .First(item => item.Comp1.Category?.Id == "LegLeft");
            limb = leg.Owner;
            maximum = leg.Comp2.CriticalDamage;
            var damage = SEntMan.System<DamageableSystem>();
            damage.DamageLimb(limb, new DamageSpecifier { DamageDict = { ["Blunt"] = 3, ["Slash"] = 1 } });
            initial = damage.GetTotalDamage(limb).Float();
            Assert.That(initial, Is.Positive);
            if (bed != null)
                Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(patient, patient, SSpawnAtPosition(bed, TestMap.GridCoords)), Is.True);
            if (sleep)
                Assert.That(SEntMan.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(recovery.RecoveryPerMinute(patient), Is.EqualTo(expected));
        });
        await Server.WaitRunTicks(Server.ResolveDependency<IGameTiming>().TickRate * 7);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<TraumaRecoverySystem>().RecoveryPerMinute(patient), Is.EqualTo(expected));
            var healed = initial - SEntMan.System<DamageableSystem>().GetTotalDamage(limb).Float();
            var perSecond = maximum * expected / 6000;
            Assert.That(healed, Is.InRange(perSecond * 6 - 0.025f, perSecond * 8 + 0.025f));
        });
    }

    [TestCase("MobHuman", true)]
    [TestCase("MobMoth", true)]
    [TestCase("MobReptilian", true)]
    [TestCase("N14MobGhoul", true)]
    [TestCase("MobMouse", false)]
    public async Task TraumaFollowsEligibleBodies(string prototype, bool eligible)
    {
        await CreateTestMap();
        EntityUid patient = default;
        EntityUid arm = default;
        EntityUid heart = default;
        await Server.WaitAssertion(() =>
        {
            SetRoomAir();
            patient = SSpawnAtPosition(prototype, TestMap.GridCoords);
            var trauma = SEntMan.System<TraumaRecoverySystem>();
            trauma.InitializeBody(patient);
            Assert.That(SEntMan.HasComponent<TraumaBodyComponent>(patient), Is.EqualTo(eligible));
            if (!eligible)
                return;
            var organs = SEntMan.System<BodySystem>().EnumerateOrgans<OrganComponent>(patient).ToArray();
            arm = organs.Single(p => p.Comp1.Category?.Id == "ArmLeft").Owner;
            heart = organs.Single(p => p.Comp1.Category?.Id == "Heart").Owner;
            trauma.Fracture(patient, arm);
            trauma.InjureOrgan(patient, heart, 105);
            trauma.AddInternalBleeding(patient, 1.5f);
            var scar = SComp<TraumaOrganComponent>(heart);
            Assert.That(scar.MaximumHealth, Is.InRange(15f, 75f));
            Assert.That(scar.Failed, Is.True);
            Assert.That(SComp<ScarredLimbComponent>(arm).MaximumHealth, Is.EqualTo(15));
            var scan = SEntMan.System<BioMonitorSystem>().BuildState(patient, patient, BioMonitorSource.Scanner);
            Assert.That(scan.InternalBleeding, Is.True);
            Assert.That(scan.Parts.Single(p => p.Part == (ushort) TargetBodyPart.LeftArm).Fracture, Is.True);
            Assert.That(scan.Parts.Single(p => p.Part == (ushort) TargetBodyPart.Torso).OrganInjuries, Has.Count.EqualTo(1));
        });
        if (!eligible)
            return;
        await Server.WaitRunTicks(Server.ResolveDependency<IGameTiming>().TickRate * 3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BloodstreamSystem>().GetBloodLevel(patient), Is.LessThan(1));
            Assert.That(SComp<FractureComponent>(arm).HealingProgress, Is.Positive);
            var scar = SComp<TraumaOrganComponent>(heart);
            Assert.That(scar.Damage, Is.LessThan(scar.MaximumHealth));
            Assert.That(scar.MaximumHealth, Is.LessThan(100));
        });
    }

    [TestCase("MobHuman")]
    [TestCase("MobMoth")]
    [TestCase("MobReptilian")]
    [TestCase("N14MobGhoul")]
    public async Task TraumaBodyHasAnHourBeforeRot(string prototype)
    {
        await CreateTestMap();
        EntityUid patient = default;
        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        await Server.WaitAssertion(() =>
        {
            SetRoomAir();
            patient = SSpawnAtPosition(prototype, TestMap.GridCoords);
            var ordinaryBody = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Assert.That(SComp<PerishableComponent>(ordinaryBody).RotAfter, Is.EqualTo(TimeSpan.FromMinutes(10)));
            SEntMan.System<TraumaRecoverySystem>().InitializeBody(patient);
            Assert.That(SComp<PerishableComponent>(patient).RotAfter, Is.EqualTo(TimeSpan.FromHours(1)));
            SEntMan.System<DamageableSystem>().ChangeDamage(patient,
                new DamageSpecifier { DamageDict = { ["Heat"] = 400 } }, ignoreResistances: true);
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(patient), Is.True);
            // Advance the accumulated decay time and let the normal server update cross the threshold.
            SEntMan.System<SharedRottingSystem>().ReduceAccumulator(patient, -TimeSpan.FromSeconds(3585));
        });
        await Server.WaitRunTicks(second * 6);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<RottingComponent>(patient), Is.False));
        await Server.WaitRunTicks(second * 12);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<RottingComponent>(patient), Is.True));
    }

    [Test]
    public async Task PerkTreatsWholeBodyDamageInCritical()
    {
        await CreateTestMap();
        EntityUid patient = default;
        float initial = 0;
        await Server.WaitAssertion(() =>
        {
            SetRoomAir();
            patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var damage = SEntMan.System<DamageableSystem>();
            foreach (var special in SProtoMan.Index<TraitPrototype>(N14UnnaturalRegId).Specials)
                special.AfterEquip(patient);
            damage.ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Heat"] = 110 } }, ignoreResistances: true);
            Assert.That(SEntMan.System<MobStateSystem>().IsCritical(patient), Is.True);
            initial = damage.GetAllDamage(patient).DamageDict["Heat"].Float();
        });
        await Server.WaitRunTicks(Server.ResolveDependency<IGameTiming>().TickRate * 4);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict["Heat"].Float(), Is.LessThan(initial)));
    }
}
