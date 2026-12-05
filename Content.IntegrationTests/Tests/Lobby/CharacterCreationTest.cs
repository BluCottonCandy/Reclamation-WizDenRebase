#nullable enable
using System.Linq;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Stylesheets;
using Content.Shared._Misfits.UI;
using Content.Shared.CCVar;
using Content.Client.UserInterface.ControlExtensions;
using Content.Shared._Misfits.Special;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Preferences.Managers;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Lobby;

[TestOf(typeof(ClientPreferencesManager))]
[TestOf(typeof(ServerPreferencesManager))]
public sealed class CharacterCreationTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        InLobby = true,
    };

    [SidedDependency(Side.Client)] private IClientPreferencesManager _cPrefManager = null!;
    [SidedDependency(Side.Client)] private IStateManager _cStateManager = null!;
    [SidedDependency(Side.Server)] private IServerPreferencesManager _sPrefManager = null!;

    [Test]
    public async Task CreateDeleteCreateTest()
    {
        Assume.That(Client.User, Is.Not.Null);
        var user = Client.User.Value;

        Assume.That(_cStateManager.CurrentState, Is.TypeOf<LobbyState>());
        await Client.WaitPost(() => _cPrefManager.SelectCharacter(0));

        await RunTicksSync(5);

        var clientCharacters = _cPrefManager.Preferences?.Characters;
        Assert.That(clientCharacters, Is.Not.Null);
        Assert.That(clientCharacters, Has.Count.EqualTo(1));

        HumanoidCharacterProfile profile = null!;
        await Client.WaitPost(() =>
        {
            profile = HumanoidCharacterProfile.Random().WithSpecial(new SpecialProfile { Luck = 10 });
            _cPrefManager.CreateCharacter(profile);
        });
        await RunTicksSync(5);

        clientCharacters = _cPrefManager.Preferences?.Characters;
        Assert.That(clientCharacters, Is.Not.Null);
        Assert.That(clientCharacters, Has.Count.EqualTo(2));
        AssertEqual(clientCharacters[1], profile);

        await PoolManager.WaitUntil(Server, () => _sPrefManager.GetPreferences(user).Characters.Count == 2, maxTicks: 60);

        var serverCharacters = _sPrefManager.GetPreferences(user).Characters;
        Assert.That(serverCharacters, Has.Count.EqualTo(2));
        AssertEqual(serverCharacters[1], profile);

        await Client.WaitAssertion(() => _cPrefManager.DeleteCharacter(1));
        await RunTicksSync(5);
        Assert.That(_cPrefManager.Preferences?.Characters, Has.Count.EqualTo(1));
        await PoolManager.WaitUntil(Server, () => _sPrefManager.GetPreferences(user).Characters.Count == 1, maxTicks: 60);
        Assert.That(_sPrefManager.GetPreferences(user).Characters, Has.Count.EqualTo(1));

        await Client.WaitIdleAsync();

        await Client.WaitAssertion(() =>
        {
            profile = HumanoidCharacterProfile.Random();
            _cPrefManager.CreateCharacter(profile);
        });
        await RunTicksSync(5);

        clientCharacters = _cPrefManager.Preferences?.Characters;
        Assert.That(clientCharacters, Is.Not.Null);
        Assert.That(clientCharacters, Has.Count.EqualTo(2));
        AssertEqual(clientCharacters[1], profile);

        await PoolManager.WaitUntil(Server, () => _sPrefManager.GetPreferences(user).Characters.Count == 2, maxTicks: 60);
        serverCharacters = _sPrefManager.GetPreferences(user).Characters;
        Assert.That(serverCharacters, Has.Count.EqualTo(2));
        AssertEqual(serverCharacters[1], profile);
    }

    [Test]
    public async Task ReclamationPalettesSwitchInLobby()
    {
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();
            var styles = Client.ResolveDependency<IStylesheetManager>();
            var original = cfg.GetCVar(CCVars.UiThemePalette);
            try
            {
                foreach (var id in new[] { "dark", "amber", "vault_blue", "classic", "pipboy_green" })
                {
                    Assert.That(CProtoMan.HasIndex<UiThemePrototype>(id), Is.True);
                    var previous = styles.SheetNanotrasen;
                    cfg.SetCVar(CCVars.UiThemePalette, id);
                    Assert.That(styles.SheetNanotrasen, Is.Not.SameAs(previous));
                }
            }
            finally
            {
                cfg.SetCVar(CCVars.UiThemePalette, original);
            }
        });
    }

    [Test]
    public async Task SpecialCardsShowEffectsAtSelectedLevel()
    {
        var rows = default(BoxContainer)!;
        await Client.WaitAssertion(() =>
        {
            var lobby = ((LobbyState)_cStateManager.CurrentState!).Lobby!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var editor = lobby.CharacterSetupState.GetControlOfType<HumanoidProfileEditor>().Single();
            editor.SetProfile(_cPrefManager.Preferences!.SelectedCharacter.WithSpecial(
                new SpecialProfile { Strength = 6 }), 0);

            var tab = editor.FindControl<BoxContainer>("SpecialTab");
            var tabs = (TabContainer)tab.Parent!;
            tabs.CurrentTab = tab.GetPositionInParent();
            rows = editor.FindControl<BoxContainer>("SpecialRows");
            Assert.That(rows.ChildCount, Is.EqualTo(SpecialStats.All.Length));
            foreach (var (card, stat) in rows.Children.Zip(SpecialStats.All))
            {
                var id = stat.ToString().ToLowerInvariant();
                var description = card.GetControlOfType<RichTextLabel>().First();
                Assert.That(description.Text, Is.EqualTo(Loc.GetString($"special-character-creation-description-{id}")));
                Assert.That(description.Parent!.Visible, Is.False);
                Assert.That(card.GetControlOfType<RichTextLabel>().Count, Is.GreaterThan(1));
                Assert.That(card.GetControlOfType<TextureButton>().Single().ToolTip,
                    Is.EqualTo(Loc.GetString("humanoid-profile-editor-special-info-tooltip")));
                var popup = (SpecialStatTooltip)card.TooltipSupplier!(card)!;
                Assert.That(popup.FindControl<Label>("StatName").Text, Is.EqualTo(Loc.GetString($"special-character-creation-{id}")));
                Assert.That(popup.FindControl<RichTextLabel>("Description").Text, Is.EqualTo(description.Text));
                Assert.That(popup.FindControl<TextureRect>("Illustration").Texture, Is.Not.Null);
                Assert.That(popup.FindControl<Label>("Score").Text, Is.EqualTo(Loc.GetString("reclamation-special-card-score",
                    ("value", editor.Profile!.Special.Get(stat)), ("max", SpecialProfile.Maximum))));
            }
        });

        var card = rows.GetChild(0);
        await Click(card.GetControlOfType<TextureButton>().Single());
        Assert.That(card.GetControlOfType<RichTextLabel>().First().Parent!.Visible, Is.True);
        await Click(card.GetControlOfType<Button>().Single(button => button.Text == "+"));

        card = rows.GetChild(0);
        var details = card.GetControlOfType<RichTextLabel>();
        Assert.That(details.First().Parent!.Visible, Is.True);
        Assert.That(details.Select(label => label.Text), Does.Contain("ignores duffel bag slowdown"));
        await Client.WaitAssertion(() =>
        {
            var info = card.GetControlOfType<TextureButton>().Single();
            var popup = (SpecialStatTooltip)info.TooltipSupplier!(info)!;
            Assert.That(popup.FindControl<Label>("Score").Text, Is.EqualTo(Loc.GetString("reclamation-special-card-score",
                ("value", 7), ("max", 10))));
        });
        await Click(card.GetControlOfType<TextureButton>().Single());
        Assert.That(details.First().Parent!.Visible, Is.False);

        async Task Click(BaseButton button)
        {
            var center = button.PixelSize / 2;
            var point = new ScreenCoordinates(button.GlobalPixelPosition + center, button.Window?.Id ?? default);
            foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                await Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state,
                    point, default, center / button.UIScale, center));
            }
        }
    }

    private static void AssertEqual(HumanoidCharacterProfile a, HumanoidCharacterProfile b)
    {
        if (a.MemberwiseEquals(b))
            return;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(a.Name, Is.EqualTo(b.Name));
            Assert.That(a.Age, Is.EqualTo(b.Age));
            Assert.That(a.Sex, Is.EqualTo(b.Sex));
            Assert.That(a.Gender, Is.EqualTo(b.Gender));
            Assert.That(a.Species, Is.EqualTo(b.Species));
            Assert.That(a.PreferenceUnavailable, Is.EqualTo(b.PreferenceUnavailable));
            Assert.That(a.SpawnPriority, Is.EqualTo(b.SpawnPriority));
            Assert.That(a.FlavorText, Is.EqualTo(b.FlavorText));
            Assert.That(a.JobPriorities, Is.EquivalentTo(b.JobPriorities));
            Assert.That(a.AntagPreferences, Is.EquivalentTo(b.AntagPreferences));
            Assert.That(a.TraitPreferences, Is.EquivalentTo(b.TraitPreferences));
            Assert.That(a.Loadouts, Is.EquivalentTo(b.Loadouts));
            AssertEqual(a.Appearance, b.Appearance);
            Assert.Fail("Profile not equal");
        }
    }

    private static void AssertEqual(HumanoidCharacterAppearance a, HumanoidCharacterAppearance b)
    {
        if (a.Equals(b))
            return;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(a.EyeColor, Is.EqualTo(b.EyeColor));
            Assert.That(a.SkinColor, Is.EqualTo(b.SkinColor));
            Assert.That(a.Markings, Is.EquivalentTo(b.Markings));
            Assert.Fail("Appearance not equal");
        }
    }
}
