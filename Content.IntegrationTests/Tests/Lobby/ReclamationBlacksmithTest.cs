using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Blocking;
using Content.Shared.Blocking.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Prototypes;
using Content.Server.Lathe;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class ReclamationBlacksmithTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<LatheRecipePackPrototype> ReclamationBlacksmithWeaponsId = "ReclamationBlacksmithWeapons";
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> ReclamationBlacksmithId = "ReclamationBlacksmith";
    private static readonly Robust.Shared.Prototypes.ProtoId<LatheRecipePrototype> N14IngotSilverId = "N14IngotSilver";

    [TestCase("RPMedievalIronRoundShield")]
    [TestCase("RiotShield")]
    public async Task RaisedShieldsApplyTheirProtectionToTheWholeHit(string shieldId)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.Abstract && proto.TryGetComponent<BlockingComponent>(out var block, SEntMan.ComponentFactory))
                    Assert.That(block.ActiveBlockFraction, Is.EqualTo(1f), proto.ID);
            }

            var holder = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var shield = SSpawnAtPosition(shieldId, TestMap.GridCoords);
            var blocking = SComp<BlockingComponent>(shield);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, shield), Is.True);
            Assert.That(SEntMan.System<BlockingSystem>().RaiseShield((shield, blocking), holder), Is.True);
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } };
            var damage = SEntMan.System<DamageableSystem>();
            var expected = DamageSpecifier.ApplyModifierSet(hit, blocking.ActiveBlockModifier ?? blocking.PassiveBlockModifier);
            damage.ChangeDamage(holder, hit);
            Assert.That(damage.GetAllDamage(shield).DamageDict["Blunt"].Float(), Is.EqualTo(20f));
            Assert.That(damage.GetAllDamage(holder).DamageDict["Blunt"].Float(), Is.EqualTo(expected.DamageDict["Blunt"].Float()));
        });
    }

    [Test]
    public async Task EveryBlacksmithRecipeHasASpawnableResult()
    {
        try
        {
            await CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var recipes = SProtoMan.Index<LatheRecipePackPrototype>(ReclamationBlacksmithWeaponsId).Recipes;
                Assert.That(recipes, Has.Count.EqualTo(160));
                foreach (var id in recipes)
                {
                    var recipe = SProtoMan.Index(id);
                    Assert.That(recipe.Result, Is.Not.Null, id.Id);
                    var item = SSpawnAtPosition(recipe.Result!.Value.Id, TestMap.GridCoords);
                    Assert.That(SComp<MetaDataComponent>(item).EntityPrototype!.ID, Is.EqualTo(recipe.Result.Value.Id));
                    SEntMan.DeleteEntity(item);
                }
            });
        }
        catch (System.Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
    }

    [Test]
    public async Task SilverWeaponsRequireWastelandSilverAndASmith()
    {
        try
        {
            await CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var forge = SSpawnAtPosition("N14WorkbenchForge", TestMap.GridCoords);
                var smith = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                var other = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                var store = SEntMan.System<SharedMaterialStorageSystem>();
                var lathes = SEntMan.System<LatheSystem>();
                var perk = SProtoMan.Index<TraitPrototype>(ReclamationBlacksmithId);
                Assert.That(perk.Reclamation, Is.Not.Null);
                Assert.That(perk.Cost, Is.EqualTo(15));
                foreach (var special in perk.Specials)
                    special.AfterEquip(smith);

                var recipes = lathes.GetAvailableRecipes(forge, SComp<LatheComponent>(forge))
                    .Select(id => SProtoMan.Index(id)).Where(recipe => recipe.Materials.ContainsKey("N14Silver")).ToArray();
                Assert.That(recipes, Has.Length.EqualTo(7));
                bool Load(string item) => store.TryInsertMaterialEntity(other, SSpawnAtPosition(item, TestMap.GridCoords), forge);
                Assert.That(Load("SheetSteel"), Is.True);
                Assert.That(Load("MaterialWoodPlank"), Is.True);
                Load("IngotSilver");
                foreach (var recipe in recipes)
                    Assert.That(lathes.TryAddToQueue(forge, recipe, 1, user: smith), Is.False, recipe.ID);
                Assert.That(store.GetStoredMaterials(forge).ContainsKey("N14Silver"), Is.False);

                Assert.That(Load("N14IngotSilver"), Is.True);
                var silver = store.GetStoredMaterials(forge)["N14Silver"];
                foreach (var recipe in recipes)
                    Assert.That(lathes.TryAddToQueue(forge, recipe, 1, user: other), Is.False, recipe.ID);
                Assert.That(store.GetStoredMaterials(forge)["N14Silver"], Is.EqualTo(silver));
                foreach (var recipe in recipes)
                {
                    Assert.That(lathes.TryAddToQueue(forge, recipe, 1, user: smith), Is.True, recipe.ID);
                    Assert.That(lathes.TryStartProducing(forge), Is.True, recipe.ID);
                    lathes.FinishProducing(forge);
                    Assert.That(SEntMan.EntityQuery<MetaDataComponent>().Any(meta => meta.EntityPrototype?.ID == recipe.Result?.Id), Is.True, recipe.ID);
                }
                Assert.That(store.GetStoredMaterials(forge)["N14Silver"], Is.EqualTo(silver - recipes.Sum(r => r.Materials["N14Silver"])));
                Assert.That(Load("N14SilverOre1"), Is.True);
                Assert.That(Load("Coal1"), Is.True);
                Assert.That(lathes.TryAddToQueue(forge, SProtoMan.Index<LatheRecipePrototype>(N14IngotSilverId), 1, user: other), Is.True);
            });
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine(error.ToString());
            throw;
        }
    }
}
