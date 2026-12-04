using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Misfits.Ghoul;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Radiation.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Chemistry;

public sealed class GhoulSyringeTest : InteractionTest
{
    [TestCase("N14MobGhoul", "GhoulReversalSyringe")]
    [TestCase("N14MobGhoulGlowing", "GhoulReversalSyringeInfinite")]
    public async Task AdminSyringeRestoresCurrentBody(string prototype, string syringe)
    {
        var target = ToServer(await SpawnTarget(prototype));
        await InteractUsing(syringe);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<HumanoidProfileComponent>(target).Species.Id, Is.EqualTo("Human"));
            Assert.That(SEntMan.HasComponent<GhoulRadiationHealingComponent>(target), Is.False);
            Assert.That(SEntMan.HasComponent<RadiationSourceComponent>(target), Is.False);
        });
    }

    [TestCase("N14RadAwayBloodbag", "hypospray", "RadAway", 20)]
    [TestCase("N14RadXPill", "food", "RadX", 20)]
    [TestCase("PromethineSyringe", "injector", "Promethine", 15)]
    public async Task MedicineSpawnsWithDose(string prototype, string container, string reagent, int expected)
    {
        var item = ToServer(await Spawn(prototype));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(item, container, out _, out var solution), Is.True);
            Assert.That(solution!.GetTotalPrototypeQuantity(reagent).Float(), Is.EqualTo(expected));
        });
    }
}
