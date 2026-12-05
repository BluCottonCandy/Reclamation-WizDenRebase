using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._ReclamationProject.Medical;
using Content.Server._ReclamationProject.Medical.BioMonitor;
using Content.Shared._ReclamationProject.Medical.BioMonitor;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Metabolism;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Chemistry;

public sealed class TraumaFilterTest : GameTest
{
    [TestCase("Liver")]
    [TestCase("Kidneys")]
    public async Task ChemicalsWaitInEachStageUntilRecovery(string category)
    {
        await CreateTestMap();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        EntityUid patient = default;
        EntityUid injured = default;
        (Entity<SolutionComponent> Solution, string Reagent)[] samples = [];
        try
        {
            await Server.WaitAssertion(() =>
            {
                patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                Assert.That(SEntMan.HasComponent<TraumaBodyComponent>(patient), Is.False);
                Server.PlayerMan.SetAttachedEntity(session, patient);
                Assert.That(SEntMan.HasComponent<TraumaBodyComponent>(patient), Is.True);
                var organs = SEntMan.System<BodySystem>().EnumerateOrgans<OrganComponent>(patient)
                    .ToDictionary(x => x.Comp1.Category!.Value.Id, x => x.Owner);
                injured = organs[category];
                SEntMan.System<TraumaRecoverySystem>().InjureOrgan(patient, injured, 100);
                Assert.That(SComp<FailedMetabolicFiltersComponent>(patient).Count, Is.EqualTo(1));

                Assert.That(SEntMan.System<BioMonitorSystem>().BuildState(patient, patient, BioMonitorSource.Scanner).MetabolismPaused, Is.True);
                samples = [
                    Sample(organs["Lungs"], "Lung", "Oil"),
                    Sample(organs["Stomach"], "stomach", "TableSalt"),
                    Sample(patient, BloodstreamComponent.DefaultBloodSolutionName, "RadAway"),
                    Sample(patient, BloodstreamComponent.DefaultMetabolitesSolutionName, "Water"),
                ];
            });
            await Server.WaitRunTicks(second * 6);
            await Server.WaitAssertion(() =>
            {
                foreach (var (soln, reagent) in samples)
                    Assert.That(soln.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float(), Is.EqualTo(4), reagent);
                Assert.That(SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict["Poison"].Float(), Is.InRange(5, 7));
                // Move natural recovery to its last tick without waiting for an hour of game time.
                SComp<TraumaOrganComponent>(injured).Damage = 0.005f;
            });
            await Server.WaitRunTicks(second * 8);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<FailedMetabolicFiltersComponent>(patient), Is.False);
                Assert.That(SEntMan.System<BioMonitorSystem>().BuildState(patient, patient, BioMonitorSource.Scanner).MetabolismPaused, Is.False);
                foreach (var (soln, reagent) in samples)
                    Assert.That(soln.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float(), Is.LessThan(4), reagent);
                Assert.That(SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict["Poison"].Float(), Is.InRange(5, 7));
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
        }
    }

    private (Entity<SolutionComponent>, string) Sample(EntityUid target, string name, string reagent)
    {
        var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(chemistry.TryGetSolution(target, name, out var soln, out _), Is.True, name);
        Assert.That(chemistry.TryAddReagent(soln!.Value, reagent, 4), Is.True, reagent);
        return (soln.Value, reagent);
    }

    [Test]
    public async Task WorkingTransplantsRestoreOnlyTheirOwnFunction()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var trauma = SEntMan.System<TraumaRecoverySystem>();
            trauma.InitializeBody(patient);
            var organs = SEntMan.System<BodySystem>().EnumerateOrgans<OrganComponent>(patient).ToArray();
            var kidney = organs.Single(x => x.Comp1.Category?.Id == "Kidneys").Owner;
            var liver = organs.Single(x => x.Comp1.Category?.Id == "Liver").Owner;
            var containers = SEntMan.System<SharedContainerSystem>();
            var body = containers.GetContainer(patient, BodyComponent.ContainerID);
            var extraKidney = SSpawnAtPosition(SComp<MetaDataComponent>(kidney).EntityPrototype!.ID, TestMap.GridCoords);
            Assert.That(containers.Insert(extraKidney, body), Is.True);
            trauma.InjureOrgan(patient, kidney, 100);
            Assert.That(SEntMan.HasComponent<FailedMetabolicFiltersComponent>(patient), Is.False);
            Assert.That(containers.Remove(extraKidney, body), Is.True);
            Assert.That(SComp<FailedMetabolicFiltersComponent>(patient).Count, Is.EqualTo(1));
            Assert.That(containers.Remove(liver, body), Is.True);
            Assert.That(SComp<FailedMetabolicFiltersComponent>(patient).Count, Is.EqualTo(2));
            Assert.That(containers.Insert(extraKidney, body), Is.True);
            Assert.That(SComp<FailedMetabolicFiltersComponent>(patient).Count, Is.EqualTo(1));
            Assert.That(containers.Insert(liver, body), Is.True);
            Assert.That(SEntMan.HasComponent<FailedMetabolicFiltersComponent>(patient), Is.False);
        });
    }
}
