using Content.Shared._Misfits.Vehicles.Vertibird;
using Content.Shared._MultiZ.Core.Components;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class ReclamationAircraftTest : InteractionTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> N14VertibirdPilotPerkId = "N14VertibirdPilotPerk";

    protected override string PlayerPrototype => "MobHuman";

    [TestCase("N14VehicleHotAirBalloon")]
    [TestCase("N14VehicleVertibird")]
    public async Task PilotTrainingAndHarness(string prototype)
    {
        await AddAtmosphere();
        await AddGravity();
        var aircraft = ToServer(await SpawnTarget(prototype));
        var seconds = STiming.TickRate;
        await Activate();
        await SendBui(VertibirdUiKey.Key, new VertibirdSelectSeatMessage(0));
        await Server.WaitAssertion(() => Assert.That(SComp<VertibirdComponent>(aircraft).Pilot, Is.Null));
        await Server.WaitPost(() =>
        {
            foreach (var special in SProtoMan.Index<TraitPrototype>(N14VertibirdPilotPerkId).Specials)
                special.AfterEquip(SPlayer);
        });
        await SendBui(VertibirdUiKey.Key, new VertibirdSelectSeatMessage(0));
        await AwaitDoAfters();
        await RunTicks(seconds);
        var ground = EntityUid.Invalid;
        var sky = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            ground = SComp<TransformComponent>(aircraft).MapUid!.Value;
            sky = MapSystem.CreateMap(out _);
            SEntMan.EnsureComponent<MZMapComponent>(ground).MapAbove = sky;
            var skyLevel = SEntMan.EnsureComponent<MZMapComponent>(sky);
            skyLevel.MapBelow = ground;
            skyLevel.Depth = 1;
            var craft = SComp<VertibirdComponent>(aircraft);
            craft.DebugInstantFlight = true;
            Assert.That(craft.Pilot, Is.EqualTo(SPlayer));
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(aircraft));
            UseFlightControl(craft.FlightActionEntity);
            Assert.That(craft.State, Is.EqualTo(VertibirdFlightState.Starting));
        });
        await RunTicks(4);
        await Server.WaitAssertion(() =>
        {
            var craft = SComp<VertibirdComponent>(aircraft);
            Assert.That(craft.State, Is.EqualTo(VertibirdFlightState.Cruising));
            UseFlightControl(craft.MoveUpActionEntity);
        });
        await RunTicks(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(aircraft).MapUid, Is.EqualTo(sky));
            Assert.That(SComp<TransformComponent>(SPlayer).MapUid, Is.EqualTo(sky));
            UseFlightControl(SComp<VertibirdComponent>(aircraft).MoveDownActionEntity);
        });
        await RunTicks(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(SPlayer).MapUid, Is.EqualTo(ground));
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(aircraft));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryUnbuckle(SPlayer, SPlayer), Is.True);
        });
        await RunTicks(seconds * 4);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(aircraft)));
        await RunTicks(seconds * 2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.Null);
            Assert.That(SComp<VertibirdComponent>(aircraft).Pilot, Is.Null);
            SEntMan.DeleteEntity(sky);
        });
    }

    private void UseFlightControl(EntityUid? control)
    {
        Assert.That(control, Is.Not.Null);
        var action = control!.Value;
        SEntMan.System<SharedActionsSystem>().PerformAction(SPlayer, (action, SComp<ActionComponent>(action)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PassengerHarness(bool forceExit)
    {
        await AddAtmosphere();
        await AddGravity();
        var aircraft = ToServer(await SpawnTarget("N14VehicleVertibird"));
        await Activate();
        await SendBui(VertibirdUiKey.Key, new VertibirdSelectSeatMessage(2));
        await AwaitDoAfters();
        var seconds = STiming.TickRate;
        await RunTicks(seconds);
        var buckles = SEntMan.System<SharedBuckleSystem>();
        var chair = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(aircraft));
            var helper = SSpawnAtPosition("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(buckles.TryUnbuckle(SPlayer, helper), Is.True);
            if (!forceExit)
                return;

            buckles.Unbuckle(SPlayer, null);
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.Null);
            chair = SSpawnAtPosition("Chair", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(buckles.TryBuckle(SPlayer, SPlayer, chair), Is.True);
        });
        await RunTicks(seconds * 4);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(forceExit ? chair : aircraft)));
        await RunTicks(seconds * 2);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.EqualTo(forceExit ? chair : (EntityUid?) null)));
    }

    [Test]
    public async Task OrdinaryChairReleasesImmediately()
    {
        await AddAtmosphere();
        var chair = ToServer(await SpawnTarget("Chair"));
        var buckles = SEntMan.System<SharedBuckleSystem>();
        await Server.WaitAssertion(() => Assert.That(buckles.TryBuckle(SPlayer, SPlayer, chair), Is.True));
        await RunTicks(STiming.TickRate);
        await Server.WaitAssertion(() =>
        {
            Assert.That(buckles.TryUnbuckle(SPlayer, SPlayer), Is.True);
            Assert.That(SComp<BuckleComponent>(SPlayer).BuckledTo, Is.Null);
        });
    }
}
