#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Metabolism;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverPlumbingTest : GameTest
{
    [TestCase("N14ToiletWater", "Water", 0)]
    [TestCase("N14ToiletDirty", "WaterDirty", 20)]
    [TestCase("N14ToiletIrradiated", "WaterIrradiated", 20)]
    public async Task CollectAndDrinkBowlWater(string prototype, string water, int toxin)
    {
        var coords = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f));
        EntityUid user = default, bowl = default;
        var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
        await Server.WaitAssertion(() =>
        {
            bowl = SSpawnAtPosition(prototype, coords);
            user = SSpawnAtPosition("MobHuman", coords);
            // Observe the swallowed mixture before digestion moves individual reagents into the blood.
            Assert.That(SEntMan.System<BodySystem>().TryGetOrgansWithComponent<StomachComponent>(user, out var stomachs));
            SEntMan.RemoveComponent<MetabolizerComponent>(stomachs.Single().Owner);
            var beaker = SSpawnAtPosition("Beaker", coords);
            var spoon = SSpawnAtPosition("Spoon", coords);
            var hands = SEntMan.System<SharedHandsSystem>();
            var interaction = SEntMan.System<SharedInteractionSystem>();
            var source = SComp<SolutionComponent>(bowl).Solution;
            Assert.That(source.GetTotalPrototypeQuantity(water).Int(), Is.EqualTo(200 - toxin));
            Assert.That(source.GetTotalPrototypeQuantity("GastroToxin").Int(), Is.EqualTo(toxin));
            Assert.That(SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(bowl), Is.False);
            Assert.That(hands.TryPickupAnyHand(user, beaker), Is.True);
            Assert.That(interaction.InteractUsing(user, beaker, bowl, coords), Is.True);
            Assert.That(chemistry.TryGetSolution(beaker, "beaker", out _, out var sample), Is.True);
            Assert.That(sample!.Volume.Float(), Is.Positive);
            Assert.That(sample.GetTotalPrototypeQuantity("GastroToxin").Float(),
                Is.EqualTo(sample.Volume.Float() * toxin / 200).Within(0.02f));
            Assert.That(sample.GetTotalPrototypeQuantity(water).Float() + sample.GetTotalPrototypeQuantity("GastroToxin").Float(),
                Is.EqualTo(sample.Volume.Float()).Within(0.01f));
            Assert.That(SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(bowl), Is.True);
            Assert.That(hands.TryPickupAnyHand(user, spoon), Is.True);
            Assert.That(interaction.InteractUsing(user, spoon, bowl, coords), Is.True);
        });
        await Server.WaitRunTicks(SGameTiming.TickRate * 2 + 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<BodySystem>().TryGetOrgansWithComponent<StomachComponent>(user, out var organs));
            var stomach = organs.Single();
            Assert.That(chemistry.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var swallowed));
            Assert.That(swallowed!.GetTotalPrototypeQuantity(water).Float(), Is.Positive);
            Assert.That(swallowed.GetTotalPrototypeQuantity("GastroToxin").Float() > 0, Is.EqualTo(toxin > 0));
            Assert.That(SEntMan.Deleted(bowl), Is.False);
        });
    }

    [TestCase("N14Sink", 200, 0, 100, "Water")]
    [TestCase("N14SinkFilledWater", 200, 200, 200, "Water")]
    [TestCase("N14SinkFilledWaterDirty", 200, 200, 200, "WaterDirty")]
    [TestCase("N14SinkFilledWaterIrradiated", 200, 200, 200, "WaterIrradiated")]
    [TestCase("SinkWide", 480, 480, 120, "Water")]
    [TestCase("SinkEmpty", 480, 0, 120, "Water")]
    public async Task SupplyAndDrainAreSeparate(string id, int capacity, int volume, int drainCapacity, string water)
    {
        var coords = (await Pair.CreateTestMap()).GridCoords;
        await Server.WaitAssertion(() =>
        {
            var sink = SSpawnAtPosition(id, coords);
            var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(chemistry.TryGetSolution(sink, "tank", out _, out var tank));
            Assert.That(tank!.MaxVolume.Int(), Is.EqualTo(capacity));
            Assert.That(tank.GetTotalPrototypeQuantity(water).Int(), Is.EqualTo(volume));
            Assert.That(chemistry.TryGetSolution(sink, "drainBuffer", out var drain, out var waste));
            Assert.That(waste!.MaxVolume.Int(), Is.EqualTo(drainCapacity));
            Assert.That(chemistry.TryAddReagent(drain!.Value, "WaterDirty", 5));
            Assert.That(tank.Volume.Int(), Is.EqualTo(volume));
            Assert.That(waste.Volume.Int(), Is.EqualTo(5));
        });
    }
}
