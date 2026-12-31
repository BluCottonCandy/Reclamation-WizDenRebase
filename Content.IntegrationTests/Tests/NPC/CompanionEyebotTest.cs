#nullable enable annotations

using System.Linq;
using Content.Server._Misfits.Pets;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Inventory;
using Content.Shared.Light;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Repairable;
using Content.Shared.Traits;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests.NPC;

public sealed class CompanionEyebotTest : GameTest
{
    [TestCase("N14PetEyebot", "MisfitsPetSpawnerEyebot", null, true)]
    [TestCase("N14PetEyebotMBoS", "MisfitsPetSpawnerEyebotMBoS", "BoSEyebot", true)]
    [TestCase("MisfitsPetEyebotEnclave", "MisfitsPetSpawnerEyebotEnclave", "EnclaveEyebot", true)]
    [TestCase("MisfitsPetEyebotOSI", "MisfitsPetSpawnerEyebotOSI", "OSIEyebot", true)]
    [TestCase("MisfitsPetEyebotTribe", "MisfitsPetSpawnerEyebotTribe", null, false)]
    public async Task CompanionEquipment(string trait, string spawner, string? job, bool hasLaser)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var perk = SProtoMan.Index<TraitPrototype>(trait);
            Assert.That(perk.Cost, Is.EqualTo(6));
            var spawn = (SpawnCompanionSpecial) perk.Specials.Single();
            Assert.That(spawn.Prototypes.Single().Id, Is.EqualTo(spawner));
            var marker = SSpawnAtPosition(spawner, TestMap.GridCoords);
            var pet = SSpawnAtPosition(SComp<GhostRoleMobSpawnerComponent>(marker).Prototype!.Value, TestMap.GridCoords);
            Assert.That(SComp<GhostRoleComponent>(pet).JobProto?.Id, Is.EqualTo(job));
            Assert.That(SEntMan.HasComponent<GunComponent>(pet), Is.EqualTo(hasLaser));
            if (hasLaser)
                Assert.That(SEntMan.System<SharedGunSystem>().GetAmmoCount(pet), Is.EqualTo(9));
            Assert.That(SEntMan.System<SharedHandheldLightSystem>().TurnOn(pet, (pet, SComp<HandheldLightComponent>(pet))), Is.True);
            var equipped = SEntMan.System<InventorySystem>().TryGetSlotEntity(pet, "wallet", out var wallet);
            Assert.That(equipped, Is.EqualTo(job != null));
            if (equipped)
                Assert.That(SComp<MetaDataComponent>(wallet!.Value).EntityPrototype?.ID, Is.EqualTo("N14Wallet"));
            var repair = SComp<RepairableComponent>(pet);
            Assert.That(repair.DamageValue, Is.EqualTo(-10));
            Assert.That(repair.FuelCost, Is.EqualTo(0.5f));
            Assert.That(repair.DoAfterDelay, Is.EqualTo(1));
            Assert.That(repair.AllowSelfRepair, Is.False);
        });
    }
}

public sealed class CompanionEyebotWeldingTest : InteractionTest
{
    // Isolate the fuel spent on repair from what a lit welder burns while idle.
    [TestPrototypes]
    private const string TestWelder = """
        - type: entity
          id: EyebotTestWelder
          parent: Welder
          components:
          - type: Welder
            fuelConsumption: 0
        """;

    [Test]
    public async Task WeldDisabledEyebot()
    {
        try
        {
            await SpawnTarget("N14MobPetEyebot");
            var pet = STarget!.Value;
            var welder = SEntMan.GetEntity(await PlaceInHands("EyebotTestWelder"));
            var damage = SEntMan.System<DamageableSystem>();
            var mobs = SEntMan.System<MobStateSystem>();
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            float RemainingFuel()
            {
                Assert.That(solutions.TryGetSolution(welder, "welder", out _, out var solution), Is.True);
                return solution!.Volume.Float();
            }
            var fuel = 0f;
            await Server.WaitAssertion(() =>
            {
                damage.ChangeDamage(pet, new DamageSpecifier { DamageDict = { ["Blunt"] = 165 } }, ignoreResistances: true);
                Assert.That(mobs.IsDead(pet), Is.True);
                fuel = RemainingFuel();
            });

            await Interact(awaitDoAfters: false);
            var rate = Server.ResolveDependency<IGameTiming>().TickRate;
            for (var i = 1; i <= 2; i++)
            {
                await RunTicks(rate);
                await Server.WaitAssertion(() =>
                {
                    Assert.That(damage.GetTotalDamage(pet).Float(), Is.EqualTo(165 - 10 * i));
                    Assert.That(RemainingFuel(), Is.EqualTo(fuel - 0.5f * i));
                    Assert.That(mobs.IsDead(pet), Is.EqualTo(i == 1));
                });
            }
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
    }
}
