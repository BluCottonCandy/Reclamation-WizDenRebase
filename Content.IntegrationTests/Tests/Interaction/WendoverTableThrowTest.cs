using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Interaction;

public sealed class WendoverTableThrowTest : GameTest
{
    [TestCase("N14TableMetalGrate", false)]
    [TestCase("N14TableCounterBar", false)]
    [TestCase("N14TableWoodSettler", false)]
    [TestCase("Table", true)]
    public async Task ThrownSpearHit(string prototype, bool takesHit)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var table = SSpawnAtPosition(prototype, map.GridCoords);
            var spear = SSpawnAtPosition("Spear", map.GridCoords);
            var thrown = SEntMan.EnsureComponent<ThrownItemComponent>(spear);
            var damage = SEntMan.System<DamageableSystem>();
            var previousDamage = damage.GetTotalDamage(table);
            SEntMan.System<ThrownItemSystem>().ThrowCollideInteraction(thrown, spear, table);
            Assert.That(damage.GetTotalDamage(table) > previousDamage, Is.EqualTo(takesHit));
            var embeddedIn = SComp<EmbeddableProjectileComponent>(spear).EmbeddedIntoUid;
            Assert.That(embeddedIn, Is.EqualTo(takesHit ? table : (EntityUid?) null));
        });
    }
}
