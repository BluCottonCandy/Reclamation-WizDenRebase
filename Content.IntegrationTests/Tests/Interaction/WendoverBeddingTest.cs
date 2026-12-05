using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Buckle.Components;
using Content.Shared.Foldable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverBeddingTest : GameTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task UnrollCampingBed(bool clickFloor)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var start = map.GridCoords.Offset(new Vector2(0.5f));
            var destination = start.Offset(Vector2.UnitX);
            SEntMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, destination, map.Tile.Tile);
            var user = SSpawnAtPosition("MobHuman", start);
            var bed = SSpawnAtPosition("N14BedrollFolded", destination);
            var folded = SComp<FoldableComponent>(bed);
            Assert.That(folded.IsFolded);
            Assert.That(SComp<StrapComponent>(bed).Enabled, Is.False);

            if (clickFloor)
            {
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, bed));
                SEntMan.System<SharedInteractionSystem>().UserInteraction(user, destination, null);
            }
            else
            {
                var verbs = SEntMan.System<SharedVerbSystem>();
                var unfold = verbs.GetLocalVerbs(bed, user, typeof(AlternativeVerb))
                    .Single(v => v.Text == Loc.GetString(folded.UnfoldVerbText));
                verbs.ExecuteVerb(unfold, user, bed);
            }

            Assert.That(folded.IsFolded, Is.False);
            Assert.That(SComp<TransformComponent>(bed).Coordinates, Is.EqualTo(destination));
            Assert.That(SComp<StrapComponent>(bed).Enabled);
        });
    }
}
