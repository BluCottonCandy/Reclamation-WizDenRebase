#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._Misfits.Talents;
using Content.Shared._Misfits.Talents.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.Manager;
using YamlDotNet.RepresentationModel;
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
    private void Apply(EntityUid mob, string id)
    {
        foreach (var special in SProtoMan.Index<TraitPrototype>(id).Specials)
            special.AfterEquip(mob);
    }

    [Test]
    public async Task LanguagesAccumulateAndComprehensionDoesNotGrantSpeech()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var speaker = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var other = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var languages = SEntMan.System<Content.Server.Language.LanguageSystem>();
            Assert.That(languages.GetLanguage(speaker).ID, Is.EqualTo("English"));
            Apply(speaker, "LanguageNerd");
            Apply(speaker, "LanguageSpanish");
            Apply(speaker, "N14BrotherBeep");
            Assert.That(languages.GetSpokenLanguages(speaker).Select(id => id.Id),
                Is.EquivalentTo(new[] { "English", "Spanish", "Latin", "Chinese" }));
            Assert.That(languages.CanUnderstand(speaker, "N14BrotherBeep"), Is.True);
            languages.SetLanguage(speaker, "N14BrotherBeep");
            Assert.That(languages.GetLanguage(speaker).ID, Is.EqualTo("English"));
            languages.SetLanguage(speaker, "Chinese");
            var selected = languages.GetLanguage(speaker);
            Assert.That(selected.ID, Is.EqualTo("Chinese"));
            Assert.That(languages.CanUnderstand(other, selected.ID), Is.False);
            Assert.That(languages.ObfuscateSpeech("Trade at the gate", selected), Is.Not.EqualTo("Trade at the gate"));
            Apply(speaker, "N14SignLanguage");
            languages.SetLanguage(speaker, "Sign");
            Assert.That(languages.GetLanguage(speaker).SpeechOverride.AllowRadio, Is.False);
        });
    }

    [Test]
    public async Task CompanionUsesOwnersCharismaAndCurrentPosition()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            SEntMan.EnsureComponent<Content.Shared._Misfits.Special.Components.SpecialComponent>(owner);
            var special = SEntMan.System<Content.Shared._Misfits.Special.SharedSpecialSystem>();
            var pets = SEntMan.System<Content.Server._Misfits.Pets.ReclamationCompanionSystem>();
            var threshold = special.GetTuning().CharismaNeutralFollowerMinimum;
            Assert.That(special.TrySetBase(owner, Content.Shared._Misfits.Special.SpecialStat.Charisma, threshold - 1), Is.True);
            var spawner = pets.SpawnCompanion(owner, "MisfitsPetSpawnerCatBlack");
            Assert.That(SComp<Content.Server._Misfits.Pets.MisfitsPetSpawnerOwnerComponent>(spawner).Owner, Is.EqualTo(owner));
            var pet = SSpawnAtPosition("N14MobPetCatBlack", TestMap.GridCoords);
            var coords = TestMap.GridCoords.Offset(new System.Numerics.Vector2(2, 0));
            var xform = SEntMan.System<SharedTransformSystem>();
            xform.SetCoordinates(owner, coords);
            var ev = new Content.Shared.Ghost.GhostRoleSpawnerUsedEvent(spawner, pet);
            SEntMan.EventBus.RaiseLocalEvent(pet, ref ev);
            Assert.That(xform.GetMapCoordinates(pet), Is.EqualTo(xform.GetMapCoordinates(owner)));
            Assert.That(special.TrySetBase(owner, Content.Shared._Misfits.Special.SpecialStat.Charisma, threshold), Is.True);
            var follower = pets.SpawnCompanion(owner, "MisfitsPetSpawnerCatBlack");
            Assert.That(SComp<Content.Server._Misfits.Pets.ReclamationCompanionComponent>(follower).Commander, Is.EqualTo(owner));
            Assert.That(SComp<Content.Server.NPC.HTN.HTNComponent>(follower).RootTask.Task.Id, Is.EqualTo("FollowCompound"));
            Assert.That(SEntMan.System<Content.Shared.Inventory.InventorySystem>().TryGetSlotEntity(follower, "id", out var collar), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(collar!.Value).EntityPrototype!.ID, Is.EqualTo("N14BellCollar"));
        });
    }

    [TestCase("N14MovingAsset", 1.05f)]
    [TestCase("N14SittingDuck", 0.9f)]
    public async Task MovementTraitsModifyWalkAndSprint(string trait, float factor)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var move = SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(mob);
            var walk = move.CurrentWalkSpeed;
            var sprint = move.CurrentSprintSpeed;
            Apply(mob, trait);
            Assert.That(move.CurrentWalkSpeed, Is.EqualTo(walk * factor).Within(0.001f));
            Assert.That(move.CurrentSprintSpeed, Is.EqualTo(sprint * factor).Within(0.001f));
        });
    }

    [Test]
    public async Task MedicalDogHasStorageAndChargeAndSingerHasVoice()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(owner, "N14Singer");
            Assert.That(SComp<Content.Server.Instruments.InstrumentComponent>(owner).InstrumentProgram, Is.EqualTo(52));
            Assert.That(SComp<Content.Shared.Traits.Assorted.SingerComponent>(owner).Action, Is.Not.Null);
            var dog = SSpawnAtPosition("N14MobPetDogNCRMedicK9", TestMap.GridCoords);
            Assert.That(SEntMan.HasComponent<Content.Shared.Storage.StorageComponent>(dog), Is.True);
            Assert.That(SComp<Content.Shared.Actions.ActionGrantComponent>(dog).Actions.Select(p => p.Id),
                Does.Contain("MisfitsActionMeleeCharge"));
        });
    }

    [Test]
    public async Task KillBanksOneStrikeUntilDamageLands()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var victim = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var next = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(user, "TraitFortunesFavor");
            Apply(next, "N14GammaShield");
            var fortune = SComp<TraitFortunesFavorComponent>(user);
            var damage = SEntMan.System<DamageableSystem>();
            var special = SEntMan.System<Content.Shared._Misfits.Special.SharedSpecialSystem>();
            Assert.That(special.GetLuckRollChance(user, fortune.BaseKillChance, 0f), Is.EqualTo(0.125f));
            fortune.BaseKillChance = 1f;
            var blunt = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
            var radiation = new DamageSpecifier { DamageDict = { ["Radiation"] = 10 } };
            var before = damage.GetTotalDamage(next);
            damage.ChangeWeaponDamage(victim, blunt * 100, user);
            Assert.That(fortune.BonusStrikeReady, Is.True, "The killing attack should arm the next hit.");
            damage.ChangeWeaponDamage(next, radiation, user);
            Assert.That(fortune.BonusStrikeReady, Is.True, "Fully resisted hits preserve the charge.");
            Assert.That(damage.GetTotalDamage(next), Is.EqualTo(before));
            damage.ChangeWeaponDamage(next, blunt, user);
            Assert.That(damage.GetTotalDamage(next).Float(), Is.EqualTo(before.Float() + 20));
            Assert.That(fortune.BonusStrikeReady, Is.False);
            damage.ChangeWeaponDamage(next, blunt, user);
            Assert.That(damage.GetTotalDamage(next).Float(), Is.EqualTo(before.Float() + 30));
        });
    }

    [Test]
    public async Task NerdRageTracksCurrentHealthIncludingRecovery()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var target = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(user, "TraitNerdRage");
            var damage = SEntMan.System<DamageableSystem>();
            var perks = SEntMan.System<CombatTalentSystem>();
            var thresholds = SEntMan.System<MobThresholdSystem>();
            var limit = thresholds.GetThresholdForState(user, MobState.Critical);
            var blunt = new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } };
            damage.ChangeDamage(user, blunt * (limit * 0.75f));
            Assert.That(perks.ActionSpeed(user), Is.EqualTo(1f));
            damage.ChangeDamage(user, blunt);
            Assert.That(perks.ActionSpeed(user), Is.EqualTo(1.15f));
            var hit = damage.ChangeWeaponDamage(target, blunt * 10, user);
            Assert.That(hit.DamageDict["Blunt"].Float(), Is.EqualTo(12f));
            damage.ChangeDamage(user, blunt * -1);
            Assert.That(perks.ActionSpeed(user), Is.EqualTo(1f));
            Assert.That(damage.ChangeWeaponDamage(target, blunt * 10, user).DamageDict["Blunt"].Float(), Is.EqualTo(10f));
        });
    }

    [Test]
    public async Task ScroungerFindsLooseRoundsOnlyOnSearch()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var loot = SEntMan.System<Content.Server._Misfits.Scavenging.JunkPileSearchSystem>();
            var lookup = SEntMan.System<EntityLookupSystem>();
            var coords = TestMap.GridCoords;
            int LooseRounds() => lookup.GetEntitiesInRange(coords, 1f, LookupFlags.All | LookupFlags.Approximate)
                .Count(id => SEntMan.GetComponent<MetaDataComponent>(id).EntityPrototype?.ID == "CartridgePistol");
            var before = LooseRounds();
            loot.SpawnSearchLoot(user, "MagazinePistol", coords);
            Assert.That(LooseRounds(), Is.EqualTo(before));
            Apply(user, "TraitScrounger");
            SSpawnAtPosition("MagazinePistol", coords);
            loot.SpawnSearchLoot(user, "Pen", coords);
            Assert.That(LooseRounds(), Is.EqualTo(before));
            loot.SpawnSearchLoot(user, "MagazinePistol", coords);
            Assert.That(LooseRounds(), Is.EqualTo(before + 4));
            Assert.That(SComp<Content.Shared._Misfits.Scavenging.JunkPileSearchableComponent>(
                SSpawnAtPosition("N14JunkPile1Refilling12", coords)).Contents, Is.Not.Empty);
        });
    }

    [Test]
    public async Task EachPileAllowsOneOrdinaryAndOneJunkerSearchPerRefresh()
    {
        await CreateTestMap();
        EntityUid pile = default;
        EntityUid first = default;
        EntityUid finder = default;
        var coords = TestMap.GridCoords;
        void Search(EntityUid user) => SEntMan.EventBus.RaiseLocalEvent(pile, new Content.Shared.Interaction.InteractHandEvent(user, pile));
        int Pens() => SEntMan.System<EntityLookupSystem>().GetEntitiesInRange(coords, 1, LookupFlags.All | LookupFlags.Approximate)
            .Count(id => SEntMan.GetComponent<MetaDataComponent>(id).EntityPrototype?.ID == "Pen");

        await Server.WaitAssertion(() =>
        {
            pile = SSpawnAtPosition("N14JunkPile1", coords);
            first = SSpawnAtPosition("MobHuman", coords);
            finder = SSpawnAtPosition("MobHuman", coords);
            Apply(finder, "TraitJunkerFinder");
            var junk = SComp<Content.Shared._Misfits.Scavenging.JunkPileSearchableComponent>(pile);
            junk.Contents = [new Content.Shared.Storage.EntitySpawnEntry { PrototypeId = "Pen" }];
            junk.BonusContents.Clear();
            Search(first);
            Search(finder);
        });
        await RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pens(), Is.EqualTo(1));
            Search(first);
            Search(finder);
        });
        await RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Pens(), Is.EqualTo(2));
            Search(finder);
        });
        await RunTicksSync(30);
        await Server.WaitAssertion(() => Assert.That(Pens(), Is.EqualTo(2)));
    }

    [Test]
    public async Task ValidateImportedTraitData()
    {
        var errors = new List<string>();
        await Server.WaitAssertion(() =>
        {
            var resources = Server.ResolveDependency<IResourceManager>();
            var serializer = Server.ResolveDependency<ISerializationManager>();
            foreach (var file in resources.ContentFindFiles(new ResPath("/Prototypes/_Reclamation/Traits")))
            {
                if (file.Extension != "yml")
                    continue;
                using var reader = resources.ContentFileReadText(file);
                var yaml = new YamlStream();
                yaml.Load(reader);
                foreach (var node in ((YamlSequenceNode) yaml.Documents.Single().RootNode).Children.Cast<YamlMappingNode>())
                {
                    var id = node["id"].ToString();
                    if (!SProtoMan.TryGetKindType(node["type"].ToString(), out var type) ||
                        !SProtoMan.TryGetMapping(type, id, out var inherited))
                    {
                        errors.Add($"{id}: prototype was not loaded");
                        continue;
                    }
                    if (node.Children.TryGetValue("abstract", out var abstractValue) && abstractValue.ToString() == "true")
                        continue;
                    // The prototype loader consumes the discriminator before deserializing fields.
                    var fields = inherited.Copy();
                    fields.Remove("type");
                    errors.AddRange(serializer.ValidateNode(type, fields).GetErrors().Select(e => $"{id}: {e.ErrorReason}"));
                }
            }
        });
        if (errors.Count != 0)
            TestContext.Progress.WriteLine(string.Join("\n", errors));
        Assert.That(errors, Is.Empty, string.Join("\n", errors));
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
