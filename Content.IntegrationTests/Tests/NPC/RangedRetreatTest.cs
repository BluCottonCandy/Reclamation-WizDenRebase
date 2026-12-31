using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.NPC.Components;
using Content.Server.NPC.Events;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.NPC;

public sealed class RangedRetreatTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> N14PetCentaurId = "N14PetCentaur";

    [TestCase("MobHivebotRanged", true)]
    [TestCase("N14MobCentaur", false)]
    public async Task RetreatTakesPrecedenceWithinTwoAndAHalfTiles(string prototype, bool usesSidestep)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var npc = SSpawnAtPosition(prototype, TestMap.GridCoords);
            var target = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var combat = SEntMan.EnsureComponent<NPCRangedCombatComponent>(npc);
            combat.Target = target;
            var steering = SEntMan.System<NPCSteeringSystem>().Register(npc, TestMap.GridCoords);
            var transform = SEntMan.System<SharedTransformSystem>();
            var xform = SComp<TransformComponent>(npc);
            if (usesSidestep)
                SEntMan.EnsureComponent<NPCJukeComponent>(npc).JukeType = JukeType.AdjacentTile;

            void Steer(float distance)
            {
                transform.SetCoordinates(target, TestMap.GridCoords.Offset(new Vector2(distance, 0)));
                System.Array.Clear(steering.Interest);
                steering.CanSeek = true;
                var ev = new NPCSteeringEvent(steering, xform, transform.GetWorldPosition(npc), Angle.Zero);
                SEntMan.EventBus.RaiseLocalEvent(npc, ref ev);
            }

            foreach (var distance in new[] { 0.5f, 2.5f })
            {
                Steer(distance);
                Assert.That(steering.CanSeek, Is.False);
                var strongest = System.Array.IndexOf(steering.Interest, steering.Interest.Max());
                Assert.That(NPCSteeringSystem.Directions[strongest].X, Is.LessThan(-0.95f));
            }

            SEntMan.RemoveComponent<NPCJukeComponent>(npc);
            Steer(2.51f);
            Assert.That(steering.CanSeek, Is.True);
            Assert.That(steering.Interest, Is.All.EqualTo(0f));
            combat.Status = CombatStatus.NotInSight;
            Steer(1f);
            Assert.That(steering.CanSeek, Is.True);
        });
    }

    [TestCase("MobHivebotRanged")]
    [TestCase("N14MobCentaur")]
    public async Task MobileShooterActuallyStepsAway(string prototype)
    {
        await CreateTestMap();
        EntityUid npc = default;
        float start = 0f;
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var map = SEntMan.System<SharedMapSystem>();
                var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
                for (var x = -4; x <= 4; x++)
                for (var y = -2; y <= 2; y++)
                    map.SetTile(TestMap.Grid, TestMap.Grid, new Vector2i(x, y), floor);

                var enemy = SSpawnAtPosition("MobHuman", TestMap.GridCoords.Offset(new Vector2(2f, 0.5f)));
                Server.PlayerMan.SetAttachedEntity(session, enemy);
                npc = SSpawnAtPosition(prototype, TestMap.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
                SComp<HTNComponent>(npc).Enabled = false;
                SEntMan.System<NPCSystem>().WakeNPC(npc);
                var combat = SEntMan.EnsureComponent<NPCRangedCombatComponent>(npc);
                combat.Target = enemy;
                SEntMan.System<NPCSteeringSystem>().Register(npc, SComp<TransformComponent>(enemy).Coordinates);
                start = SEntMan.System<SharedTransformSystem>().GetWorldPosition(npc).X;
            });

            await RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate);
            await Server.WaitAssertion(() =>
            {
                var finish = SEntMan.System<SharedTransformSystem>().GetWorldPosition(npc).X;
                TestContext.Progress.WriteLine($"{prototype} moved {start - finish:F2} tiles away.");
                Assert.That(start - finish, Is.GreaterThan(0.2f));
            });
        }
        catch (System.Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
        }
    }

    [Test]
    public async Task StationaryTurretDoesNotRetreat()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var turret = SSpawnAtPosition("WeaponTurretSyndicate", TestMap.GridCoords);
            var enemy = SSpawnAtPosition("MobHuman", TestMap.GridCoords.Offset(new Vector2(1, 0)));
            var combat = SEntMan.EnsureComponent<NPCRangedCombatComponent>(turret);
            combat.Target = enemy;
            combat.Status = CombatStatus.Normal;
            var steering = new NPCSteeringComponent();
            var ev = new NPCSteeringEvent(steering, SComp<TransformComponent>(turret),
                SEntMan.System<SharedTransformSystem>().GetWorldPosition(turret), Angle.Zero);
            SEntMan.EventBus.RaiseLocalEvent(turret, ref ev);
            Assert.That(steering.CanSeek, Is.True);
            Assert.That(steering.Interest, Is.All.EqualTo(0f));
        });
    }

    [Test]
    public async Task CentaurPetSpawnsWithItsOriginalRestrictionAndSpit()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var perk = SProtoMan.Index<TraitPrototype>(N14PetCentaurId);
            Assert.That(perk.Cost, Is.EqualTo(8));
            var requirement = perk.Reclamation!.Requirements.Single();
            Assert.That(requirement.Values, Is.EquivalentTo(new[] { "SuperMutant", "Nightkin" }));
            var owner = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            foreach (var special in perk.Specials)
                special.AfterEquip(owner);
            var pet = SSpawnAtPosition("N14MobPetCentaur", TestMap.GridCoords);
            var guns = SEntMan.System<Content.Shared.Weapons.Ranged.Systems.SharedGunSystem>();
            Assert.That(guns.GetAmmoCount(pet), Is.EqualTo(20));
            Assert.That(guns.AttemptShoot(pet, (pet, SComp<Content.Shared.Weapons.Ranged.Components.GunComponent>(pet)),
                TestMap.GridCoords.Offset(new Vector2(6, 0))), Is.True);
            Assert.That(guns.GetAmmoCount(pet), Is.EqualTo(19));
        });
    }
}
