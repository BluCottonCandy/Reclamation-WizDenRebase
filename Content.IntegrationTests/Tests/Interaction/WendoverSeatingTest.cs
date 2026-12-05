using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Cargo.Systems;
using Content.Server.Spawners.Components;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.EntityTable;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Stealth.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverSeatingTest : GameTest
{
    [Test]
    public async Task FoldCarryDeployAndSit()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var start = map.GridCoords.Offset(new Vector2(0.5f));
            var destination = start.Offset(Vector2.UnitX);
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, destination, map.Tile.Tile);
            var user = SSpawnAtPosition("MobHuman", start);
            var chair = SSpawnAtPosition("N14ChairMetalFolding", start);
            var folded = SComp<FoldableComponent>(chair);
            Assert.That(folded.IsFolded, Is.False);

            var verbs = SEntMan.System<SharedVerbSystem>();
            var fold = verbs.GetLocalVerbs(chair, user, typeof(AlternativeVerb))
                .Single(v => v.Text == Loc.GetString(folded.FoldVerbText));
            verbs.ExecuteVerb(fold, user, chair);
            Assert.That(folded.IsFolded);
            Assert.That(SComp<StrapComponent>(chair).Enabled, Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, chair));

            SEntMan.System<SharedInteractionSystem>().UserInteraction(user, destination, null);
            Assert.That(folded.IsFolded, Is.False);
            Assert.That(SComp<TransformComponent>(chair).Coordinates, Is.EqualTo(destination));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(user, user, chair));
        });
    }

    [Test]
    public async Task TatteredSheetProvidesNoInvisibility()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("MobHuman", map.GridCoords);
            var sheet = SSpawnAtPosition("WendoverBedsheetTattered", map.GridCoords);
            var actions = SEntMan.System<SharedActionsSystem>();
            var originalActions = actions.GetActions(user).Select(action => action.Owner).ToArray();
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, sheet));
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(user, sheet, "neck"));
            Assert.That(actions.GetActions(user).Select(action => action.Owner), Is.EquivalentTo(originalActions));
            Assert.That(SEntMan.HasComponent<StealthComponent>(user), Is.False);
            Assert.That(SEntMan.System<PricingSystem>().GetPrice(sheet), Is.EqualTo(100));
        });
    }

    [TestCase("WendoverBedsheetSpawner", 100)]
    [TestCase("BedsheetSpawner", 12)]
    public async Task EveryRandomBedsheetHasItsRegionsValue(string prototype, int price)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var marker = SProtoMan.Index<EntityPrototype>(prototype);
            Assert.That(marker.TryComp<EntityTableSpawnerComponent>(out var spawner, SEntMan.ComponentFactory));
            var rolls = SEntMan.System<EntityTableSystem>().ListSpawns(spawner!.Table).ToArray();
            Assert.That(rolls, Has.Length.EqualTo(15));
            foreach (var (sheet, _) in rolls)
            {
                var item = SSpawnAtPosition(sheet, map.GridCoords);
                Assert.That(SEntMan.System<PricingSystem>().GetPrice(item), Is.EqualTo(price), sheet.Id);
            }
        });
    }
}
