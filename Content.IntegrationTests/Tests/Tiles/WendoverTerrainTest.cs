using System.Linq;
using System;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Tiles;

public sealed class WendoverTerrainTest : GameTest
{
    [TestCase("surface", -168, -248, "WendoverFloorAsphalt", 9)]
    [TestCase("vault", -96, 7, "WendoverFloorDirt", 1)]
    [TestCase("enclave", 0, 44, "FloorWoodOak", 3)]
    public async Task LoadOriginalTerrain(string level, int x, int y, string floor, byte variant)
    {
        await Server.WaitAssertion(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            var maps = SEntMan.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var path = new ResPath($"/Maps/Reclamation/Wendover-{level}-terrain.yml");
            Assert.That(loader.TryLoadMap(path, out var map, out var grids), Is.True);
            try
            {
                var grid = grids!.Single();
                var tile = maps.GetTileRef(grid.Owner, grid.Comp, new Vector2i(x, y)).Tile;
                Assert.That(tiles[tile.TypeId].ID, Is.EqualTo(floor));
                Assert.That(tile.Variant, Is.EqualTo(variant));
                if (level == "surface")
                {
                    var uid = map!.Value.Owner;
                    var cycle = SComp<LightCycleComponent>(uid);
                    Assert.That(cycle.Duration, Is.EqualTo(TimeSpan.FromHours(4)));
                    Assert.That(cycle.InitialOffset, Is.False);
                    Color At(float seconds) => SharedLightCycleSystem.GetColor((uid, cycle), Color.White, seconds);
                    Assert.That(At(0), Is.EqualTo(Color.FromHex("#A87A4E")));
                    Assert.That(At(7200), Is.EqualTo(Color.FromHex("#FAE3B8")));
                    Assert.That(At(10800), Is.EqualTo(Color.FromHex("#372C40")));
                    Assert.That(At(14400), Is.EqualTo(At(0)));
                }
            }
            finally
            {
                maps.DeleteMap(map!.Value.Comp.MapId);
            }
        });
    }
}
