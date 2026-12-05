using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server._Misfits.Ghoul;
using Content.Shared._Misfits.Ghoul;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class RadiationDeathTest : GameTest
{
    [TestCase(29.99f, false)]
    [TestCase(30f, true)]
    public async Task NonRadiationKillingBlow(float radiation, bool shouldTransform)
    {
        await CreateTestMap();
        EntityUid patient = default;
        EntityUid originalHead = default;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            originalHead = Head(patient);
            var settings = SComp<GhoulifyOnRadiationDeathComponent>(patient);
            settings.GammaShieldChance = 1;
            settings.FeralChance = 1;
            var damage = SEntMan.System<DamageableSystem>();
            damage.ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Radiation"] = radiation } }, ignoreResistances: true);
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(patient), Is.True);
            damage.ChangeDamage(patient, new DamageSpecifier { DamageDict = { ["Piercing"] = 220 } }, ignoreResistances: true);
        });
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<HumanoidProfileComponent>(patient).Species.Id, Is.EqualTo(shouldTransform ? "Ghoul" : "Human"));
            Assert.That(SEntMan.System<MobStateSystem>().IsAlive(patient), Is.EqualTo(shouldTransform));
            Assert.That(SEntMan.HasComponent<AcquiredGhoulificationComponent>(patient), Is.EqualTo(shouldTransform));
            if (!shouldTransform)
                return;

            Assert.That(Head(patient), Is.EqualTo(originalHead));
            Assert.That(SComp<VisualOrganComponent>(originalHead).Data.RsiPath, Does.Contain("/Ghoul/"));
            Assert.That(SComp<PerkArmorComponent>(patient).Modifiers.Any(id => id == "N14GammaShield"), Is.True);
            Assert.That(SEntMan.HasComponent<FeralGhoulifyOverTimeComponent>(patient), Is.True);
            Assert.That(SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict["Asphyxiation"].Float(),
                Is.EqualTo(70f).Within(2));
        });
    }

    [TestCase("MobHuman", 7, false, true)]
    [TestCase("MobHuman", 4, false, false)]
    [TestCase("MobHuman", 7, true, false)]
    [TestCase("N14MobGhoul", 7, false, false)]
    [TestCase("N14MobGhoulGlowing", 7, false, false)]
    public async Task PromethineInBlood(string prototype, int units, bool expired, bool shouldCure)
    {
        await CreateTestMap();
        EntityUid patient = default;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition(prototype, TestMap.GridCoords);
            if (prototype != "MobHuman")
                return;
            // A pre-existing perk must survive both transformation and cure.
            SEntMan.EnsureComponent<PerkArmorComponent>(patient).Modifiers.Add("N14GammaShield");
            SEntMan.System<DamageableSystem>().ChangeDamage(patient,
                new DamageSpecifier { DamageDict = { ["Radiation"] = 210 } }, ignoreResistances: true);
        });
        await Server.WaitRunTicks(3);
        await Server.WaitAssertion(() =>
        {
            if (expired)
                SComp<AcquiredGhoulificationComponent>(patient).ReversibleUntil = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1;
            Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToBloodstream(patient, new Solution("Promethine", units)), Is.True);
        });
        await RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 6);
        await Server.WaitAssertion(() =>
        {
            var species = SComp<HumanoidProfileComponent>(patient).Species.Id;
            Assert.That(species, Is.EqualTo(shouldCure ? "Human" : prototype == "N14MobGhoulGlowing" ? "GhoulGlowing" : "Ghoul"));
            Assert.That(SEntMan.HasComponent<GhoulRadiationHealingComponent>(patient), Is.EqualTo(!shouldCure));
            if (shouldCure)
            {
                Assert.That(SComp<VisualOrganComponent>(Head(patient)).Data.RsiPath, Does.Contain("/Human/"));
                Assert.That(SEntMan.HasComponent<AcquiredGhoulificationComponent>(patient), Is.False);
                Assert.That(SComp<PerkArmorComponent>(patient).Modifiers.Any(id => id == "N14GammaShield"), Is.True);
            }
        });
    }

    private EntityUid Head(EntityUid uid) => SEntMan.System<BodySystem>().EnumerateOrgans<VisualOrganComponent>(uid)
        .Single(organ => organ.Comp1.Category?.Id == "Head").Owner;
}
