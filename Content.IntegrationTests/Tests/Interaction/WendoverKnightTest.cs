using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Radio.EntitySystems;
using Content.Shared._NC.Radio;
using Content.Server._NC.Trade;
using Content.Server._ReclamationProject.Supplies;
using Content.Shared._NC.Trade;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Preferences;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Systems;
using Content.Shared.UndecidedLoadout;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverKnightTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<GameMapPrototype> WendoverKnightBarracksId = "WendoverKnightBarracks";
    private static readonly Robust.Shared.Prototypes.ProtoId<RadioChannelPrototype> HandheldId = "Handheld";
    private static readonly Robust.Shared.Prototypes.ProtoId<RadioChannelPrototype> BrotherhoodOfSteelId = "BrotherhoodOfSteel";

    [Test]
    public async Task KnightJoinsTheBarracksWithGearAndVendor()
    {
        MapId mapId = default;
        EntityUid grid = default;
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var ticker = SEntMan.System<ServerGameTicker>();
            grid = ticker.LoadGameMap(SProtoMan.Index<GameMapPrototype>(WendoverKnightBarracksId), out mapId)[0];
            maps.InitializeMap(mapId);
        });
        // APC receivers dispatch changes to doors and telecom servers on the next power update.
        await Server.WaitRunTicks(35);
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.System<StationSystem>().GetOwningStation(grid);
            try
            {
                Assert.That(station, Is.Not.Null);
                var spawning = SEntMan.System<StationSpawningSystem>();
                var knight = spawning.SpawnPlayerCharacterOnStation(station, "BoSKnight", HumanoidCharacterProfile.DefaultWithSpecies("Human"));
                Assert.That(knight, Is.Not.Null);
                var pos = SComp<TransformComponent>(knight!.Value).LocalPosition;
                Assert.That(new[] { new Vector2(-71.5f, 173.5f), new Vector2(-71.5f, 175.5f) }, Does.Contain(pos));
                var inventory = SEntMan.System<InventorySystem>();
                foreach (var (slot, item) in new[] { ("id", "N14IDBrotherhoodOfSteelHolotagKnight"),
                             ("pocket1", "BoSBrotherhoodKnightKits"), ("outerClothing", "MisfitsBoSKnightArmor"),
                             ("ears", "N14ClothingHeadsetBrotherhoodOfSteel"), ("gloves", "N14ClothingHandsGlovesCombat"),
                             ("wallet", "N14Wallet") })
                {
                    Assert.That(inventory.TryGetSlotEntity(knight.Value, slot, out var equipped), Is.True, slot);
                    Assert.That(SComp<MetaDataComponent>(equipped!.Value).EntityPrototype?.ID, Is.EqualTo(item));
                }

                var vendors = SEntMan.EntityQueryEnumerator<NcStoreComponent, TransformComponent>();
                var found = false;
                while (vendors.MoveNext(out var uid, out var store, out var xform))
                {
                    if (xform.GridUid != grid || SComp<MetaDataComponent>(uid).EntityPrototype?.ID != "ReclamationSupplyBrotherhoodVendor")
                        continue;
                    Assert.That(xform.LocalPosition, Is.EqualTo(new Vector2(-69.5f, 179.5f)));
                    var gauze = store.Listings.Single(l => l.Mode == StoreMode.Buy && l.ProductEntity == "N14CleanGauze10");
                    var supplies = SEntMan.System<FactionSupplySystem>();
                    var currency = store.CurrencyWhitelist.Single();
                    var before = supplies.Balance(currency);
                    Assert.That(SEntMan.System<NcStoreLogicSystem>().TryBuy(gauze.Id, uid, store, knight.Value), Is.True);
                    Assert.That(supplies.Balance(currency), Is.EqualTo(before - 10));
                    found = true;
                }
                Assert.That(found, Is.True);
                var coords = SComp<TransformComponent>(knight.Value).Coordinates;
                var door = FindOnMap("N14DoorBunkerLockedBoSMidwest", coords.EntityId);
                Assert.That(SEntMan.System<AccessReaderSystem>().IsAllowed(knight.Value, door), Is.True);
                Assert.That(SEntMan.System<SharedDoorSystem>().TryOpen(door, user: knight.Value), Is.True);
                Assert.That(inventory.TryGetSlotEntity(knight.Value, "pocket1", out var selector), Is.True);
                OpenKit(selector!.Value, knight.Value, 0, "KitMBoS_KniLas", "N14WeaponLaserRifleCrude", coords);
                var otherSelector = SEntMan.SpawnAtPosition("BoSBrotherhoodKnightKits", coords);
                OpenKit(otherSelector, knight.Value, 1, "KitMBoS_KniBal", "N14WeaponRifle556CarbineOld", coords);
                CheckCells(coords);
                CheckRadio(knight.Value, coords);
            }
            finally
            {
                SEntMan.System<SharedMapSystem>().DeleteMap(mapId);
                if (station != null)
                    SEntMan.DeleteEntity(station.Value);
            }
        });
    }

    private void OpenKit(EntityUid selector, EntityUid knight, int choice, string kitId, string primary, EntityCoordinates coords)
    {
        var change = new UndecidedLoadoutBackpackChangeSetMessage(choice);
        var approve = new UndecidedLoadoutBackpackApproveMessage();
        SEntMan.EventBus.RaiseLocalEvent(selector, change);
        SEntMan.EventBus.RaiseLocalEvent(selector, approve);
        var kit = FindOnMap(kitId, coords.EntityId);
        var use = new UseInHandEvent(knight);
        SEntMan.EventBus.RaiseLocalEvent(kit, use);
        Assert.That(use.Handled, Is.True);
        FindOnMap(primary, coords.EntityId);
    }

    private EntityUid FindOnMap(string prototype, EntityUid parent)
    {
        var map = SComp<TransformComponent>(parent).MapID;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (meta.EntityPrototype?.ID == prototype && xform.MapID == map)
                return uid;
        }
        throw new AssertionException($"Missing {prototype} on the Knight's map");
    }

    private void CheckCells(EntityCoordinates coords)
    {
        var slots = SEntMan.System<ItemSlotsSystem>();
        var practice = SEntMan.SpawnAtPosition("WeaponLaserCarbinePractice", coords);
        var live = SEntMan.SpawnAtPosition("WeaponLaserCarbine", coords);
        var fallout = SEntMan.SpawnAtPosition("N14WeaponLaserRifleCrude", coords);
        CheckBeam(practice, "ReclamationTrainingBeam", false);
        CheckBeam(live, "RedLaser", true);
        CheckBeam(fallout, "N14MFLaserRed", true);
        Assert.That(slots.TryEject(practice, "cell_slot", null, out _), Is.True);
        Assert.That(slots.TryEject(live, "cell_slot", null, out _), Is.True);
        Assert.That(slots.TryEject(fallout, "gun_magazine", null, out _), Is.True);
        var blue = SEntMan.SpawnAtPosition("N14MicrofusionCellBlue", coords);
        Assert.That(slots.TryInsert(practice, "cell_slot", blue, null), Is.False);
        Assert.That(slots.TryInsert(live, "cell_slot", blue, null), Is.True);
        CheckBeam(live, "N14MFLaserBlue", true);
        Assert.That(slots.TryEject(live, "cell_slot", null, out _), Is.True);
        Assert.That(slots.TryInsert(fallout, "gun_magazine", blue, null), Is.True);
        CheckBeam(fallout, "N14MFLaserBlue", true);

        void CheckBeam(EntityUid gun, string expected, bool damaging)
        {
            var take = new TakeAmmoEvent(1, [], coords, null);
            SEntMan.EventBus.RaiseLocalEvent(gun, take);
            Assert.That(take.Ammo, Has.Count.EqualTo(1), expected);
            var beam = take.Ammo[0].Entity!.Value;
            Assert.That(SComp<MetaDataComponent>(beam).EntityPrototype?.ID, Is.EqualTo(expected));
            Assert.That(SEntMan.HasComponent<HitscanBasicDamageComponent>(beam), Is.EqualTo(damaging));
        }
    }

    private void CheckRadio(EntityUid knight, EntityCoordinates coords)
    {
        var headset = FindOnMap("N14ClothingHeadsetBrotherhoodOfSteel", coords.EntityId);
        var handheld = SEntMan.SpawnAtPosition("RadioHandheld", coords);
        Assert.That(SEntMan.HasComponent<TunableRadioComponent>(handheld), Is.False);
        var receiver = SEntMan.EnsureComponent<LinkedRadioTestReceiverComponent>(headset);
        var radio = SEntMan.System<RadioSystem>();
        var channel = SProtoMan.Index<RadioChannelPrototype>(HandheldId);
        radio.SendRadioMessage(knight, "public frequency check", channel, handheld);
        Assert.That(receiver.Messages, Is.EqualTo(1));
        SEntMan.EventBus.RaiseLocalEvent(headset, new SelectHandheldRadioFrequencyMessage(1400));
        radio.SendRadioMessage(knight, "fixed handset off frequency", channel, handheld);
        Assert.That(receiver.Messages, Is.EqualTo(1));
        var brotherhood = SProtoMan.Index<RadioChannelPrototype>(BrotherhoodOfSteelId);
        Assert.That(brotherhood.KeyCode, Is.EqualTo('b'));
        radio.SendRadioMessage(knight, "Brotherhood channel check", brotherhood, headset);
        Assert.That(receiver.Messages, Is.EqualTo(2));
    }
}
