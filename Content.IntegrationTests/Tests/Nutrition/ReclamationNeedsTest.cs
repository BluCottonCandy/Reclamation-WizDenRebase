using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Nutrition;

public sealed class ReclamationNeedsTest : GameTest
{
    [TestCase("MobHuman", 0.15f, 0.15f)]
    [TestCase("N14MobGhoul", 0.15f, 0.15f)]
    [TestCase("N14MobGhoulGlowing", 0.5f, 0.25f)]
    [TestCase("MobReptilian", 0f, 0f)]
    public async Task NeedsUseSpeciesRatesAndRecoverIndependently(string prototype, float hunger, float thirst)
    {
        await CreateTestMap();
        EntityUid patient = default;
        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition(prototype, TestMap.GridCoords);
            SetNeeds(patient, 20, 50);
        });
        await Server.WaitRunTicks(second * 2 + 1);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict;
            var starved = damage.GetValueOrDefault("Starvation").Float();
            var parched = damage.GetValueOrDefault("Dehydration").Float();
            Assert.That(starved, Is.InRange(hunger * 2 - 0.01f, hunger * 3 + 0.01f));
            Assert.That(parched, Is.InRange(thirst * 2 - 0.01f, thirst * 3 + 0.01f));
            SetNeeds(patient, 180, 50);
        });
        await Server.WaitRunTicks(second * 4);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict;
            Assert.That(damage.GetValueOrDefault("Starvation").Float(), Is.Zero);
            Assert.That(damage.GetValueOrDefault("Dehydration").Float(), Is.GreaterThanOrEqualTo(thirst * 5));
            SetNeeds(patient, 180, 550);
        });
        await Server.WaitRunTicks(second * 8);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<DamageableSystem>().GetAllDamage(patient).DamageDict.GetValueOrDefault("Dehydration").Float(), Is.Zero));
    }

    private void SetNeeds(EntityUid uid, int hunger, int thirst)
    {
        var needs = SEntMan.System<SatiationSystem>();
        var patient = new Entity<SatiationComponent>(uid, SComp<SatiationComponent>(uid));
        needs.SetValue(patient, SatiationSystem.Hunger, value: hunger);
        needs.SetValue(patient, SatiationSystem.Thirst, value: thirst);
    }
}
