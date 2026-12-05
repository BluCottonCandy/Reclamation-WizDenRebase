#nullable enable
using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Weather;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Tiles;

public sealed class WendoverWeatherShelterTest : GameTest
{
    [Test]
    public async Task PaintReplaceEraseAndReload()
    {
        var map = await Pair.CreateTestMap(initialized: false, tileName: "FloorDirt");
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var roof = SEntMan.System<SharedRoofSystem>();
            var weather = SEntMan.System<SharedWeatherSystem>();
            var shaded = new Vector2i(-1, -1);
            var daylight = Vector2i.Zero;
            var open = new Vector2i(1, 0);
            maps.SetTile(map.Grid, new Vector2i(0, -1), map.Tile.Tile);
            maps.SetTile(map.Grid, shaded, map.Tile.Tile);
            maps.SetTile(map.Grid, open, map.Tile.Tile);

            void Paint(string marker, Vector2i tile)
            {
                var brush = SSpawnAtPosition(marker, new EntityCoordinates(map.Grid, tile.X + 0.5f, tile.Y + 0.5f));
                Assert.That(SEntMan.IsQueuedForDeletion(brush), Is.True, marker);
            }

            void Check(Entity<MapGridComponent> grid, Vector2i tile, bool shadedTile, bool weatherExposed)
            {
                SEntMan.TryGetComponent<RoofComponent>(grid, out var roofs);
                var color = roofs == null ? null : roof.GetColor((grid, grid.Comp, roofs), tile);
                Assert.That(color.HasValue, Is.EqualTo(shadedTile), tile.ToString());
                var tileRef = maps.GetTileRef(grid, grid.Comp, tile);
                Assert.That(weather.CanWeatherAffect((grid, grid.Comp, roofs), tileRef), Is.EqualTo(weatherExposed), tile.ToString());
            }

            Check(map.Grid, daylight, false, true);
            Paint("MarkerWeatherblockerNoRoof", shaded);
            Paint("MarkerWeatherblocker", shaded);
            Paint("MarkerWeatherblocker", daylight);
            Paint("MarkerWeatherblockerNoRoof", daylight);
            Paint("MarkerWeatherblockerNoRoof", open);
            Paint("MarkerClearWeatherShelter", open);
            Paint("MarkerClearWeatherShelter", shaded);
            Check(map.Grid, shaded, false, true);
            Paint("MarkerWeatherblocker", shaded);
            Check(map.Grid, shaded, true, false);
            Check(map.Grid, daylight, false, false);
            Check(map.Grid, open, false, true);
        });
        // Let the transient brushes leave the world before saving the edited map.
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
        {
            var loader = SEntMan.System<MapLoaderSystem>();
            using var written = new StringWriter();
            Assert.That(loader.TrySaveMap(map.MapUid, written), Is.True);
            var yaml = written.ToString();
            Assert.That(yaml, Does.Not.Contain("MarkerWeatherblocker").And.Not.Contain("MarkerClearWeatherShelter"));
            using var reader = new StringReader(yaml);
            Assert.That(loader.TryLoadMap(reader, "shelter round trip", out var loaded, out var grids), Is.True);
            var maps = SEntMan.System<SharedMapSystem>();
            try
            {
                var grid = grids!.Single();
                var roofs = SComp<RoofComponent>(grid);
                var painted = SComp<WeatherShelterComponent>(grid);
                // (-1,-1) is the last bit in chunk (-1,-1); (0,0) is the first bit in chunk (0,0).
                Assert.That(roofs.Data, Has.Count.EqualTo(1));
                Assert.That(roofs.Data[new Vector2i(-1, -1)], Is.EqualTo(1UL << 63));
                Assert.That(painted.Data, Has.Count.EqualTo(1));
                Assert.That(painted.Data[Vector2i.Zero], Is.EqualTo(1UL));
            }
            finally
            {
                maps.DeleteMap(loaded!.Value.Comp.MapId);
            }
        });
    }
}
