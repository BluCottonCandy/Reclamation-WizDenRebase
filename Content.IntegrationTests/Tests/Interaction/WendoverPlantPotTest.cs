using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverPlantPotTest : InteractionTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<DamageTypePrototype> BluntId = "Blunt";

    protected override string PlayerPrototype => "MobHuman";

    [TestCase("N14Plantpot1")]
    [TestCase("N14PlantpotDirty1")]
    [TestCase("N14PlantpotBroken4")]
    [TestCase("PottedPlant18")]
    public async Task CarryAndHideItem(string prototype)
    {
        var pot = ToServer(await SpawnTarget(prototype));
        var pen = ToServer(await PlaceInHands("Pen"));
        var user = ToServer(Player);
        await Server.WaitAssertion(() => Assert.That(HandSys.TryPickupAnyHand(user, pot), Is.False));

        await Interact();
        var stash = SComp<SecretStashComponent>(pot).ItemContainer;
        Assert.That(stash.ContainedEntity, Is.EqualTo(pen));
        await Interact();
        Assert.That(HandSys.GetActiveItem((user, Hands)), Is.EqualTo(pen));
        await Interact();

        await Pickup();
        Assert.That(HandSys.GetEmptyHandCount((user, Hands)), Is.Zero);
        Assert.That(stash.ContainedEntity, Is.EqualTo(pen));
        await Drop();

        var damage = SEntMan.System<DamageableSystem>();
        var blunt = new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>(BluntId), 1);
        await Server.WaitPost(() => damage.ChangeDamage(pot, blunt * 39, ignoreResistances: true));
        await RunTicks(1);
        AssertPrototype(prototype);
        await Server.WaitPost(() => damage.ChangeDamage(pot, blunt, ignoreResistances: true));
        await RunTicks(1);
        await RunUntilSynced();
        AssertDeleted();
        Assert.That(SEntMan.Deleted(pen), Is.False);
        Assert.That(SComp<TransformComponent>(pen).MapID, Is.EqualTo(MapId));
        Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(pen), Is.False);
    }

    [Test]
    public async Task GoldKeyOpensOnlyItsFourLocks()
    {
        var door = ToServer(await SpawnTarget("Airlock"));
        var user = ToServer(Player);
        var key = ToServer(await PlaceInHands("N14IDKeyGold"));
        await Server.WaitAssertion(() =>
        {
            var access = SEntMan.System<AccessReaderSystem>();
            Assert.That(access.GetMainAccessReader(door, out var board), Is.True);
            Assert.That(SEntMan.HasComponent<IdCardComponent>(key), Is.False);
            (string Level, bool Opens)[] locks = [
                ("IronKey", true), ("BronzeKey", true), ("BrassKey", true), ("SilverKey", true),
                ("LegionBrassKey", false), ("Captain", false),
            ];
            foreach (var (level, opens) in locks)
            {
                access.TrySetAccesses(board!.Value, [[level]]);
                Assert.That(access.IsAllowed(user, door), Is.EqualTo(opens), level);
            }
        });
    }
}
