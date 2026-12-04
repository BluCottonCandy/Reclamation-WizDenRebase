#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._ReclamationProject.Blindness;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Lobby;

public sealed class ReclamationPerkTest : GameTest
{
    [Test]
    public async Task ValidateImportedTraitData()
    {
        await Server.WaitAssertion(() =>
        {
            var errors = SProtoMan.ValidateDirectory(new ResPath("/Prototypes/_Reclamation/Traits"));
            Assert.That(errors, Is.Empty, string.Join("\n", errors.SelectMany(pair =>
                pair.Value.Select(error => $"{pair.Key}: {error.ErrorReason}"))));
        });
    }

    [Test]
    public async Task GammaShieldAndDermalArmorStackWithSpeciesProtection()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            foreach (var id in new[] { "N14GammaShield", "N14DermalArmorWaster" })
            {
                foreach (var special in SProtoMan.Index<TraitPrototype>(id).Specials)
                    special.AfterEquip(mob);
            }

            var damage = new DamageSpecifier();
            damage.DamageDict["Blunt"] = 10;
            damage.DamageDict["Radiation"] = 10;
            var actual = SEntMan.System<DamageableSystem>().ChangeDamage(mob, damage);
            Assert.That(actual.DamageDict["Blunt"].Float(), Is.EqualTo(9f));
            Assert.That(actual.DamageDict.ContainsKey("Radiation"), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task SensitiveHearingRecoversAfterShoutsRegardlessOfSpawnOrder(bool applyPerkFirst)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string blind = "N14Blindness";
            const string hearing = "ReclamationSensitiveHearing";
            var profile = new HumanoidCharacterProfile();
            Assert.That(profile.WithTraitPreference(hearing, SProtoMan).TraitPreferences, Is.Empty);
            profile = profile.WithTraitPreference(blind, SProtoMan).WithTraitPreference(hearing, SProtoMan);
            Assert.That(profile.TraitPreferences, Has.Count.EqualTo(2));
            Assert.That(profile.WithoutTraitPreference(blind, SProtoMan).TraitPreferences, Is.Empty);

            var listener = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            foreach (var id in applyPerkFirst ? new[] { hearing, blind } : new[] { blind, hearing })
            {
                foreach (var special in SProtoMan.Index<TraitPrototype>(id).Specials)
                    special.AfterEquip(listener);
            }
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            var focus = SComp<BlindConcentrationComponent>(listener);
            Assert.That(focus.Action, Is.Null);
            Assert.That(focus.MaximumRadiusMultiplier, Is.EqualTo(4f));
            Assert.That(focus.Progress(now), Is.EqualTo(1f));

            SEntMan.EventBus.RaiseEvent(EventSource.Local, new LoudVoiceEvent(listener, LoudVoiceEvent.YellRange));
            Assert.That(focus.Concentrating, Is.True);
            Assert.That(focus.Progress(now), Is.Zero);
            Assert.That(focus.Progress(now + TimeSpan.FromSeconds(4)), Is.EqualTo(0.5f));
            Assert.That(focus.Progress(now + TimeSpan.FromSeconds(8)), Is.EqualTo(1f));
        });
    }

    [Test]
    public async Task AccentExclusivityAndPhysicalPerks()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var profile = new HumanoidCharacterProfile()
                .WithTraitPreference("N14CowboyAccent", SProtoMan)
                .WithTraitPreference("N14ItalianAccent", SProtoMan)
                .WithTraitPreference("ReclamationAmputatedLeftArm", SProtoMan)
                .WithTraitPreference("N14LifeGiver", SProtoMan);
            Assert.That(profile.TraitPreferences.Select(p => p.Id), Is.EquivalentTo(new[]
                { "N14CowboyAccent", "ReclamationAmputatedLeftArm", "N14LifeGiver" }));
            Assert.That(profile.GetValidTraits(profile.TraitPreferences, SProtoMan), Is.EquivalentTo(profile.TraitPreferences));

            var mob = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var thresholds = SEntMan.System<MobThresholdSystem>();
            var crit = thresholds.GetThresholdForState(mob, MobState.Critical);
            var dead = thresholds.GetThresholdForState(mob, MobState.Dead);
            foreach (var trait in profile.TraitPreferences)
            {
                foreach (var special in SProtoMan.Index(trait).Specials)
                    special.AfterEquip(mob);
            }

            Assert.That(thresholds.GetThresholdForState(mob, MobState.Critical), Is.EqualTo(crit + 5));
            Assert.That(thresholds.GetThresholdForState(mob, MobState.Dead), Is.EqualTo(dead + 10));
            Assert.That(SComp<HandsComponent>(mob).Count, Is.EqualTo(1));
            var organs = SEntMan.System<BodySystem>().EnumerateOrgans<ChildOrganComponent>(mob)
                .Select(organ => organ.Comp1.Category?.Id).ToHashSet();
            Assert.That(organs, Does.Contain("ArmRight"));
            Assert.That(organs, Does.Contain("HandRight"));
            Assert.That(organs, Does.Not.Contain("ArmLeft"));
            Assert.That(organs, Does.Not.Contain("HandLeft"));
        });
    }
}
