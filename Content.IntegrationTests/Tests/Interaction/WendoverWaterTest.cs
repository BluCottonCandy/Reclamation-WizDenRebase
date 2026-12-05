#nullable enable
using System;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Gravity;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Gravity;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverWaterTest : GameTest
{
    [TestCase("N14FloorWaterDeep", "Water", 0.2f)]
    [TestCase("N14FloorWaterSewerMedium", "WaterDirty", 0.4f)]
    [TestCase("N14FloorWaterSaltShallow", "WaterSalt", 0.6f)]
    public async Task DrawAndRefill(string id, string reagent, float wadingSpeed)
    {
        var coords = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f));
        var chemical = new ProtoId<ReagentPrototype>(reagent);
        EntityUid pool = default;
        TimeSpan lastRefill = default;
        await Server.WaitAssertion(() =>
        {
            var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
            pool = SSpawnAtPosition(id, coords);
            var speed = SComp<SpeedModifierContactsComponent>(pool);
            Assert.That(speed.WalkSpeedModifier, Is.EqualTo(wadingSpeed));
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(wadingSpeed));
            Assert.That(SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(pool), Is.False);
            var source = SComp<SolutionComponent>(pool);
            Assert.That(source.Solution.Volume.Int(), Is.EqualTo(7680));
            Assert.That(source.Solution.GetTotalPrototypeQuantity(chemical).Int(), Is.EqualTo(7680));

            var user = SSpawnAtPosition("MobHuman", coords);
            var beaker = SSpawnAtPosition("Beaker", coords);
            SEntMan.EventBus.RaiseLocalEvent(beaker, new AfterInteractEvent(user, beaker, pool, coords, true));
            Assert.That(chemistry.TryGetSolution(beaker, "beaker", out _, out var filled), Is.True);
            var collected = filled!.GetTotalPrototypeQuantity(chemical);
            Assert.That(collected.Float(), Is.Positive);
            Assert.That((source.Solution.Volume + collected).Int(), Is.EqualTo(7680));
            Assert.That(SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(pool), Is.True);
            // Leave room for exactly two full pulses and one partial pulse.
            chemistry.SplitSolution((pool, source), 225 - collected);
            Assert.That(source.Solution.Volume.Int(), Is.EqualTo(7455));
        });

        await Server.WaitRunTicks(SGameTiming.TickRate + 2);
        await Server.WaitAssertion(() => Assert.That(SComp<SolutionComponent>(pool).Solution.Volume.Int(), Is.EqualTo(7555)));
        await Server.WaitRunTicks(2 * SGameTiming.TickRate + 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<SolutionComponent>(pool).Solution.GetTotalPrototypeQuantity(chemical).Int(), Is.EqualTo(7680));
            Assert.That(SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(pool), Is.False);
            lastRefill = SComp<SolutionRegenerationComponent>(pool).NextRegenTime;
        });
        await Server.WaitRunTicks(SGameTiming.TickRate + 2);
        await Server.WaitAssertion(() => Assert.That(SComp<SolutionRegenerationComponent>(pool).NextRegenTime, Is.EqualTo(lastRefill)));
    }

    [Test]
    public async Task WadingPutsOutFire()
    {
        var map = await Pair.CreateTestMap();
        var coords = map.GridCoords.Offset(new Vector2(0.5f));
        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid);
            SEntMan.System<GravitySystem>().EnableGravity(map.Grid, gravity);
            var shore = coords.Offset(new Vector2(1, 0));
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid, map.Grid.Comp, shore, map.Tile.Tile);
            mob = SSpawnAtPosition("MobHuman", shore);
            SSpawnAtPosition("N14FloorWaterSewerDeep", coords);
            var fire = SComp<FlammableComponent>(mob);
            SEntMan.System<FlammableSystem>().SetFireStacks(mob, fire.MaximumFireStacks, fire, ignite: true);
            Assert.That(fire.OnFire, Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(mob, coords);
        });
        await Server.WaitRunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var fire = SComp<FlammableComponent>(mob);
            Assert.That(fire.OnFire, Is.False);
            Assert.That(fire.FireStacks, Is.LessThanOrEqualTo(0f));
        });
    }
}
