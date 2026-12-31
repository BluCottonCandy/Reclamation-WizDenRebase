using System.Linq;
using System;
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Tiles;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mining.Components;
using Content.Shared.Foldable;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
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
                    if (!regeneration.RefillOnDrain || transform.GridUid != grid.Owner || !SEntMan.HasComponent<CoverableWaterComponent>(pool))
                        continue;

                    fullPools++;
                    if (SEntMan.HasComponent<ActiveSolutionRegenerationComponent>(pool))
                        refilling++;
                }
                Assert.That(fullPools, Is.EqualTo(level switch { "surface" => 30495, "vault" => 2000, _ => 84 }));
                Assert.That(refilling, Is.Zero);
                var plantCount = 0;
                var hiddenItems = new List<(string, string)>();
                var pots = SEntMan.AllEntityQueryEnumerator<SecretStashComponent, TransformComponent, MetaDataComponent>();
                while (pots.MoveNext(out var stash, out var potTransform, out var metadata))
                {
                    if (potTransform.GridUid != grid.Owner || metadata.EntityPrototype?.ID is not { } potId
                        || !(potId.StartsWith("N14Plantpot") || potId.StartsWith("PottedPlant")))
                        continue;

                    plantCount++;
                    if (stash.ItemContainer.ContainedEntity is { } item)
                        hiddenItems.Add((potId, SComp<MetaDataComponent>(item).EntityPrototype!.ID));
                }
                // The remaining vault plant (UID 25358) contains a filled Jet inhaler and belongs with the chemistry port.
                Assert.That(plantCount, Is.EqualTo(level switch { "surface" => 58, "vault" => 61, _ => 2 }));
                (string, string)[] expectedItems = level switch
                {
                    "surface" => [("N14Plantpot1", "N14HandheldHealthAnalyzer"), ("N14PlantpotBroken4", "RainbowCannabisSeeds"), ("PottedPlant18", "Shiv")],
                    "vault" => [("N14PlantpotDirty1", "N14IDKeyGold")],
                    _ => [],
                };
                Assert.That(hiddenItems, Is.EquivalentTo(expectedItems));
                var rugTile = level switch
                {
                    "surface" => new Vector2i(-88, 221),
                    "vault" => new Vector2i(89, 46),
                    _ => new Vector2i(39, 40),
                };
                Assert.That(maps.GetAnchoredEntities(grid, rugTile)
                    .Any(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "N14RugBlue"));
                var (counterX, counterY, stationId, stationX, stationY) = level switch
                {
                    "surface" => (-125, -198, "TableReinforced", 101, 232),
                    "vault" => (4, 7, "TableReinforcedGlass", 95, 44),
                    _ => (-5, -8, "TableReinforcedGlass", -8, -3),
                };
                Assert.That(maps.GetAnchoredEntities(grid, new Vector2i(counterX, counterY))
                    .Any(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "N14TableCounterMetal"));
                Assert.That(maps.GetAnchoredEntities(grid, new Vector2i(stationX, stationY))
                    .Any(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == stationId));
                var (sheetId, sheetX, sheetY) = level switch
                {
                    "surface" => ("WendoverBedsheetBrigmedic", -150.5f, -208.5f),
                    "vault" => ("WendoverBedsheetTattered", -215.5f, -25.5f),
                    _ => ("WendoverBedsheetMedical", -4.5f, -2.5f),
                };
                var sheet = SEntMan.System<EntityLookupSystem>()
                    .GetEntitiesInRange(new EntityCoordinates(grid.Owner, sheetX, sheetY), 0.2f)
                    .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == sheetId);
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(sheet), Is.EqualTo(100));
                var (bowlTile, bowlId, liquid) = level switch
                {
                    "surface" => (new Vector2i(352, -190), "N14ToiletDirty", "WaterDirty"),
                    "vault" => (new Vector2i(38, -49), "N14ToiletDirty", "WaterDirty"),
                    _ => (new Vector2i(10, 16), "N14ToiletWater", "Water"),
                };
                var bowl = maps.GetAnchoredEntities(grid, bowlTile).Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == bowlId);
                Assert.That(SComp<SolutionComponent>(bowl).Solution.GetTotalPrototypeQuantity(liquid).Int(), Is.EqualTo(liquid == "Water" ? 200 : 180));
                if (level == "vault")
                {
                    var chemistry = SEntMan.System<SharedSolutionContainerSystem>();
                    Assert.That(chemistry.TryGetSolution(bowl, "drainBuffer", out _, out var waste));
                    Assert.That(waste!.MaxVolume.Int(), Is.EqualTo(500));
                    var sink = SEntMan.System<EntityLookupSystem>()
                        .GetEntitiesInRange(new EntityCoordinates(grid.Owner, 8.5f, 66.5f), 0.2f)
                        .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "SinkWide");
                    Assert.That(SComp<SolutionComponent>(sink).Solution.Volume.Int(), Is.EqualTo(480));
                    Assert.That(chemistry.TryGetSolution(sink, "drainBuffer", out _, out var sinkDrain));
                    Assert.That(sinkDrain!.MaxVolume.Int(), Is.EqualTo(120));
                    var deposit = maps.GetAnchoredEntities(grid, new Vector2i(-14, 57))
                        .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "N14RockGreyMiningRich");
                    Assert.That(SComp<OreVeinComponent>(deposit).CurrentOre?.Id, Is.EqualTo("N14OreCopper"));
                }
                if (level == "surface")
                {
                    var shelf = maps.GetAnchoredEntities(grid, new Vector2i(-159, -194))
                        .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "N14ShelfWood1");
                    var stock = SComp<StorageComponent>(shelf).StoredItems.Keys;
                    Assert.That(stock.Count, Is.EqualTo(5));
                    Assert.That(stock.Count(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "MedkitCombat"), Is.EqualTo(2));
                    Assert.That(stock.Count(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == "RollerBedSpawnFolded"
                        && SComp<FoldableComponent>(e).IsFolded), Is.EqualTo(3));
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
