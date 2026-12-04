using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class ReclamationBowsTest : GameTest
{
    [TestCase("BowImprovised")]
    [TestCase("RPMedievalLongbow")]
    [TestCase("RPMedievalRecurveBow")]
    public async Task OnlyWornQuiversFeedTheBow(string bowId)
    {
        await CreateTestMap();
        EntityUid holder = default, bow = default, quiver = default, looseQuiver = default;
        EntityUid first = default, second = default, loose = default;
        var cooldown = 2 * Server.ResolveDependency<IGameTiming>().TickRate;
        bool Shoot() => SEntMan.System<SharedGunSystem>().AttemptShoot(holder, (bow, SComp<GunComponent>(bow)),
            TestMap.GridCoords.Offset(new Vector2(6, 0)));
        await Server.WaitAssertion(() =>
        {
            holder = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            bow = SSpawnAtPosition(bowId, TestMap.GridCoords);
            quiver = SSpawnAtPosition("ClothingBeltQuiver", TestMap.GridCoords);
            looseQuiver = SSpawnAtPosition("ClothingBeltQuiver", TestMap.GridCoords);
            EntityUid AddArrow(EntityUid storage)
            {
                var arrow = SSpawnAtPosition("ArrowRegular", TestMap.GridCoords);
                Assert.That(SEntMan.System<SharedContainerSystem>().Insert(arrow, SComp<StorageComponent>(storage).Container), Is.True);
                return arrow;
            }
            first = AddArrow(quiver);
            second = AddArrow(quiver);
            loose = AddArrow(looseQuiver);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, bow), Is.True);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(bow, holder), Is.True);
            Assert.That(Shoot(), Is.False);
            Assert.That(SComp<StorageComponent>(quiver).Container.Contains(first), Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(holder, quiver, "belt", force: true), Is.True);
        });
        await RunTicksSync(cooldown);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shoot(), Is.True);
            Assert.That(SComp<StorageComponent>(quiver).Container.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryGetSlot(bow, "projectiles", out var slot), Is.True);
            Assert.That(slot!.Item, Is.EqualTo(second));
        });
        await RunTicksSync(cooldown);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shoot(), Is.True);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryGetSlot(bow, "projectiles", out var slot), Is.True);
            Assert.That(slot!.HasItem, Is.False);
        });
        await RunTicksSync(cooldown);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Shoot(), Is.False);
            Assert.That(SComp<StorageComponent>(looseQuiver).Container.Contains(loose), Is.True);
        });
    }
}
