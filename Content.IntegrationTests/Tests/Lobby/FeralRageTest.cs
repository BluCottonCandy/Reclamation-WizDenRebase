using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Polymorph.Components;
using Content.Shared._Misfits.Ghoul;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Body;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Client.GameObjects;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Mobs.Systems;
using Content.Shared.Mind;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class FeralRageTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> MisfitsFeralRageId = "MisfitsFeralRage";

    [TestCase("Ghoul")]
    [TestCase("GhoulGlowing")]
    public async Task PlayableAndPreviewUseGhoulOrgans(string species)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var definition = SProtoMan.Index<SpeciesPrototype>(species);
            Assert.That(definition.RoundStart, Is.True);
            var patient = SSpawnAtPosition(definition.Prototype, TestMap.GridCoords);
            foreach (var category in new[] { "Ears", "Tongue", "Appendix" })
            {
                var organ = SEntMan.System<BodySystem>().EnumerateOrgans<MetaDataComponent>(patient)
                    .Single(item => item.Comp1.Category?.Id == category);
                Assert.That(organ.Comp2.EntityPrototype!.ID, Is.EqualTo($"N14Organ{species}{category}"));
            }

            var damage = SEntMan.System<DamageableSystem>();
            var rads = new DamageSpecifier { DamageDict = { ["Radiation"] = 10 } };
            damage.ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } });
            var blunt = damage.GetAllDamage(patient).DamageDict["Blunt"];
            damage.ChangeDamage(patient, rads, ignoreResistances: true);
            Assert.That(damage.GetAllDamage(patient).DamageDict["Blunt"], Is.LessThan(blunt));
            var radiation = damage.GetAllDamage(patient).DamageDict.GetValueOrDefault("Radiation").Float();
            Assert.That(radiation, Is.EqualTo(species == "GhoulGlowing" ? 0f : 10f));
            Assert.That(rads.DamageDict.Count, Is.EqualTo(1));
        });
        await Client.WaitAssertion(() =>
        {
            var definition = CProtoMan.Index<SpeciesPrototype>(species);
            var doll = CEntMan.SpawnEntity(definition.DollPrototype, MapCoordinates.Nullspace);
            try
            {
                var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
                CEntMan.System<SharedVisualBodySystem>().ApplyProfileTo(doll, profile);
                var organs = CEntMan.System<BodySystem>().EnumerateOrgans<SpriteComponent>(doll).ToArray();
                foreach (var category in new[] { "Ears", "Tongue", "Appendix" })
                {
                    var organ = organs.Single(item => item.Comp1.Category?.Id == category);
                    Assert.That(organ.Comp2.BaseRSI?.Path.ToString(),
                        Does.EndWith($"/_Nuclear14/Mobs/Species/{species}/organs.rsi"));
                }
            }
            finally
            {
                CEntMan.DeleteEntity(doll);
            }
        });
    }

    [TestCase("Hyronalin", "RadAwayDiluted", 0.5f)]
    [TestCase("Arithrazine", "RadAway", 1f)]
    public async Task WizDenMedicineMatchesReclamation(string medicine, string reference, float reduction)
    {
        await CreateTestMap();
        EntityUid patient = default;
        await Server.WaitAssertion(() =>
        {
            var trait = SProtoMan.Index<TraitPrototype>(MisfitsFeralRageId);
            Assert.That(trait.Reclamation!.Requirements.Single().Values, Is.EquivalentTo(new[] { "Ghoul", "GhoulGlowing" }));
            patient = SSpawnAtPosition("N14MobGhoul", TestMap.GridCoords);
            foreach (var special in trait.Specials)
                special.AfterEquip(patient);
            var feral = SComp<FeralGhoulifyOverTimeComponent>(patient);
            var chem = SEntMan.System<SharedEntityEffectsSystem>();
            foreach (var id in new[] { medicine, reference })
            {
                var drug = SProtoMan.Index<ReagentPrototype>(id);
                var dose = drug.Metabolisms!.Metabolisms.First(p => p.Key.Id == "Bloodstream").Value;
                feral.CurrentFeral = 20;
                chem.ApplyEffects(patient, dose.Effects);
                Assert.That(feral.CurrentFeral, Is.EqualTo(20 - reduction));
                feral.CurrentFeral = 0.1f;
                chem.ApplyEffects(patient, dose.Effects);
                Assert.That(feral.CurrentFeral, Is.Zero);
            }
        });
        await Server.WaitRunTicks(Server.ResolveDependency<IGameTiming>().TickRate + 2);
        await Server.WaitAssertion(() =>
        {
            var feral = SComp<FeralGhoulifyOverTimeComponent>(patient);
            Assert.That(feral.CurrentFeral, Is.Positive);
            feral.CurrentFeral = 20;
            Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToBloodstream(patient, new Solution(medicine, 5)), Is.True);
        });
        await RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 6);
        await Server.WaitAssertion(() => Assert.That(SComp<FeralGhoulifyOverTimeComponent>(patient).CurrentFeral, Is.LessThan(20)));
    }

    [Test]
    public async Task DeathKeepsFeralBodyAndCleanupRestoresOriginal()
    {
        try
        {
            await CreateTestMap();
            EntityUid original = default;
            EntityUid monster = default;
            EntityUid mind = default;
            await Server.WaitAssertion(() =>
            {
                original = SSpawnAtPosition("N14MobGhoulGlowing", TestMap.GridCoords);
                var feral = SEntMan.EnsureComponent<FeralGhoulifyOverTimeComponent>(original);
                var minds = SEntMan.System<SharedMindSystem>();
                mind = minds.CreateMind(null).Owner;
                minds.TransferTo(mind, original);
                feral.CurrentFeral = 100;
                feral.FeralChance = 1;
            });
            await Server.WaitRunTicks(Server.ResolveDependency<IGameTiming>().TickRate + 2);
            await Server.WaitAssertion(() =>
            {
                var transformed = SEntMan.EntityQueryEnumerator<PolymorphedEntityComponent>();
                while (transformed.MoveNext(out var uid, out var transformedBody))
                {
                    if (transformedBody.Parent == original)
                        monster = uid;
                }
                Assert.That(monster, Is.Not.EqualTo(EntityUid.Invalid));
                var observer = SComp<MindComponent>(mind).OwnedEntity;
                Assert.That(observer, Is.Not.Null);
                Assert.That(SComp<MetaDataComponent>(observer!.Value).EntityPrototype!.ID, Is.EqualTo("MobObserver"));
                Assert.That(SEntMan.System<SharedMindSystem>().TryGetMind(monster, out _, out _), Is.False);
                Assert.That(SComp<MetaDataComponent>(monster).EntityPrototype!.ID, Is.EqualTo("N14MobGhoulFeral"));
                Assert.That(SComp<TransformComponent>(original).MapID, Is.Not.EqualTo(TestMap.MapId));
                SEntMan.System<DamageableSystem>().ChangeDamage(monster,
                    new DamageSpecifier { DamageDict = { ["Slash"] = 120 } }, ignoreResistances: true);
            });
            await Server.WaitRunTicks(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.System<MobStateSystem>().IsDead(monster), Is.True);
                Assert.That(SComp<TransformComponent>(original).MapID, Is.Not.EqualTo(TestMap.MapId));
                SEntMan.QueueDeleteEntity(monster);
            });
            await Server.WaitRunTicks(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Deleted(monster), Is.True);
                Assert.That(SComp<TransformComponent>(original).MapID, Is.EqualTo(TestMap.MapId));
                Assert.That(SEntMan.HasComponent<FeralGhoulifyOverTimeComponent>(original), Is.False);
            });
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine(error);
            throw;
        }
    }
}
