using System.Numerics;
using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Special.Components;
using Content.Shared._ReclamationProject.Medieval;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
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
    [TestCase("PackHuntingBow")]
    [TestCase("N14TribalBow")]
    [TestCase("N14TribalWarBow")]
    [TestCase("N14TribalRecurveBow")]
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

    [TestCase("ClothingBeltQuiver")]
    [TestCase("PackArrowQuiver")]
    public async Task MagnetCollectsOnlyLooseArrowsWhileWornAndEnabled(string quiverId)
    {
        await CreateTestMap();
        EntityUid holder = default, quiver = default, arrow = default, far = default, plunger = default;
        var wait = 2 * Server.ResolveDependency<IGameTiming>().TickRate;
        bool Stored(EntityUid item) => SComp<StorageComponent>(quiver).Container.Contains(item);
        void Toggle(bool enabled) => Assert.That(SEntMan.System<ItemToggleSystem>()
            .TrySetActive((quiver, SComp<ItemToggleComponent>(quiver)), enabled, holder, predicted: false), Is.True);
        await Server.WaitAssertion(() =>
        {
            holder = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            quiver = SSpawnAtPosition(quiverId, TestMap.GridCoords);
            arrow = SSpawnAtPosition("ArrowRegular", TestMap.GridCoords.Offset(new Vector2(1, 0)));
            far = SSpawnAtPosition("ArrowRegular", TestMap.GridCoords.Offset(new Vector2(4, 0)));
            plunger = SSpawnAtPosition("Plunger", TestMap.GridCoords);
        });
        await RunTicksSync(wait);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(arrow), Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(holder, quiver, "belt", force: true), Is.True);
            Toggle(false);
        });
        await RunTicksSync(wait);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(arrow), Is.False);
            Toggle(true);
        });
        await RunTicksSync(wait);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(arrow), Is.True);
            Assert.That(Stored(far), Is.False);
            Assert.That(Stored(plunger), Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryUnequip(holder, "belt", force: true), Is.True);
            arrow = SSpawnAtPosition("ArrowRegular", TestMap.GridCoords);
        });
        await RunTicksSync(wait);
        await Server.WaitAssertion(() => Assert.That(Stored(arrow), Is.False));
    }

    [Test]
    public async Task CompoundRequiresAgilityAndRefillsOnePositionPerShot()
    {
        try
        {
            await CreateTestMap();
            EntityUid holder = default, quiver = default, bow = default, arrow = default;
            bool Shoot() => SEntMan.System<SharedGunSystem>().AttemptShoot(holder, (bow, SComp<GunComponent>(bow)),
                TestMap.GridCoords.Offset(new Vector2(6, 0)));
            await Server.WaitAssertion(() =>
            {
                holder = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                bow = SSpawnAtPosition("PackCompoundBow", TestMap.GridCoords);
                quiver = SSpawnAtPosition("PackArrowQuiver", TestMap.GridCoords);
                var storage = SComp<StorageComponent>(quiver).Container;
                var special = SEntMan.EnsureComponent<SpecialComponent>(holder);
                var stats = SEntMan.System<SharedSpecialSystem>();
                Assert.That(stats.TrySetBase(holder, SpecialStat.Agility, 6, special), Is.True);
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(holder, quiver, "belt", force: true), Is.True);
                Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, bow), Is.True);
                Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(bow, holder), Is.True);
                arrow = SSpawnAtPosition("PackHuntingArrow", TestMap.GridCoords);
                Assert.That(SEntMan.System<SharedContainerSystem>().Insert(arrow, storage), Is.True);
                Assert.That(Shoot(), Is.False);
                Assert.That(storage.Contains(arrow), Is.True);
            });
            await RunTicksSync(2 * Server.ResolveDependency<IGameTiming>().TickRate);
            await Server.WaitAssertion(() =>
            {
                var guns = SEntMan.System<SharedGunSystem>();
                var storage = SComp<StorageComponent>(quiver).Container;
                Assert.That(SEntMan.System<SharedSpecialSystem>().TrySetBase(holder, SpecialStat.Agility, 7), Is.True);
                var magazine = SComp<BallisticAmmoProviderComponent>(bow);
                for (var i = 0; i < 3; i++)
                    Assert.That(guns.TryBallisticInsert((bow, magazine), SSpawnAtPosition("ArrowRegular", TestMap.GridCoords), holder), Is.True);
                Assert.That(guns.IsFull((bow, magazine)), Is.True);
                Assert.That(Shoot(), Is.True);
                Assert.That(guns.GetAmmoCount(bow), Is.EqualTo(3));
                Assert.That(magazine.Entities, Does.Contain(arrow));
                Assert.That(storage.Contains(arrow), Is.False);
            });
        }
        catch (System.Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
    }

    [Test]
    public async Task CrossbowNeedsCrankingBeforeEachAutomaticArrow()
    {
        await CreateTestMap();
        EntityUid holder = default, bow = default, quiver = default;
        int Ammo() => SEntMan.System<SharedGunSystem>().GetAmmoCount(bow);
        bool Shoot() => SEntMan.System<SharedGunSystem>().AttemptShoot(holder, (bow, SComp<GunComponent>(bow)),
            TestMap.GridCoords.Offset(new Vector2(6, 0)));
        var wait = 4 * Server.ResolveDependency<IGameTiming>().TickRate;
        await Server.WaitAssertion(() =>
        {
            holder = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            bow = SSpawnAtPosition("RPMedievalCrossbow", TestMap.GridCoords);
            quiver = SSpawnAtPosition("ClothingBeltQuiver", TestMap.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(holder, quiver, "belt", force: true), Is.True);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(holder, bow), Is.True);
            for (var i = 0; i < 2; i++)
                Assert.That(SEntMan.System<SharedContainerSystem>().Insert(SSpawnAtPosition("ArrowRegular", TestMap.GridCoords),
                    SComp<StorageComponent>(quiver).Container), Is.True);
            Assert.That(Shoot(), Is.False);
            Assert.That(SComp<StorageComponent>(quiver).Container.ContainedEntities, Has.Count.EqualTo(2));
            Assert.That(SEntMan.System<CrossbowSystem>().TryStartSpan(bow, SComp<CrossbowComponent>(bow), holder), Is.True);
        });
        await RunTicksSync(wait);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Ammo(), Is.EqualTo(1));
            Assert.That(Shoot(), Is.True);
            Assert.That(SComp<CrossbowComponent>(bow).Spanned, Is.False);
            Assert.That(Ammo(), Is.Zero);
            Assert.That(SComp<StorageComponent>(quiver).Container.ContainedEntities, Has.Count.EqualTo(1));
        });
    }
}
