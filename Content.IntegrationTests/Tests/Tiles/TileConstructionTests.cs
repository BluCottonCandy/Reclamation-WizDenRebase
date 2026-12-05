using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chemistry.Components;
using Content.Shared.Maps;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using System.IO;
using System.Linq;

namespace Content.IntegrationTests.Tests.Tiles;

public sealed class TileConstructionTests : InteractionTest
{
    /// <summary>
    /// Test placing and cutting a single lattice.
    /// </summary>
    [Test]
    public async Task PlaceThenCutLattice()
    {
        await AssertTile(Plating);
        await AssertTile(Plating, PlayerCoords);
        AssertGridCount(1);
        await SetTile(null);
        await InteractUsing(Rod);
        await AssertTile(Lattice);
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Null);
        await InteractUsing(Cut);
        await AssertTile(null);
        await AssertEntityLookup((Rod, 1));
        AssertGridCount(1);
    }

    /// <summary>
    /// Test placing and cutting a single lattice in space (not adjacent to any existing grid.
    /// </summary>
    [Test]
    public async Task CutThenPlaceLatticeNewGrid()
    {
        await AssertTile(Plating);
        await AssertTile(Plating, PlayerCoords);
        AssertGridCount(1);

        // Remove grid
        await SetTile(null);
        await SetTile(null, PlayerCoords);
        Assert.That(MapData.Grid.Comp.Deleted);
        AssertGridCount(0);

        // Place Lattice
        var oldPos = TargetCoords;
        TargetCoords = SEntMan.GetNetCoordinates(new EntityCoordinates(MapData.MapUid, 1, 0));
        await InteractUsing(Rod);
        TargetCoords = oldPos;
        await AssertTile(Lattice);
        AssertGridCount(1);

        // Cut lattice
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Null);
        await InteractUsing(Cut);
        await AssertTile(null);
        AssertGridCount(0);

        await AssertEntityLookup((Rod, 1));
    }

    /// <summary>
    /// Test space -> floor -> plating
    /// </summary>
    [Test]
    public async Task FloorConstructDeconstruct()
    {
        await AssertTile(Plating);
        await AssertTile(Plating, PlayerCoords);
        AssertGridCount(1);

        // Remove grid
        await SetTile(null);
        await SetTile(null, PlayerCoords);
        Assert.That(MapData.Grid.Comp.Deleted);
        AssertGridCount(0);

        // Space -> Lattice
        var oldPos = TargetCoords;
        TargetCoords = SEntMan.GetNetCoordinates(new EntityCoordinates(MapData.MapUid, 1, 0));
        await InteractUsing(Rod);
        TargetCoords = oldPos;
        await AssertTile(Lattice);
        AssertGridCount(1);

        // Lattice -> Plating
        await InteractUsing(FloorItem);
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Null);
        await AssertTile(Plating);
        AssertGridCount(1);

        // Plating -> Tile
        await InteractUsing(FloorItem);
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Null);
        await AssertTile(Floor);
        AssertGridCount(1);

        // Tile -> Plating
        await InteractUsing(Pry);
        await AssertTile(Plating);
        AssertGridCount(1);

        await AssertEntityLookup((FloorItem, 1));
    }

    /// <summary>
    /// Test snowPlating -> floor -> snowPlating using tilestacking
    /// </summary>
    [Test]
    public async Task BrassPlatingPlace()
    {
        await SetTile(PlatingSnow);

        // Snow Plating -> Tile
        await InteractUsing(FloorItem);
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Null);
        await AssertTile(Floor);
        AssertGridCount(1);

        // Tile -> Snow Plating
        await InteractUsing(Pry);
        await AssertTile(PlatingSnow);
        AssertGridCount(1);
        await AssertEntityLookup((FloorItem, 1));
    }

    [TestCase("FloorTileItemSteel", "FloorSteel")]
    [TestCase("FloorTileItemWoodOak", "FloorWoodOak")]
    public async Task PryFloorOffWastelandRoad(string stack, string flooring)
    {
        const string road = "FloorMS13ConcreteIndustrial";
        await SetTile(road);
        await InteractUsing(stack);
        await AssertTile(flooring);
        await InteractUsing(Pry);
        await AssertTile(road);
        await AssertEntityLookup((stack, 1));
    }

    [Test]
    public async Task ShovelWendoverDirt()
    {
        await SetTile("WendoverFloorDirt");
        await InteractUsing("Shovel");
        await AssertTile("WendoverPlating");
        await AssertEntityLookup(("FloorTileItemDirt", 1));

        await SetTile("FloorDirt");
        await InteractUsing("Shovel");
        await AssertTile("FloorDirt");
    }

    [TestCase("WaterDeep", "FloorTileItemSteel", "FloorSteel")]
    [TestCase("WaterRiver", "FloorTileItemWoodOak", "FloorWoodOak")]
    public async Task BridgeNeedsSupport(string water, string stack, string flooring)
    {
        await SetTile(water);
        await InteractUsing(stack);
        await AssertTile(water);
        Assert.That(HandSys.GetActiveItem((SEntMan.GetEntity(Player), Hands)), Is.Not.Null);

        await InteractUsing(Rod);
        await AssertTile("WendoverBridgeLattice");
        await InteractUsing(stack);
        await AssertTile(flooring);
        await InteractUsing(Pry);
        await AssertTile("WendoverBridgeLattice");
        await InteractUsing(Cut);
        await AssertTile(water);
    }

    [TestCase("WaterDeep", true)]
    [TestCase("FloorMS13MetalGrate", true)]
    [TestCase("FloorMS13ConcreteIndustrial", false)]
    public async Task FinishedCrossingCoversPools(string substrate, bool needsLattice)
    {
        await SetTile(substrate);
        EntityUid pool = default;
        EntityUid second = default;
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            pool = SSpawnAtPosition("N14FloorWaterSewerShallow", coords);
            second = SSpawnAtPosition("N14FloorWaterSaltDeep", coords);
        });
        if (needsLattice)
            await InteractUsing(Rod);

        var containers = SEntMan.System<SharedContainerSystem>();
        await Server.WaitAssertion(() => Assert.That(containers.IsEntityInContainer(pool), Is.False));
        await InteractUsing(FloorItem);
        await AssertTile(Floor);
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { pool, second })
            {
                Assert.That(containers.IsEntityInContainer(id), Is.True);
                Assert.That(SComp<PhysicsComponent>(id).CanCollide, Is.False);
                Assert.That(containers.IsInSameOrParentContainer(SPlayer, id), Is.False);
            }
            var loader = SEntMan.System<MapLoaderSystem>();
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveMap(MapData.MapUid, writer), Is.True);
            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadMap(reader, "finished crossing", out var loaded, out var grids), Is.True);
            var maps = SEntMan.System<SharedMapSystem>();
            try
            {
                var grid = grids!.Single();
                var pos = maps.TileIndicesFor(MapData.Grid.Owner, MapData.Grid.Comp, SEntMan.GetCoordinates(TargetCoords));
                Assert.That(SEntMan.System<TileSystem>().PryTile(pos, grid.Owner), Is.True);
                var restored = maps.GetAnchoredEntities(grid, pos).Where(id => SEntMan.HasComponent<SolutionComponent>(id)).ToArray();
                Assert.That(restored, Has.Length.EqualTo(2));
                Assert.That(restored.All(id => SComp<PhysicsComponent>(id).CanCollide), Is.True);
            }
            finally
            {
                maps.DeleteMap(loaded!.Value.Comp.MapId);
            }
        });
        await InteractUsing(Pry);
        await AssertTile(needsLattice ? "WendoverBridgeLattice" : substrate);
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { pool, second })
            {
                Assert.That(containers.IsEntityInContainer(id), Is.False);
                Assert.That(SComp<TransformComponent>(id).Anchored, Is.True);
                Assert.That(SComp<PhysicsComponent>(id).CanCollide, Is.True);
                Assert.That(SComp<SolutionComponent>(id).Solution.Volume.Int(), Is.EqualTo(7680));
            }
        });
    }
}
