#nullable enable
using System.Collections.Generic;
using Content.Client.UserInterface.ControlExtensions;
using System.Linq;
using Content.Shared._Misfits.Talents;
using Content.Shared._Misfits.Talents.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using YamlDotNet.RepresentationModel;
using Content.IntegrationTests.Fixtures;
using Content.Shared._ReclamationProject.Blindness;
using Content.Shared.Body;
using Content.Shared._Shitmed.Targeting;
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
    private static readonly string N14BalloonPilotPerkId = "N14BalloonPilotPerk";
    private static readonly string ParacusiaId = "Paracusia";
    private static readonly Robust.Shared.Prototypes.ProtoId<Content.Shared.NPC.Prototypes.NpcFactionPrototype> SimpleHostileId = "SimpleHostile";
    private static readonly Robust.Shared.Prototypes.ProtoId<TraitPrototype> N14RidingPerkId = "N14RidingPerk";

    [Robust.UnitTesting.Pool.TestPrototypes]
    private const string ShortMemoryBrahmin = """
        - type: entity
          id: TestReclamationBrahminShortMemory
          parent: N14MobBrahmin
          components:
          - type: NPCRetaliation
            attackMemoryLength: 1
        """;

    private void Apply(EntityUid mob, string id)
    {
        foreach (var special in SProtoMan.Index<TraitPrototype>(id).Specials)
            special.AfterEquip(mob);
    }

    [Test]
    public async Task OpeningCaravanShowsItsCatalogAndContractBoard()
    {
        await CreateTestMap();
        var session = ServerSession!;
        var original = session.AttachedEntity;
        EntityUid store = default, shopper = default;
        var key = Content.Shared._NC.Trade.NcStoreUiKey.Key;
        try
        {
            await Server.WaitPost(() =>
            {
                store = SSpawnAtPosition("TrademachineWasterCity", TestMap.GridCoords);
                SEntMan.RemoveComponent<Content.Shared.Access.Components.AccessReaderComponent>(store);
                shopper = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                Server.PlayerMan.SetAttachedEntity(session, shopper);
            });
            var second = Server.ResolveDependency<IGameTiming>().TickRate;
            await RunTicksSync(second);
            await Server.WaitPost(() => SEntMan.System<Robust.Server.GameObjects.UserInterfaceSystem>().OpenUi(store, key, shopper));
            await RunTicksSync(second * 2);
            await Client.WaitAssertion(() =>
            {
                var window = Client.ResolveDependency<Robust.Client.UserInterface.IUserInterfaceManager>()
                    .WindowRoot.GetControlOfType<Content.Client._NC.Trade.NcStoreMenu>().Single();
                Assert.That(window.Visible, Is.True);
                foreach (var listings in window.GetControlOfType<Content.Client._NC.Trade.Controls.NcStoreListingsView>())
                    listings.SetSearch("ore");
                Assert.That(window.GetControlOfType<Content.Client._NC.Trade.Controls.NcStoreListingControl>(), Is.Not.Empty);
                Assert.That(window.GetControlOfType<Content.Client._NC.Trade.Controls.NcContractCard>(), Is.Not.Empty);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                SEntMan.System<Robust.Server.GameObjects.UserInterfaceSystem>().CloseUi(store, key, shopper);
                Server.PlayerMan.SetAttachedEntity(session, original);
            });
        }
    }

    [Test]
    public async Task OnlyFirstShopperCanClaimTheSharedDelivery()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var store = SSpawnAtPosition("TrademachineWasterCity", TestMap.GridCoords);
            var board = SComp<Content.Shared._NC.Trade.NcStoreComponent>(store);
            SEntMan.RemoveComponent<Content.Shared.Access.Components.AccessReaderComponent>(store);
            var ui = SEntMan.System<Robust.Server.GameObjects.UserInterfaceSystem>();
            var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            var inventory = SEntMan.System<Content.Server._NC.Trade.NcStoreInventorySystem>();
            var key = Content.Shared._NC.Trade.NcStoreUiKey.Key;
            var first = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var second = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var firstTool = SSpawnAtPosition("Crowbar", TestMap.GridCoords);
            var secondTool = SSpawnAtPosition("Crowbar", TestMap.GridCoords);
            Assert.That(hands.TryPickupAnyHand(first, firstTool) && hands.TryPickupAnyHand(second, secondTool), Is.True);
            ui.OpenUi(store, key, first);
            ui.OpenUi(store, key, second);
            Assert.That(board.Contracts, Is.Not.Empty);

            Content.Shared._NC.Trade.ContractServerData Delivery() => new()
            {
                Id = "TestSharedCaravanDelivery",
                Difficulty = "Road Kill",
                TargetItem = "Crowbar",
                Required = 1,
                Targets = { new() { TargetItem = "Crowbar", Required = 1 } },
                Rewards = { new(Content.Shared._NC.Trade.StoreRewardType.Currency, "Caps", 20) },
            };
            var offer = Delivery();
            board.Contracts[offer.Id] = offer;
            void Claim(EntityUid actor) => SEntMan.EventBus.RaiseLocalEvent(store,
                new Content.Shared._NC.Trade.ClaimContractBoundMessage(offer.OfferId) { Actor = actor, UiKey = key });
            Claim(first);
            Assert.That(board.Contracts.ContainsKey(offer.Id), Is.False);
            Assert.That(SEntMan.EntityExists(firstTool), Is.False);
            Assert.That(inventory.BuildInventorySnapshot(first).StackTypeCounts.GetValueOrDefault("Caps"), Is.GreaterThan(0));

            // Even a new posting of the same template must reject the second customer's old offer.
            var replacement = Delivery();
            board.Contracts[replacement.Id] = replacement;
            Claim(second);
            Assert.That(board.Contracts[replacement.Id], Is.SameAs(replacement));
            Assert.That(hands.IsHolding(second, secondTool), Is.True);
            Assert.That(inventory.BuildInventorySnapshot(second).StackTypeCounts.GetValueOrDefault("Caps"), Is.Zero);
            ui.CloseUi(store, key, first);
            ui.CloseUi(store, key, second);
        });
    }

    [Test]
    public async Task CaravanChargesEachShopperTheirQuoteAndSharesStock()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var store = SSpawnAtPosition("TrademachineWasterCity", TestMap.GridCoords);
            var educated = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var other = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var economy = SEntMan.System<Content.Server._NC.Trade.NcStoreLogicSystem>();
            var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            var stacks = SEntMan.System<Content.Shared.Stacks.SharedStackSystem>();
            var ui = SEntMan.System<Robust.Server.GameObjects.UserInterfaceSystem>();
            var inventory = SEntMan.System<Content.Server._NC.Trade.NcStoreInventorySystem>();
            var storeComp = SComp<Content.Shared._NC.Trade.NcStoreComponent>(store);
            var key = Content.Shared._NC.Trade.NcStoreUiKey.Key;
            Assert.That(SEntMan.System<Content.Server._NC.Trade.NcStoreSystem>().CanUseStore(store, storeComp, other), Is.False);
            SEntMan.RemoveComponent<Content.Shared.Access.Components.AccessReaderComponent>(store);
            SEntMan.EnsureComponent<Content.Shared._Misfits.Special.Components.SpecialComponent>(educated);
            SEntMan.EnsureComponent<Content.Shared._Misfits.Special.Components.SpecialComponent>(other);
            Apply(educated, "TraitEducated");

            var firstPrice = economy.ApplyCharismaBuyPrice(educated, 50);
            var secondPrice = economy.ApplyCharismaBuyPrice(other, 50);
            Assert.That(firstPrice, Is.LessThan(secondPrice));
            Assert.That(economy.ApplyCharismaSellReward(educated, 100), Is.GreaterThan(economy.ApplyCharismaSellReward(other, 100)));
            void GiveCaps(EntityUid user, int count)
            {
                var caps = SSpawnAtPosition("N14CurrencyCap100", TestMap.GridCoords);
                stacks.SetCount(caps, count);
                Assert.That(hands.TryPickupAnyHand(user, caps), Is.True);
            }
            int Balance(EntityUid user)
            {
                inventory.InvalidateInventoryCache(user);
                return inventory.BuildInventorySnapshot(user).StackTypeCounts.GetValueOrDefault("Caps");
            }
            GiveCaps(educated, firstPrice);
            GiveCaps(other, secondPrice);
            ui.OpenUi(store, key, educated);
            ui.OpenUi(store, key, other);
            Assert.That(ui.IsUiOpen(store, key, educated) && ui.IsUiOpen(store, key, other), Is.True);
            var row = storeComp.Listings.Single(l => l.Mode == Content.Shared._NC.Trade.StoreMode.Buy && l.ProductEntity == "OreBag");
            row.RemainingCount = 1;
            void Buy(EntityUid user) => SEntMan.EventBus.RaiseLocalEvent(store,
                new Content.Shared._NC.Trade.StoreBuyListingBoundUiMessage(row.Id, 1) { Actor = user, UiKey = key });
            Buy(educated);
            Assert.That(row.RemainingCount, Is.Zero);
            Assert.That(Balance(educated), Is.Zero);
            Assert.That(Balance(other), Is.EqualTo(secondPrice));
            Buy(other);
            Assert.That(Balance(other), Is.EqualTo(secondPrice));
            ui.CloseUi(store, key, educated);
            Assert.That(ui.IsUiOpen(store, key, other), Is.True);
            row.RemainingCount = 1;
            Buy(educated);
            Assert.That(row.RemainingCount, Is.EqualTo(1));
            Buy(other);
            Assert.That(row.RemainingCount, Is.Zero);
            Assert.That(Balance(other), Is.Zero);
            ui.CloseUi(store, key, other);
        });
    }

    [Test]
    public async Task MentalParacusiaRemembersOnlyDeliveredSpeech()
    {
        await CreateTestMap();
        var session = ServerSession!;
        var original = session.AttachedEntity;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var listener = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                var speaker = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                var distant = SSpawnAtPosition("MobHuman", TestMap.GridCoords.Offset(new System.Numerics.Vector2(80, 0)));
                Server.PlayerMan.SetAttachedEntity(session, listener);
                Apply(listener, "TraitParacusia");
                var trait = SComp<Content.Shared._Misfits.Hallucinations.MisfitsParacusiaComponent>(listener);
                var chat = SEntMan.System<Content.Server.Chat.Systems.ChatSystem>();
                void Say(EntityUid source, string line, bool hidden = false) =>
                    chat.TrySendInGameICMessage(source, line, Content.Shared.Chat.InGameICChatType.Speak, hidden, hideLog: true, nameOverride: "A stranger");
                Say(speaker, "First local line.");
                Assert.That(trait.Heard.Single().Speaker, Is.EqualTo("A stranger"));
                Assert.That(trait.Heard.Single().Words, Is.EqualTo("First local line."));
                Say(distant, "Out of range.");
                Say(speaker, "Hidden local line.", true);
                Assert.That(trait.Heard.Count, Is.EqualTo(1));
                Apply(speaker, "LanguageSpanish");
                SEntMan.System<Content.Server.Language.LanguageSystem>().SetLanguage(speaker, "Spanish");
                Say(speaker, "Untranslated secret.");
                Assert.That(trait.Heard.Count, Is.EqualTo(2));
                Assert.That(trait.Heard.Last().Words, Is.Not.EqualTo("Untranslated secret."));
                Assert.That(trait.Heard.Last().Words, Is.Not.Empty);
                for (var i = 0; i < 51; i++)
                    Say(speaker, "Next line.");
                Assert.That(trait.Heard.Count, Is.EqualTo(50));
                Assert.That(trait.Heard.Any(line => line.Words == "First local line."), Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, original));
        }
    }

    [TestCase(0, 1)]
    [TestCase(9.99, 1)]
    [TestCase(10, 2)]
    [TestCase(30, 3)]
    [TestCase(60, 4)]
    public void MentalParacusiaProgressesAtReclamationsTierTimes(double minutes, int tier)
    {
        Assert.That(Content.Server._Misfits.Hallucinations.MentalParacusiaSystem.TierAt(TimeSpan.FromMinutes(minutes)), Is.EqualTo(tier));
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task ExistingPilotTrainingCostsTenOnce(bool balloon, bool vertibird)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var old = new HumanoidCharacterProfile();
            var picks = new HashSet<ProtoId<TraitPrototype>>();
            if (balloon)
                picks.Add("N14BalloonPilotPerk");
            if (vertibird)
                picks.Add("N14VertibirdPilotPerk");
            var profile = new HumanoidCharacterProfile(old.Name, old.FlavorText, old.Species, old.Age, old.Sex,
                old.Voice, old.Gender, old.Appearance, old.SpawnPriority, new(), old.PreferenceUnavailable,
                new(), picks, new());
            var selected = profile.TraitPreferences.Single();
            Assert.That(selected.Id, Is.EqualTo("N14VertibirdPilotPerk"));
            Assert.That(SProtoMan.Index(selected).Cost, Is.EqualTo(10));
            Assert.That(SProtoMan.HasIndex<TraitPrototype>(N14BalloonPilotPerkId), Is.False);
            var pilot = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(pilot, selected.Id);
            Assert.That(SEntMan.HasComponent<Content.Shared._Misfits.Vehicles.Vertibird.VertibirdPilotPerkComponent>(pilot), Is.True);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExistingParacusiaPickLoadsOnceWithReclamationSettings(bool alsoSelectedNew)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var old = new HumanoidCharacterProfile();
            var picks = new HashSet<ProtoId<TraitPrototype>> { "Paracusia" };
            if (alsoSelectedNew)
                picks.Add("TraitParacusiaAuditory");
            var loaded = new HumanoidCharacterProfile(old.Name, old.FlavorText, old.Species, old.Age, old.Sex,
                old.Voice, old.Gender, old.Appearance, old.SpawnPriority, new(), old.PreferenceUnavailable,
                new(), picks, new());
            var selected = loaded.TraitPreferences.Single();
            Assert.That(selected.Id, Is.EqualTo("TraitParacusiaAuditory"));
            Assert.That(SProtoMan.HasIndex<TraitPrototype>(ParacusiaId), Is.False);
            Assert.That(SProtoMan.Index(selected).Cost, Is.EqualTo(-2));
            var mob = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(mob, selected.Id);
            var sounds = SComp<Content.Shared.Traits.Assorted.ParacusiaComponent>(mob);
            Assert.That(sounds.MinTimeBetweenIncidents, Is.EqualTo(30));
            Assert.That(sounds.MaxTimeBetweenIncidents, Is.EqualTo(60));
        });
    }

    [Test]
    public async Task BloodyMessOptInAppliesOnlyToItsWearer()
    {
        await CreateTestMap();
        EntityUid ordinary = default, bloody = default;
        await Server.WaitAssertion(() =>
        {
            ordinary = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            bloody = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            Apply(bloody, "MisfitsBloodyMess");
            var damage = SEntMan.System<DamageableSystem>();
            void Hit(EntityUid mob, int amount) => damage.ChangeDamage(mob,
                new DamageSpecifier { DamageDict = { ["Blunt"] = amount } }, ignoreResistances: true);
            Hit(ordinary, 410);
            Hit(bloody, 199);
            Assert.That(SEntMan.IsQueuedForDeletion(bloody), Is.False);
            Hit(bloody, 1);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ordinary), Is.True);
            Assert.That(SEntMan.System<MobStateSystem>().IsDead(ordinary), Is.True);
            Assert.That(SEntMan.EntityExists(bloody), Is.False);
        });
    }

    [TestCase(null, 100, true)]
    [TestCase(null, 190, false)]
    [TestCase("MisfitsBloodyMess", 91, true)]
    [TestCase("MisfitsBloodyMess", 100, false)]
    [TestCase("MisfitsAdamantiumSkeleton", 300, true)]
    public async Task LimbSeveranceRespectsCharacterTrait(string? trait, int blunt, bool remains)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            if (trait != null)
                Apply(patient, trait);
            var aim = SEntMan.System<AimedHitSystem>();
            Assert.That(aim.TryFindLimb(patient, TargetBodyPart.LeftArm, out var arm), Is.True);
            SEntMan.System<DamageableSystem>().DamageLimb(arm, new DamageSpecifier { DamageDict = { ["Blunt"] = blunt } });
            Assert.That(aim.TryFindLimb(patient, TargetBodyPart.LeftArm, out _), Is.EqualTo(remains));
            Assert.That(aim.TryFindLimb(patient, TargetBodyPart.LeftHand, out _), Is.EqualTo(remains));
        });
    }

    [Test]
    public async Task AssessHealthAndHandheldScanOpenTheSamePatientWindow()
    {
        await CreateTestMap();
        var session = ServerSession!;
        var original = session.AttachedEntity;
        EntityUid medic = default, patient = default, scanner = default;
        NetEntity patientNet = default, medicNet = default;
        var second = Server.ResolveDependency<IGameTiming>().TickRate;
        Content.Shared.Verbs.Verb? Assessment() => SEntMan.System<Content.Shared.Verbs.SharedVerbSystem>()
            .GetLocalVerbs(patient, medic, typeof(Content.Shared.Verbs.Verb)).SingleOrDefault(v => v.Text == "Assess Health");
        Task CheckWindow(NetEntity? target) => Client.WaitAssertion(() =>
            Assert.That(CEntMan.System<Content.Client._ReclamationProject.Medical.BioMonitor.BioMonitorUiSystem>().ViewedPatient, Is.EqualTo(target)));
        try
        {
            await Server.WaitAssertion(() =>
            {
                medic = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                patientNet = SEntMan.GetNetEntity(patient);
                medicNet = SEntMan.GetNetEntity(medic);
                Server.PlayerMan.SetAttachedEntity(session, medic);
                Assert.That(Assessment(), Is.Null);
                Apply(medic, "ReclamationFieldMedic");
                var verb = Assessment();
                Assert.That(verb, Is.Not.Null);
                verb!.Act!.Invoke();
            });
            await RunTicksSync(second);
            await CheckWindow(patientNet);
            await Server.WaitAssertion(() =>
            {
                SEntMan.RemoveComponent<Content.Shared._ReclamationProject.Medical.BioMonitor.SelfMedicComponent>(medic);
            });
            await RunTicksSync(2 * second);
            await CheckWindow(null);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Assessment(), Is.Null);
                scanner = SSpawnAtPosition("N14HandheldHealthAnalyzer", TestMap.GridCoords);
                var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
                Assert.That(hands.TryPickupAnyHand(medic, scanner), Is.True);
                SEntMan.EventBus.RaiseLocalEvent(scanner, new Content.Shared.Interaction.Events.UseInHandEvent(medic));
            });
            await RunTicksSync(second);
            await CheckWindow(medicNet);
            await Server.WaitAssertion(() =>
            {
                var scan = new Content.Shared.Interaction.AfterInteractEvent(medic, scanner, patient, TestMap.GridCoords, true);
                SEntMan.EventBus.RaiseLocalEvent(scanner, scan);
            });
            await RunTicksSync(2 * second);
            await CheckWindow(patientNet);
            await Server.WaitAssertion(() =>
            {
                var backup = SSpawnAtPosition("HandheldHealthAnalyzer", TestMap.GridCoords);
                var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
                Assert.That(hands.TryPickupAnyHand(medic, backup), Is.True);
                Assert.That(hands.TryDrop(medic, scanner), Is.True);
            });
            await RunTicksSync(2 * second);
            await CheckWindow(null);
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, original));
        }
    }

    [TestCase(TargetBodyPart.Head, 5f)]
    [TestCase(TargetBodyPart.Torso, 10f)]
    [TestCase(TargetBodyPart.LeftArm, 7f)]
    [TestCase(TargetBodyPart.RightFoot, 7f)]
    public async Task AimedHitsAppearOnTheSelectedLimb(TargetBodyPart part, float expected)
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var attacker = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var aim = SEntMan.System<AimedHitSystem>();
            aim.SelectPart(attacker, part);
            aim.SelectPart(attacker, TargetBodyPart.All);
            Assert.That(SComp<TargetingComponent>(attacker).Target, Is.EqualTo(part));
            var damage = SEntMan.System<DamageableSystem>();
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } };
            var dealt = damage.ChangeWeaponDamage(patient, hit, attacker);
            Assert.That(dealt.GetTotal().Float(), Is.EqualTo(expected).Within(0.01f));
            var monitor = SEntMan.System<Content.Server._ReclamationProject.Medical.BioMonitor.BioMonitorSystem>();
            var state = monitor.BuildState(attacker, patient, Content.Shared._ReclamationProject.Medical.BioMonitor.BioMonitorSource.Scanner);
            Assert.That(state.TotalDamage, Is.EqualTo(expected).Within(0.01f));
            var hurt = state.Parts.Single(p => p.Damage.Count > 0);
            Assert.That(hurt.Part, Is.EqualTo((ushort) part));
            Assert.That(hurt.Health, Is.EqualTo(100f * (1f - expected * 0.8f / 90f)).Within(0.1f));
            Assert.That(hurt.Damage["Blunt"], Is.EqualTo(expected * 0.8f).Within(0.05f));
        });
    }

    [Test]
    public async Task MonitorListsActualLimbsAndDeepFragments()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var medic = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var fragment = SSpawnAtPosition("ReclamationBulletFragmentRifle", TestMap.GridCoords);
            var system = SEntMan.System<Content.Server._ReclamationProject.Medical.BioMonitor.BioMonitorSystem>();
            var source = Content.Shared._ReclamationProject.Medical.BioMonitor.BioMonitorSource.Scanner;
            var part = Content.Shared._Shitmed.Targeting.TargetBodyPart.LeftFoot;
            Assert.That(system.EmbedFragment(fragment, patient, part), Is.True);
            var state = system.BuildState(medic, patient, source);
            Assert.That(state.Parts.Count(p => !p.Missing && p.Health == 100), Is.EqualTo(10));
            var foot = state.Parts.Single(p => p.Part == (ushort) part);
            Assert.That(foot.Embedded.Single().NeedsTool, Is.True);
            var hemostat = SSpawnAtPosition("Hemostat", TestMap.GridCoords);
            Assert.That(SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(medic, hemostat), Is.True);
            Assert.That(system.BuildState(medic, patient, source).Parts.Single(p => p.Part == (ushort) part).Embedded.Single().NeedsTool, Is.False);
            system.RemoveFragment((fragment, SComp<Content.Shared._ReclamationProject.Medical.BioMonitor.BulletFragmentComponent>(fragment)), medic);
            Assert.That(system.HasStuckFragments(patient), Is.False);
            Assert.That(SEntMan.HasComponent<Content.Shared._ReclamationProject.Medical.BioMonitor.LodgedBulletFragmentComponent>(fragment), Is.False);
            Assert.That(system.BuildState(medic, patient, source).Parts.SelectMany(p => p.Embedded), Is.Empty);
        });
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
    public async Task WastelandFoodAndPainReliefContainTheirIntendedDoses()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var solutions = SEntMan.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
            var powder = SSpawnAtPosition("ReclamationSoothingPowder", TestMap.GridCoords);
            Assert.That(solutions.TryGetSolution(powder, "food", out _, out var medicine), Is.True);
            Assert.That(medicine!.GetTotalPrototypeQuantity("ReclamationSoothingPowder").Float(), Is.EqualTo(10));
            var meat = SSpawnAtPosition("N14FoodMeatPigrat", TestMap.GridCoords);
            Assert.That(solutions.TryGetSolution(meat, "food", out _, out var food), Is.True);
            Assert.That(food!.GetTotalPrototypeQuantity("N14UncookedAnimalProteinsRad").Float(), Is.EqualTo(9));
            foreach (var id in new[] { "N14MobPetRoach", "N14MobPetPigrat", "N14MobPetRadChicken" })
            {
                var animal = SSpawnAtPosition(id, TestMap.GridCoords);
                Assert.That(SEntMan.HasComponent<Content.Server._Misfits.Pets.ReclamationCompanionComponent>(animal), Is.True, id);
            }
        });
    }

    [Test]
    public async Task ProximityAiWakesAtThirtyTilesAndSleepsOutsideUnlessPursuing()
    {
        await CreateTestMap();
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        EntityUid mob = default;
        EntityUid player = default;
        var ticks = Server.ResolveDependency<IGameTiming>().TickRate * 6;
        void MovePlayer(float distance)
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            var mobPosition = transform.GetMapCoordinates(mob);
            transform.SetMapCoordinates(player, mobPosition.Offset(new System.Numerics.Vector2(distance, 0)));
        }
        try
        {
            await Server.WaitAssertion(() =>
            {
                mob = SSpawnAtPosition("TestReclamationBrahminShortMemory", TestMap.GridCoords);
                SComp<Content.Server.NPC.HTN.HTNComponent>(mob).Enabled = false;
                player = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                MovePlayer(31);
                Server.PlayerMan.SetAttachedEntity(session, player);
                Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.False);
            });
            await RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.False);
                MovePlayer(30);
            });
            await RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.True);
                MovePlayer(31);
            });
            await RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.False);
                var factions = SEntMan.System<Content.Shared.NPC.Systems.NpcFactionSystem>();
                factions.ClearFactions(player);
                factions.AddFaction(player, SimpleHostileId);
                Assert.That(SEntMan.System<Content.Server.NPC.Systems.NPCRetaliationSystem>()
                    .TryRetaliate((mob, SComp<Content.Server.NPC.Components.NPCRetaliationComponent>(mob)), player), Is.True);
            });
            await RunTicksSync(ticks);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.True);
                Assert.That(SComp<Content.Server.NPC.Components.NPCRetaliationComponent>(mob).AttackMemories, Is.Empty);
                Assert.That(SEntMan.System<Content.Server._Misfits.NPC.ProximityNPCSystem>().TryGetPursuitTarget(mob, out var attacker), Is.True);
                Assert.That(attacker, Is.EqualTo(player));
                MovePlayer(65);
            });
            await RunTicksSync(ticks);
            await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<Content.Shared.NPC.ActiveNPCComponent>(mob), Is.False));
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(session, previous));
        }
    }

    [Test]
    public async Task PainChecksOnlyConnectedCharactersAndTemporaryStatsExpireSeparately()
    {
        await CreateTestMap();
        var sleepers = new List<EntityUid>();
        var player = ServerSession!;
        var original = player.AttachedEntity;
        EntityUid character = default;
        var strength = Content.Shared._Misfits.Special.SpecialStat.Strength;
        var stats = SEntMan.System<Content.Shared._Misfits.Special.SharedSpecialSystem>();
        var baseline = 0;
        try
        {
            await Server.WaitAssertion(() =>
            {
                for (var i = 0; i < 24; i++)
                {
                    var uid = SEntMan.SpawnEntity(null, TestMap.GridCoords);
                    var pain = SEntMan.EnsureComponent<Content.Shared._Misfits.ChronicPain.Components.ChronicPainComponent>(uid);
                    pain.NextUpdateTime = TimeSpan.Zero;
                    sleepers.Add(uid);
                }
                character = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
                Server.PlayerMan.SetAttachedEntity(player, character);
                var active = SEntMan.EnsureComponent<Content.Shared._Misfits.ChronicPain.Components.ChronicPainComponent>(character);
                active.NextUpdateTime = TimeSpan.Zero;
                SEntMan.EnsureComponent<Content.Shared._Misfits.Special.Components.SpecialComponent>(character);
                baseline = stats.GetEffective(character, strength);
                Assert.That(stats.TryModifyTemporary(character, strength, 1, TimeSpan.FromSeconds(10)), Is.True);
                Assert.That(stats.TryModifyTemporary(character, strength, 1, TimeSpan.FromSeconds(1)), Is.True);
                Assert.That(stats.TryModifyTemporary(character, strength, 1, source: "permanent"), Is.True);
            });
            var ticks = Server.ResolveDependency<IGameTiming>().TickRate;
            await RunTicksSync(ticks * 6);
            await Server.WaitAssertion(() =>
            {
                Assert.That(stats.GetEffective(character, strength), Is.EqualTo(baseline + 2));
                Assert.That(SComp<Content.Shared._Misfits.ChronicPain.Components.ChronicPainComponent>(character).NextUpdateTime, Is.GreaterThan(TimeSpan.Zero));
                foreach (var uid in sleepers)
                    Assert.That(SComp<Content.Shared._Misfits.ChronicPain.Components.ChronicPainComponent>(uid).NextUpdateTime, Is.EqualTo(TimeSpan.Zero));
            });
            await RunTicksSync(ticks * 5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(stats.GetEffective(character, strength), Is.EqualTo(baseline + 1));
                stats.ClearTemporaryModifiers(character, "permanent");
                Assert.That(stats.GetEffective(character, strength), Is.EqualTo(baseline));
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(player, original));
        }
    }

    [Test]
    public async Task FiremanCarryRemovesTheMobSlowdownAndFreesBothHandsOnDrop()
    {
        await CreateTestMap();
        EntityUid user = default;
        EntityUid passenger = default;
        float speed = 0;
        var carry = SEntMan.System<Content.Server.Carrying.CarryingSystem>();
        var hands = SEntMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
        var stats = SEntMan.System<Content.Shared._Misfits.Special.SharedSpecialSystem>();
        var pull = SEntMan.System<Content.Shared.Movement.Pulling.Systems.PullingSystem>();
        await Server.WaitAssertion(() =>
        {
            user = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            passenger = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            speed = SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(user).CurrentSprintSpeed;
            Assert.That(carry.TryStartCarry(user, passenger), Is.True);
            Assert.That(carry.TryStartCarry(user, passenger), Is.False);
        });
        await RunTicksSync(Server.ResolveDependency<IGameTiming>().TickRate * 4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<Content.Server.Carrying.CarryingComponent>(user).Carried, Is.EqualTo(passenger));
            Assert.That(SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(user).CurrentSprintSpeed, Is.LessThan(speed));
            carry.DropCarried(user, passenger);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<Content.Shared._Misfits.Special.Components.SpecialComponent>(user);
            Assert.That(stats.TrySetBase(user, Content.Shared._Misfits.Special.SpecialStat.Strength, 3), Is.True);
            Assert.That(pull.TryStartPull(user, passenger), Is.True);
            var movement = SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(user);
            Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(speed * 0.95f * stats.GetCarryPullSpeedMultiplier(user)).Within(0.001f));
            pull.TryStopPull(passenger, SComp<Content.Shared.Movement.Pulling.Components.PullableComponent>(passenger), user);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Apply(user, "FiremanCarry");
            Assert.That(carry.TryCarry(user, passenger), Is.True);
            Assert.That(SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(user).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.001f));
            Assert.That(hands.GetEmptyHandCount(user), Is.Zero);
            Assert.That(hands.TryDrop(user), Is.True);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<Content.Server.Carrying.BeingCarriedComponent>(passenger), Is.False);
            Assert.That(hands.GetEmptyHandCount(user), Is.EqualTo(2));
            Assert.That(pull.TryStartPull(user, passenger), Is.True);
            Assert.That(SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(user).CurrentSprintSpeed, Is.EqualTo(speed).Within(0.001f));
        });
    }

    [Test]
    public async Task BrahminRidingRequiresTrainingAndRestoresMovementOnDismount()
    {
        await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var rider = SSpawnAtPosition("MobHuman", TestMap.GridCoords);
            var mount = SSpawnAtPosition("N14MobPetBrahmin", TestMap.GridCoords);
            var buckles = SEntMan.System<Content.Shared.Buckle.SharedBuckleSystem>();
            var movement = SComp<Content.Shared.Movement.Components.MovementSpeedModifierComponent>(mount);
            var speed = movement.CurrentSprintSpeed;
            Assert.That(buckles.TryBuckle(rider, rider, mount, popup: false), Is.False);
            foreach (var special in SProtoMan.Index<TraitPrototype>(N14RidingPerkId).Specials)
                special.AfterEquip(rider);
            Assert.That(buckles.TryBuckle(rider, rider, mount, popup: false), Is.True);
            Assert.That(SComp<Content.Shared.Movement.Components.RelayInputMoverComponent>(rider).RelayEntity, Is.EqualTo(mount));
            Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(speed * 1.5f).Within(0.001f));
            var player = ServerSession!;
            var original = player.AttachedEntity;
            try
            {
                Server.PlayerMan.SetAttachedEntity(player, mount);
                Assert.That(SEntMan.HasComponent<Content.Shared.Movement.Components.RelayInputMoverComponent>(rider), Is.False);
                Assert.That(SComp<Content.Shared._NC.Mountable.Components.MountableComponent>(mount).Rider, Is.EqualTo(rider));
            }
            finally
            {
                Server.PlayerMan.SetAttachedEntity(player, original);
            }
            Assert.That(SComp<Content.Shared.Movement.Components.RelayInputMoverComponent>(rider).RelayEntity, Is.EqualTo(mount));
            buckles.Unbuckle(rider, null);
            Assert.That(SEntMan.HasComponent<Content.Shared.Movement.Components.RelayInputMoverComponent>(rider), Is.False);
            Assert.That(movement.CurrentSprintSpeed, Is.EqualTo(speed).Within(0.001f));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ValidateImportedTraitData(bool client)
    {
        var errors = new List<string>();
        var clientFields = new List<(string Id, string Component, string Key, string Error)>();
        void Validate(IResourceManager resources, ISerializationManager serializer, IPrototypeManager prototypes)
        {
            foreach (var file in resources.ContentFindFiles(new ResPath("/Prototypes/_Reclamation/Traits"))
                         .Concat(resources.ContentFindFiles(new ResPath("/Prototypes/_Reclamation/Medieval")))
                         .Concat(resources.ContentFindFiles(new ResPath("/Prototypes/_Reclamation/Trade")))
                         .Concat(resources.ContentFindFiles(new ResPath("/Prototypes/_Misfits/Trade"))))
            {
                if (file.Extension != "yml")
                    continue;
                using var reader = resources.ContentFileReadText(file);
                var yaml = new YamlStream();
                yaml.Load(reader);
                foreach (var node in ((YamlSequenceNode) yaml.Documents.Single().RootNode).Children.Cast<YamlMappingNode>())
                {
                    var id = node["id"].ToString();
                    var kind = node["type"].ToString();
                    if (prototypes.IsIgnored(kind))
                        continue;
                    if (!prototypes.TryGetKindType(kind, out var type) ||
                        !prototypes.TryGetMapping(type, id, out var inherited))
                    {
                        errors.Add($"{id}: prototype was not loaded");
                        continue;
                    }
                    if (node.Children.TryGetValue("abstract", out var abstractValue) && abstractValue.ToString() == "true")
                        continue;
                    // The prototype loader consumes the discriminator before deserializing fields.
                    var fields = inherited.Copy();
                    fields.Remove("type");
                    // The client loads only its own fields. Validate its actual view while the server checks the raw source mapping.
                    var data = client ? serializer.WriteValue(type, prototypes.Index(type, id)) : fields;
                    foreach (var error in serializer.ValidateNode(type, data).GetErrors())
                    {
                        if (!client && type == typeof(EntityPrototype) && error is FieldNotFoundErrorNode missing &&
                            typeof(IComponent).IsAssignableFrom(missing.FieldType) && missing.Node is ValueDataNode key)
                        {
                            var component = Server.ResolveDependency<IComponentFactory>().GetComponentName(missing.FieldType);
                            clientFields.Add((id, component, key.Value, error.ErrorReason));
                        }
                        else
                            errors.Add($"{id}: {error.ErrorReason}");
                    }
                }
            }
        }

        if (client)
            await Client.WaitAssertion(() => Validate(Client.ResolveDependency<IResourceManager>(), Client.ResolveDependency<ISerializationManager>(), CProtoMan));
        else
            await Server.WaitAssertion(() => Validate(Server.ResolveDependency<IResourceManager>(), Server.ResolveDependency<ISerializationManager>(), SProtoMan));
        // Some components declare additional fields on the client, such as low-battery light animations.
        // Accept those keys only if the client actually deserialized them on the same prototype.
        if (clientFields.Count != 0)
        {
            await Client.WaitAssertion(() =>
            {
                var serializer = Client.ResolveDependency<ISerializationManager>();
                foreach (var field in clientFields)
                {
                    if (CProtoMan.TryIndex<EntityPrototype>(field.Id, out var proto) &&
                        proto.Components.TryGetValue(field.Component, out var entry) &&
                        serializer.WriteValue(entry.Component.GetType(), entry.Component, alwaysWrite: true) is MappingDataNode mapping &&
                        mapping.ContainsKey(field.Key))
                        continue;
                    errors.Add($"{field.Id}: {field.Error}");
                }
            });
        }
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
