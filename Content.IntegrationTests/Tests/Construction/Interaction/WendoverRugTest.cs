using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Construction.Interaction;

public sealed class WendoverRugTest : InteractionTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<DamageTypePrototype> BluntId = "Blunt";

    [TestCase("N14RugMat", 2)]
    [TestCase("N14RugMatWelcome", 2)]
    [TestCase("N14RugMatVulgar1", 2)]
    [TestCase("N14RugMatVulgar2", 2)]
    [TestCase("N14RugMatTown", 2)]
    [TestCase("N14RugMatNCR", 2)]
    [TestCase("N14RugMatBOS", 2)]
    [TestCase("N14RugMatRubberSingle", 2)]
    [TestCase("N14RugMatRubber1", 2)]
    [TestCase("N14RugMatRubber2", 2)]
    [TestCase("N14RugMatRubber3", 2)]
    [TestCase("N14RugMatRubberLarge", 3)]
    [TestCase("N14RugBlue", 3)]
    [TestCase("N14RugBlueShag", 3)]
    [TestCase("N14RugBrownFancy", 3)]
    [TestCase("N14RugRed", 3)]
    [TestCase("N14RugYellow", 3)]
    public async Task CraftAndPryUp(string prototype, int cloth)
    {
        await StartConstruction(prototype);
        await InteractUsing("Cloth", cloth);
        AssertPrototype(prototype, Target);
        await InteractUsing(Pry);
        AssertDeleted();
        await AssertEntityLookup(("Cloth", cloth));
    }

    [TestCase("Carpet", "FloorCarpetItemRed")]
    [TestCase("CarpetBlue", "FloorCarpetItemBlue")]
    [TestCase("CarpetBlack", "FloorCarpetItemBlack")]
    [TestCase("CarpetGreen", "FloorCarpetItemGreen")]
    [TestCase("CarpetSBlue", "FloorCarpetItemSkyBlue")]
    public async Task StationCarpetDropsTileAtFiveDamage(string carpet, string tile)
    {
        var target = await SpawnTarget(carpet);
        var unit = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>(BluntId), 1);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<DamageableSystem>().ChangeDamage(ToServer(target), unit * 4, ignoreResistances: true);
        });
        await RunUntilSynced();
        AssertPrototype(carpet, target);
        await AssertEntityLookup();

        await Server.WaitAssertion(() =>
        {
            SEntMan.System<DamageableSystem>().ChangeDamage(ToServer(target), unit, ignoreResistances: true);
        });
        await RunTicks(1);
        await RunUntilSynced();
        AssertDeleted();
        await AssertEntityLookup((tile, 1));
    }
}
