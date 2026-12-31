using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared._ReclamationProject.Medical.BioMonitor;
using Content.Server._ReclamationProject.Hallucinations;
using Content.Server._ReclamationProject.Medical.BioMonitor;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using System.Linq;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.Random;
using Content.Shared.Chemistry.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class ReclamationClearHeadedTest : GameTest
{
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> UnstableId = "Unstable";
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> ClearHeadedId = "ClearHeaded";

    // Isolate Reclamation's chem flavor route from WizDen's separate rainbow status effect.
    [Robust.UnitTesting.Pool.TestPrototypes]
    private const string FlavorOnly = """
        - type: reagent
          id: TestReclamationFlavorOnly
          name: reagent-name-Berserker-mixture
          desc: reagent-desc-Berserker-mixture
          physicalDesc: reagent-physical-desc-roaring
          color: "#4a0404"
          metabolisms:
            Bloodstream:
              effects:
              - !type:AmbientDrugFlavorText
                cooldownId: TestFlavor
                messageKeys: [drug-ambience-Berserker-mixture-1]
        """;

    [Test]
    public async Task PrivateEncountersStayOnTheAffectedClient()
    {
        await CreateTestMap();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        NetEntity body = default;
        EntityUid patient = default;
        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        try
        {
            await Server.WaitPost(() =>
            {
                patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                SEntMan.EnsureComponent<UnstableComponent>(patient);
                body = SEntMan.GetNetEntity(patient);
                Server.PlayerMan.SetAttachedEntity(session, patient);
            });
            await RunTicksSync(second);
            await Client.WaitAssertion(() =>
            {
                var clientBody = CEntMan.GetEntity(body);
                var visuals = CEntMan.System<Content.Client._ReclamationProject.Hallucinations.DrugHallucinationSystem>();
                Assert.That(visuals.SpawnEncounter(clientBody, false, "ReclamationPhantomGhoul", false), Is.True);
                Assert.That(CEntMan.Count<HallucinationEnemyComponent>(), Is.InRange(1, 3));
                Assert.That(visuals.SpawnTemptations(clientBody, HallucinationKind.Drink), Is.True);
                Assert.That(visuals.SpawnWeather(clientBody), Is.True);
                var map = CEntMan.GetComponent<TransformComponent>(clientBody).MapUid!.Value;
                Assert.That(CEntMan.System<Content.Client.Weather.WeatherSystem>().TryGetPrivateWeather(map, out _, out _), Is.True);
            });
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.Count<HallucinationEnemyComponent>(), Is.Zero);
                var map = SComp<TransformComponent>(patient).MapUid!.Value;
                Assert.That(SEntMan.System<StatusEffectsSystem>().HasEffectComp<Content.Shared.Weather.WeatherStatusEffectComponent>(map), Is.False);
                SEntMan.RemoveComponent<UnstableComponent>(patient);
                SEntMan.EnsureComponent<DrugHallucinationResistanceComponent>(patient);
            });
            await RunTicksSync(second);
            await Client.WaitAssertion(() =>
            {
                var clientBody = CEntMan.GetEntity(body);
                var visuals = CEntMan.System<Content.Client._ReclamationProject.Hallucinations.DrugHallucinationSystem>();
                Assert.That(visuals.SpawnEncounter(clientBody, true, "ReclamationPhantomGhoul", false), Is.False);
                Assert.That(visuals.SpawnTemptations(clientBody, HallucinationKind.Food), Is.False);
                Assert.That(visuals.SpawnWeather(clientBody), Is.False);
            });
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine(error.ToString());
            throw;
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task MedicalScanSeparatesPerceivedCollapseFromRealInjury(bool injuredWhileDown)
    {
        try
        {
            await CreateTestMap();
            EntityUid patient = default, medic = default;
            var encounter = Guid.NewGuid();
            var second = Server.ResolveDependency<IGameTiming>().TickRate;
            BioMonitorStateMessage Read() => SEntMan.System<BioMonitorSystem>().BuildState(medic, patient, BioMonitorSource.Scanner);
            await Server.WaitAssertion(() =>
            {
                var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
                air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
                air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
                SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(TestMap.MapUid, false, air);
                patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                medic = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                foreach (var special in SProtoMan.Index<TraitPrototype>(UnstableId).Specials)
                    special.AfterEquip(patient);
                Assert.That(SEntMan.System<HallucinationPainSystem>().Begin(patient, encounter), Is.True);
            });

            for (var i = 0; i < 4; i++)
            {
                await Server.WaitAssertion(() => Assert.That(SEntMan.System<HallucinationPainSystem>().Hit(patient, encounter, false), Is.True));
                if (i < 3)
                    await RunTicksSync(second / 4);
            }
            await Server.WaitAssertion(() =>
            {
                var scan = Read();
                Assert.That(scan.Unconscious, Is.True);
                Assert.That(scan.Critical || scan.Dead, Is.False);
                Assert.That(SEntMan.System<Content.Shared.ActionBlocker.ActionBlockerSystem>().CanConsciouslyPerformAction(patient), Is.False);
                Assert.That(scan.Overall, Is.EqualTo(100));
                Assert.That(scan.TotalDamage, Is.Zero);
                Assert.That(scan.BleedRate, Is.Zero);
                Assert.That(scan.Parts.SelectMany(part => part.Damage), Is.Empty);
                if (!injuredWhileDown)
                    return;
                SEntMan.System<DamageableSystem>().ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Heat"] = 110 } }, true);
                var hurt = Read();
                Assert.That(hurt.Critical, Is.True);
                Assert.That(hurt.BodyDamage["Heat"], Is.EqualTo(110));
            });
            await RunTicksSync(second * 2);
            await Server.WaitAssertion(() =>
            {
                var scan = Read();
                Assert.That(scan.Critical, Is.EqualTo(injuredWhileDown));
                if (!injuredWhileDown)
                {
                    Assert.That(scan.Unconscious, Is.False, "A healthy patient should wake after the one-second collapse.");
                    Assert.That(scan.TotalDamage, Is.Zero, "Hallucination recovery must leave a healthy body uninjured.");
                }
                else
                    Assert.That(scan.BodyDamage["Heat"], Is.EqualTo(
                        SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict["Heat"].Float()));
            });
        }
        catch (Exception error)
        {
            TestContext.Progress.WriteLine(error.ToString());
            throw;
        }
    }

    [TestCase("SpaceDrugs")]
    [TestCase("Bananadine")]
    [TestCase("Berserkermix")]
    [TestCase("TestReclamationFlavorOnly")]
    public async Task OnlyNewDosesCanGiveTheBodyUnstable(string reagent)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var resistant = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            foreach (var special in SProtoMan.Index<TraitPrototype>(ClearHeadedId).Specials)
                special.AfterEquip(resistant);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var sample = SComp<BloodstreamComponent>(patient);
            Assert.That(solutions.ResolveSolution(patient, sample.BloodSolutionName, ref sample.BloodSolution), Is.True);
            var blood = sample.BloodSolution!.Value;
            var bloodstream = SEntMan.System<BloodstreamSystem>();
            var rng = Server.ResolveDependency<IRobustRandom>();
            var reference = new RobustRandom();
            int SeedFor(bool successful)
            {
                for (var seed = 0; ; seed++)
                {
                    reference.SetSeed(seed);
                    if (reference.Prob(0.05f) == successful)
                        return seed;
                }
            }
            var wins = SeedFor(true);
            rng.SetSeed(SeedFor(false));
            Assert.That(bloodstream.TryAddToBloodstream(patient, new Solution(reagent, 4)), Is.True);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(patient), Is.False);
            rng.SetSeed(wins);
            solutions.UpdateChemicals(blood, false);
            solutions.RemoveReagent(blood, reagent, 1);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(patient), Is.False);
            Assert.That(bloodstream.TryAddToBloodstream(patient, new Solution(reagent, 2)), Is.True);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(patient), Is.True);
            solutions.RemoveReagent(blood, reagent, 10);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(patient), Is.True);
            rng.SetSeed(wins);
            Assert.That(bloodstream.TryAddToBloodstream(resistant, new Solution(reagent, 4)), Is.True);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(resistant), Is.False);
            var nextBody = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Assert.That(SEntMan.HasComponent<UnstableComponent>(nextBody), Is.False);
        });
    }

    [Test]
    public async Task SpaceDrugsTintOnlyCharactersWithoutClearHeaded()
    {
        await CreateTestMap();
        EntityUid resistant = default, ordinary = default;

        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        void Apply(EntityUid user)
        {
            foreach (var special in SProtoMan.Index<TraitPrototype>(ClearHeadedId).Specials)
                special.AfterEquip(user);
        }

        await Server.WaitAssertion(() =>
        {
            resistant = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            ordinary = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(resistant);
            var bloodstream = SEntMan.System<BloodstreamSystem>();
            foreach (var target in new[] { resistant, ordinary })
                Assert.That(bloodstream.TryAddToBloodstream(target, new Solution("SpaceDrugs", 10)), Is.True);
        });
        await RunTicksSync(second * 6);
        await Server.WaitAssertion(() =>
        {
            var effects = SEntMan.System<StatusEffectsSystem>();
            Assert.That(effects.TryGetStatusEffect(ordinary, "StatusEffectSeeingRainbow", out _), Is.True);
            Assert.That(effects.TryGetStatusEffect(resistant, "StatusEffectSeeingRainbow", out _), Is.False);
            Apply(ordinary);
        });
        await RunTicksSync(second);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<StatusEffectsSystem>().TryGetStatusEffect(ordinary, "StatusEffectSeeingRainbow", out _), Is.False));
    }
}
