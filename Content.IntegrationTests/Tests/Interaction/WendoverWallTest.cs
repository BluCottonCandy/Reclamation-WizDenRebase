#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Construction;
using Content.Shared._ReclamationProject.Construction;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverWallTest : GameTest
{
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    [TestCase(true, 399, "WendoverWallReinforced")]
    [TestCase(true, 400, "Girder")]
    [TestCase(true, 599, "Girder")]
    [TestCase(true, 600, null)]
    [TestCase(false, 350, "ReinforcedGirder")]
    public async Task ConstructAndBreakReinforcedWall(bool wendover, int damage, string? expected)
    {
        var map = await Pair.CreateTestMap();
        var coordinates = map.GridCoords;
        var wallId = wendover ? "WendoverWallReinforced" : "WallReinforced";
        var lookup = SEntMan.System<EntityLookupSystem>();

        await Server.WaitAssertion(() =>
        {
            if (wendover)
                SEntMan.EnsureComponent<WendoverMapComponent>(map.MapUid);

            var girder = SSpawnAtPosition("ReinforcedGirder", coordinates);
            Assert.That(SEntMan.System<ConstructionSystem>().ChangeNode(girder, null, "reinforcedWall"), Is.True);
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var wall = lookup.GetEntitiesInRange(coordinates, 0.2f)
                .Single(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == wallId);
            var hit = new DamageSpecifier(SProtoMan.Index(Blunt), damage);
            SEntMan.System<DamageableSystem>().TryChangeDamage(wall, hit, true);
        });
        await Server.WaitRunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var remains = lookup.GetEntitiesInRange(coordinates, 0.2f)
                .Select(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID)
                .Where(id => id == wallId || id is "Girder" or "ReinforcedGirder");
            Assert.That(remains, Is.EquivalentTo(expected == null ? System.Array.Empty<string>() : new[] { expected }));
        });
    }
}
