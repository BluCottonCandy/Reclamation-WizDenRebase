using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Radio.EntitySystems;
using Content.Shared._MultiZ.Core.Components;
using Content.Shared.Maps;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class LinkedLevelRadioTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<GameMapPrototype> EmptyId = "Empty";
    private static readonly Robust.Shared.Prototypes.ProtoId<RadioChannelPrototype> MedicalId = "Medical";
    private static readonly Robust.Shared.Prototypes.ProtoId<RadioChannelPrototype> CentComId = "CentCom";

    [Test]
    public async Task SendsAcrossTheLocationUsingItsOwnTelecomServer()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var radios = SEntMan.System<RadioSystem>();
            var groundTemplate = SProtoMan.Index<GameMapPrototype>(EmptyId);
            var location = groundTemplate.Persistence(groundTemplate.MapPath);
            location.MapsAbove = [location.MapPath];
            location.MapsBelow = [location.MapPath];
            var ticker = SEntMan.System<ServerGameTicker>();
            var grids = ticker.LoadGameMap(location, out var groundId, offset: new Vector2(12, 24),
                rot: Angle.FromDegrees(90));
            maps.InitializeMap(groundId);
            var ground = maps.GetMap(groundId);
            var links = SComp<MZMapComponent>(ground);
            var sky = links.MapAbove!.Value;
            var basement = links.MapBelow!.Value;
            var remote = maps.CreateMap(out var remoteId);
            try
            {
                var groundGrid = SComp<TransformComponent>(grids[0]);
                foreach (var level in new[] { sky, basement })
                {
                    var levelId = SComp<TransformComponent>(level).MapID;
                    var levelGrids = maps.GetAllGrids(levelId);
                    Assert.That(levelGrids.MoveNext(), Is.True);
                    var levelGrid = levelGrids.Current;
                    var placement = SComp<TransformComponent>(levelGrid.Owner);
                    Assert.That(placement.LocalPosition, Is.EqualTo(groundGrid.LocalPosition));
                    Assert.That(placement.LocalRotation, Is.EqualTo(groundGrid.LocalRotation));
                }

                var pilot = SSpawnAtPosition("MobHuman", new EntityCoordinates(sky, 0, 0));
                var headset = SSpawnAtPosition("ClothingHeadsetMedical", new EntityCoordinates(sky, 0, 0));
                var clinic = Receiver(ground, "Medical");
                var shelter = Receiver(basement, "Medical");
                var cockpit = Receiver(sky, "Medical");
                var elsewhere = Receiver(remote, "Medical");
                var otherChannel = Receiver(ground, "Engineering");
                var relay = SSpawnAtPosition("TelecomServerFilledMedical", new EntityCoordinates(ground, 0, 0));
                var farRelay = SSpawnAtPosition("TelecomServerFilledMedical", new EntityCoordinates(remote, 0, 0));
                var localPower = SComp<ApcPowerReceiverComponent>(relay);
                SComp<ApcPowerReceiverComponent>(farRelay).Powered = true;
                var channel = SProtoMan.Index<RadioChannelPrototype>(MedicalId);

                localPower.Powered = false;
                radios.SendRadioMessage(pilot, "remote relay only", channel, headset);
                Assert.That(clinic.Messages + cockpit.Messages + shelter.Messages + elsewhere.Messages, Is.Zero);

                localPower.Powered = true;
                radios.SendRadioMessage(pilot, "pilot to clinic", channel, headset);
                Assert.That(clinic.Messages, Is.EqualTo(1));
                Assert.That(shelter.Messages, Is.EqualTo(1));
                Assert.That(cockpit.Messages, Is.EqualTo(1));
                Assert.That(elsewhere.Messages + otherChannel.Messages, Is.Zero);

                var basementRadio = SSpawnAtPosition("ClothingHeadsetMedical", new EntityCoordinates(basement, 0, 0));
                radios.SendRadioMessage(pilot, "shelter to pilot", channel, basementRadio);
                Assert.That(cockpit.Messages, Is.EqualTo(2));

                localPower.Powered = false;
                SEntMan.EnsureComponent<TelecomExemptComponent>(headset);
                radios.SendRadioMessage(pilot, "local direct transmission", channel, headset);
                Assert.That(clinic.Messages, Is.EqualTo(3));
                Assert.That(elsewhere.Messages, Is.Zero);
                var distantLongRangeReceiver = Receiver(remote, "CentCom");
                radios.SendRadioMessage(pilot, "long-range transmission", SProtoMan.Index<RadioChannelPrototype>(CentComId), headset);
                Assert.That(distantLongRangeReceiver.Messages, Is.EqualTo(1));
            }
            finally
            {
                maps.DeleteMap(remoteId);
                SEntMan.DeleteEntity(sky);
                SEntMan.DeleteEntity(basement);
                maps.DeleteMap(groundId);
                SEntMan.DeleteEntity(links.NetworkUid);
            }
        });
    }

    private LinkedRadioTestReceiverComponent Receiver(EntityUid map, string channel)
    {
        var receiver = SSpawnAtPosition(null, new EntityCoordinates(map, 0, 0));
        SEntMan.EnsureComponent<ActiveRadioComponent>(receiver).Channels.Add(channel);
        return SEntMan.EnsureComponent<LinkedRadioTestReceiverComponent>(receiver);
    }
}

[RegisterComponent]
public sealed partial class LinkedRadioTestReceiverComponent : Component
{
    public int Messages;
}

public sealed partial class LinkedRadioTestReceiverSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<LinkedRadioTestReceiverComponent, RadioReceiveEvent>(OnReceived);
    }

    private void OnReceived(Entity<LinkedRadioTestReceiverComponent> receiver, ref RadioReceiveEvent args)
    {
        receiver.Comp.Messages++;
    }
}
