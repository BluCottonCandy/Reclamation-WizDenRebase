#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CCVar;
using Content.Server._Misfits.NPC;
using Content.Server.NPC.Pathfinding;
using Content.Server.Spawners.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Gatherable.Components;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverCaveSpawnerTest : GameTest
{
    private static readonly ProtoId<TagPrototype> SampleTaker = "PlantSampleTaker";

    [TestPrototypes]
    private const string ReliableFungusHarvest = """
        - type: entity
          id: TestCaveFungusHarvest
          parent: N14WastelandFloraWildCaveFungus
          components:
          - type: Gatherable
            loot:
              All:
                id: FoodSpaceshroom
                prob: 1
                amount: 1
              PlantSampleTaker:
                id: N14FloraWildCaveFungusClippingSeed
                prob: 1
        """;

    [Test]
    public async Task RockMarkerCanSpawnSharedBarricadeOrNestedCaveMarker()
    {
        var map = await Pair.CreateTestMap(initialized: false);
        var tile = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        await Server.WaitAssertion(() =>
        {
            var spawner = SSpawnAtPosition("RandomRockSpawner", tile);
            var props = SComp<RandomSpawnerComponent>(spawner);
            Assert.That(props.RarePrototypes.Select(id => id.Id), Does.Contain("Barricade"));
            Assert.That(props.RarePrototypes.Select(id => id.Id), Does.Contain("N14SpawnMobGiantAnt"));
            var other = SSpawnAtPosition("RandomRockSpawner", tile);
            var ant = SComp<RandomSpawnerComponent>(other);
            props.RareChance = ant.RareChance = 1;
            props.RarePrototypes = ["Barricade"];
            ant.RarePrototypes = ["N14SpawnMobGiantAnt"];
            SEntMan.System<SharedMapSystem>().InitializeMap(map.MapId);
            var ids = SEntMan.System<EntityLookupSystem>().GetEntitiesInRange(tile, 1f)
                .Select(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID).ToArray();
            Assert.That(ids, Does.Contain("Barricade"));
            Assert.That(ids, Does.Contain("N14MobGiantAnt"));
        });
    }

    [Test]
    public async Task CaveMarkersSpawnOneAnimalEach()
    {
        var tile = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f, 0.5f));
        var species = new (string Marker, string Animal)[]
        {
            ("N14SpawnMobGiantAnt", "N14MobGiantAnt"),
            ("N14SpawnMobGiantFireAnt", "N14MobGiantFireAnt"),
            ("N14SpawnMobRadroach", "N14MobRadroach"),
            ("N14SpawnMobPigrat", "N14MobPigrat"),
            ("N14SpawnMobFeralGhoul", "N14MobGhoulFeral"),
            ("N14SpawnMobFeralGhoulRotter", "N14MobGhoulFeralRotter"),
            ("N14SpawnMobFeralGhoulReaver", "N14MobGhoulFeralReaver"),
            ("N14SpawnMobCazador", "N14MobCazador"),
            ("N14SpawnMobBloatfly", "N14MobBloatfly"),
        };

        await Server.WaitAssertion(() =>
        {
            var lookup = SEntMan.System<EntityLookupSystem>();
            foreach (var (marker, animal) in species)
            {
                var spawner = SSpawnAtPosition(marker, tile);
                Assert.That(SEntMan.IsQueuedForDeletion(spawner), Is.True, marker);
                var spawned = lookup.GetEntitiesInRange(tile, 1f)
                    .Where(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID == animal).ToArray();
                Assert.That(spawned, Has.Length.EqualTo(1), animal);
                Assert.That(SComp<NPCPathfindingBudgetComponent>(spawned[0]).NodesPerUpdate, Is.EqualTo(225), animal);
                Assert.That(SEntMan.HasComponent<ProximityNPCComponent>(spawned[0]), Is.True, animal);
            }
        });
    }

    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public async Task OnlyHarvestToolsGiveSpores(bool clippers, bool melee)
    {
        var tile = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f, 0.5f));
        await Server.WaitAssertion(() =>
        {
            var harvester = SSpawnAtPosition("MobHuman", tile);
            var fungus = SSpawnAtPosition("TestCaveFungusHarvest", tile);
            var plant = SComp<GatherableComponent>(fungus);
            var ordinary = ((EntSelector) plant.Loot!["All"]).Id;
            var spores = ((EntSelector) plant.Loot[SampleTaker.Id]).Id;
            if (!clippers)
                SEntMan.System<TagSystem>().AddTag(harvester, SampleTaker);

            if (melee)
            {
                var tool = clippers ? SSpawnAtPosition("HydroponicsToolClippers", tile) : harvester;
                SEntMan.EventBus.RaiseLocalEvent(fungus, new AttackedEvent(tool, harvester, tile));
            }
            else
            {
                var use = new ActivateInWorldEvent(harvester, fungus, true);
                SEntMan.EventBus.RaiseLocalEvent(fungus, use);
                Assert.That(use.Handled, Is.True);
            }

            var results = SEntMan.System<EntityLookupSystem>().GetEntitiesInRange(tile, 1f)
                .Select(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID).ToArray();
            Assert.That(results.Count(id => id == ordinary.Id), Is.EqualTo(1));
            Assert.That(results.Count(id => id == spores.Id), Is.EqualTo(clippers ? 1 : 0));
        });
    }

    [TestCase("N14MobGiantFireAnt", 5, "FireToxin")]
    [TestCase("N14MobCazador", 6, "CazadorVenom")]
    public async Task VenomousCaveAnimalsHaveTheirBiteAndVenom(string animal, int damage, string reagent)
    {
        var tile = (await Pair.CreateTestMap()).GridCoords.Offset(new Vector2(0.5f, 0.5f));
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawnAtPosition(animal, tile);
            Assert.That(SComp<MeleeWeaponComponent>(mob).Damage.GetTotal().Float(), Is.EqualTo(damage));
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(mob, "melee", out _, out var venom), Is.True);
            Assert.That(venom!.GetTotalPrototypeQuantity(new ProtoId<ReagentPrototype>(reagent)).Float(), Is.EqualTo(10));
        });
    }

    [Test]
    public async Task SmallPathBudgetCanFinishAcrossSeveralUpdates()
    {
        await OverrideCVar(Side.Server, CCVars.PathfindingEnabled, true);
        var map = await Pair.CreateTestMap();
        var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        var end = start.Offset(new Vector2(12, 0));
        EntityUid ant = default;
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            for (var x = 1; x <= 12; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), map.Tile.Tile);
            ant = SSpawnAtPosition("N14MobGiantAnt", start);
            SComp<NPCPathfindingBudgetComponent>(ant).NodesPerUpdate = 1;
        });
        await Server.WaitRunTicks(40);

        Task<PathResultEvent> route = null!;
        await Server.WaitPost(() =>
        {
            route = SEntMan.System<PathfindingSystem>().GetPath(ant, start, end, 0, CancellationToken.None);
        });
        await Server.WaitRunTicks(120);
        Assert.That(route.IsCompletedSuccessfully, Is.True);
        Assert.That((await route).Result, Is.EqualTo(PathResult.Path));
    }
}
