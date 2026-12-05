using System.Linq;
using System;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Chemistry.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mining.Components;
using Content.Shared.Weather;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Tiles;

public sealed class WendoverTerrainTest : GameTest
{
    [TestCase("surface", -168, -248, "WendoverFloorAsphalt", 9, 454, -151, "N14WallRuins")]
    [TestCase("vault", -96, 7, "WendoverFloorDirt", 1, 4, 15, "N14WallVaultSlanted")]
    [TestCase("enclave", 0, 44, "FloorWoodOak", 3, -6, -30, "N14WallVaultSlantedIndestructible")]
    public async Task LoadOriginalTerrain(string level, int x, int y, string floor, byte variant,
        int wallX, int wallY, string wallPrototype)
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
                var wall = maps.GetAnchoredEntities(grid, new Vector2i(wallX, wallY))
                    .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == wallPrototype);
                Assert.That(SComp<PhysicsComponent>(wall).CanCollide, Is.True);
                var pools = SEntMan.AllEntityQueryEnumerator<SolutionRegenerationComponent, TransformComponent>();
                var fullPools = 0;
                var refilling = 0;
                while (pools.MoveNext(out var pool, out var regeneration, out var transform))
                {
                    if (!regeneration.RefillOnDrain || transform.GridUid != grid.Owner)
                        continue;

                    fullPools++;
                    if (SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(pool))
                        refilling++;
                }
                Assert.That(fullPools, Is.EqualTo(level switch { "surface" => 30495, "vault" => 2000, _ => 84 }));
                Assert.That(refilling, Is.Zero);
                if (level == "vault")
                {
                    var deposit = maps.GetAnchoredEntities(grid, new Vector2i(-14, 57))
                        .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "N14RockGreyMiningRich");
                    Assert.That(SComp<OreVeinComponent>(deposit).CurrentOre?.Id, Is.EqualTo("N14OreCopper"));
                }
                if (level == "surface")
                {
                    var roof = SComp<RoofComponent>(grid);
                    var shelter = SComp<WeatherShelterComponent>(grid);
                    Assert.That(roof.Data.Values.Sum(bits => System.Numerics.BitOperations.PopCount(bits)), Is.EqualTo(86401));
                    Assert.That(shelter.Data.Values.Sum(bits => System.Numerics.BitOperations.PopCount(bits)), Is.EqualTo(15375));
                    Assert.That(roof.Color, Is.EqualTo(Color.FromHex("#1C1207")));
                    var roofSystem = SEntMan.System<SharedRoofSystem>();
                    Assert.That(roofSystem.GetColor((grid, grid.Comp, roof), new Vector2i(-24, 0)), Is.EqualTo(roof.Color));
                    Assert.That(roofSystem.GetColor((grid, grid.Comp, roof), Vector2i.Zero), Is.Null);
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
