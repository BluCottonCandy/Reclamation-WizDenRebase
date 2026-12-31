using Content.IntegrationTests.Fixtures;
using Content.Server._Misfits.Pets;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class ReclamationMirelurkTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> N14PetMirelurkId = "N14PetMirelurk";

    [TestCase("N14MobMirelurk")]
    [TestCase("N14MobRadMirelurk")]
    [TestCase("N14MobPetMirelurk")]
    public async Task ShellUsesTheSameRatesForEquivalentRounds(string species)
    {
        try
        {
            await CreateTestMap();
            await Server.WaitAssertion(() =>
            {
                var mirelurk = SSpawnAtPosition(species, TestMap.GridCoords);
                var shell = SComp<ReflectComponent>(mirelurk);
                var genericReflector = new ReflectComponent { Reflects = ReflectType.NonEnergy, ReflectProb = 0.25f };
                foreach (var (id, expected) in new (string, float)[]
                {
                    ("BulletPistol", 0.5f), ("N14Bullet9mm", 0.5f),
                    ("BulletRifle", 0.4f), ("BulletLightRifle", 0.4f), ("BulletCaselessRifle", 0.4f),
                    ("N14Bullet556", 0.4f), ("N14Bullet762", 0.4f), ("BulletMagnum", 0f),
                })
                {
                    var bullet = SSpawnAtPosition(id, TestMap.GridCoords);
                    var type = SComp<ReflectiveComponent>(bullet).Reflective;
                    Assert.That(ReflectSystem.GetReflectChance(shell, type), Is.EqualTo(expected), id);
                    if (id.StartsWith("Bullet"))
                        Assert.That(ReflectSystem.GetReflectChance(genericReflector, type), Is.EqualTo(0.25f), id);
                }

                var pistol = SSpawnAtPosition("BulletPistol", TestMap.GridCoords);
                var shot = SComp<ProjectileComponent>(pistol);
                shell.ReflectProbByType = new(shell.ReflectProbByType!);
                foreach (var rate in new[] { 0f, 1f })
                {
                    shell.ReflectProbByType![ReflectType.SmallCaliber] = rate;
                    var ev = new ProjectileReflectAttemptEvent(pistol, shot, false);
                    SEntMan.EventBus.RaiseLocalEvent(mirelurk, ref ev);
                    Assert.That(ev.Cancelled, Is.EqualTo(rate == 1f));
                }
                Assert.That(shot.Shooter, Is.EqualTo(mirelurk));
                shell.ReflectProbByType![ReflectType.SmallCaliber] = 0.5f;
                var perk = SProtoMan.Index<TraitPrototype>(N14PetMirelurkId);
                Assert.That(perk.Cost, Is.EqualTo(8));
                var owner = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                foreach (var special in perk.Specials)
                    special.AfterEquip(owner);

                var markers = SEntMan.EntityQueryEnumerator<MisfitsPetSpawnerOwnerComponent, GhostRoleMobSpawnerComponent>();
                var matchingMarkers = 0;
                while (markers.MoveNext(out _, out var purchaser, out var marker))
                {
                    if (purchaser.Owner == owner && marker.Prototype?.Id == "N14MobPetMirelurk")
                        matchingMarkers++;
                }
                Assert.That(matchingMarkers, Is.EqualTo(1));
            });
        }
        catch (System.Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
    }
}
