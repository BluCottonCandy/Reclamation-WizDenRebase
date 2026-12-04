// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from BluCottonCandy/Reclamation-Project, Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs
using System.Numerics;
using Content.Client.Resources;
using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Special.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private static readonly Color SpecialDimGreen = Color.FromHex("#1E9C3D");
    private static readonly Color SpecialPanel = Color.FromHex("#0C1F0E");
    private readonly HashSet<SpecialStat> _specialExpanded = new();
    private Texture? _specialInfoIcon;

    private void InitializeSpecial()
    {
        Robust.Client.UserInterface.Controls.TabContainer.SetTabTitle(SpecialTab, Loc.GetString("humanoid-profile-editor-specials-tab"));
        SpecialCapstone.SetMessage(Loc.GetString("humanoid-profile-editor-special-single-ten"), HumanoidProfileEditorSheetlet.SpecialGreen);
    }

    private void RefreshSpecial()
    {
        SpecialRows.RemoveAllChildren();
        if (Profile == null)
        {
            SpecialPoints.Text = string.Empty;
            return;
        }

        var special = Profile.Special;
        SpecialPoints.Text = Loc.GetString("humanoid-profile-editor-special-points-label", ("points", special.AvailablePoints));
        foreach (var stat in SpecialStats.All)
            SpecialRows.AddChild(BuildSpecialRow(stat, special));
    }

    private Control BuildSpecialRow(SpecialStat stat, SpecialProfile special)
    {
        var value = special.Get(stat);
        Control ShowCard(Control _) => new SpecialStatTooltip(stat, value);

        // Bordered green-on-black terminal box per attribute, evoking a Pip-Boy stat readout.
        var panel = new PanelContainer
        {
            MouseFilter = MouseFilterMode.Pass,
            TooltipSupplier = ShowCard,
            Margin = new Thickness(0, 0, 0, 6),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = SpecialPanel,
                BorderColor = HumanoidProfileEditorSheetlet.SpecialBorder,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 10,
                ContentMarginRightOverride = 10,
                ContentMarginTopOverride = 8,
                ContentMarginBottomOverride = 8,
            },
        };

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };

        // Top line: attribute name (left) and the value flanked by -/+ terminal buttons (right).
        var topRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };

        var name = new Label
        {
            Text = Loc.GetString($"special-character-creation-{stat.ToString().ToLowerInvariant()}"),
            VerticalAlignment = VAlignment.Center,
        };
        name.StyleClasses.Add("SpecialHeading");

        // Info toggle: a green circled-"i" sitting next to the attribute name.
        // Clicking it expands/collapses the effect details for this stat.
        _specialInfoIcon ??= IoCManager.Resolve<IResourceCache>()
            .GetTexture("/Textures/Interface/VerbIcons/information.svg.192dpi.png");
        var infoButton = new TextureButton
        {
            TextureNormal = _specialInfoIcon,
            Scale = new Vector2(0.3f, 0.3f),
            Modulate = HumanoidProfileEditorSheetlet.SpecialGreen,
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString("humanoid-profile-editor-special-info-tooltip"),
            TooltipSupplier = ShowCard,
        };

        var minusButton = new Button
        {
            Text = "-",
            MinWidth = 32,
            Disabled = value <= SpecialProfile.Minimum,
        };
        minusButton.StyleClasses.Add("SpecialButton");
        minusButton.OnPressed += _ => SetSpecialValue(stat, value - 1);

        var valueLabel = new Label
        {
            Text = value.ToString(),
            MinWidth = 40,
            Align = Label.AlignMode.Center,
            VerticalAlignment = VAlignment.Center,
        };
        valueLabel.StyleClasses.Add("SpecialHeading");

        var plusButton = new Button
        {
            Text = "+",
            MinWidth = 32,
            Disabled = value >= special.GetMaximum(stat) || special.AvailablePoints <= 0,
            ToolTip = Loc.GetString("humanoid-profile-editor-special-single-ten"),
        };
        plusButton.StyleClasses.Add("SpecialButton");
        plusButton.OnPressed += _ => SetSpecialValue(stat, value + 1);

        topRow.AddChild(name);
        topRow.AddChild(infoButton);
        // Spacer pushes the value and -/+ controls to the right edge.
        topRow.AddChild(new Control { HorizontalExpand = true });
        topRow.AddChild(minusButton);
        topRow.AddChild(valueLabel);
        topRow.AddChild(plusButton);

        root.AddChild(topRow);

        // Segmented allocation gauge (Minimum..Maximum), lit up to the current value.
        root.AddChild(BuildSpecialGauge(value));

        // Effect details: hidden by default, revealed by the info button so the
        // list stays glanceable. Built once and toggled via the tracked set.
        var details = BuildSpecialDetails(stat, value);
        details.Visible = _specialExpanded.Contains(stat);
        infoButton.OnPressed += _ =>
        {
            if (!_specialExpanded.Remove(stat))
                _specialExpanded.Add(stat);
            details.Visible = _specialExpanded.Contains(stat);
        };

        root.AddChild(details);

        panel.AddChild(root);
        return panel;
    }

    /// <summary>
    /// Builds the collapsible effect-details block for a SPECIAL stat: the flavor
    /// description and the current effects (one metric per line).
    /// </summary>
    private Control BuildSpecialDetails(SpecialStat stat, int value)
    {
        var details = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            HorizontalExpand = true,
            Margin = new Thickness(0, 4, 0, 0),
        };

        var description = new RichTextLabel { HorizontalExpand = true };
        description.SetMessage(
            Loc.GetString($"special-character-creation-description-{stat.ToString().ToLowerInvariant()}"),
            SpecialDimGreen);
        details.AddChild(description);

        // Current effects, broken onto one line each for at-a-glance reading.
        details.AddChild(new Label
        {
            Text = Loc.GetString("humanoid-profile-editor-special-current-header"),
            FontColorOverride = HumanoidProfileEditorSheetlet.SpecialGreen,
            Margin = new Thickness(0, 4, 0, 0),
        });
        foreach (var metric in SplitEffectMetrics(GetSpecialEffectDetails(stat, value)))
        {
            var line = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(8, 0, 0, 0) };
            line.SetMessage(metric, HumanoidProfileEditorSheetlet.SpecialGreen);
            details.AddChild(line);
        }

        return details;
    }

    /// <summary>
    /// Splits a comma-joined effect detail sentence (e.g. "melee damage 0%, carry/pull speed 0%.")
    /// into individual trimmed metrics for line-by-line display. Commas inside parentheses
    /// (e.g. "medical action speed +50% (CPR, healing, surgery, scans)") are not split on.
    /// </summary>
    private static IEnumerable<string> SplitEffectMetrics(string details)
    {
        var trimmed = details.TrimEnd('.', ' ');
        var depth = 0;
        var start = 0;
        for (var i = 0; i < trimmed.Length; i++)
        {
            switch (trimmed[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth = Math.Max(0, depth - 1);
                    break;
                case ',' when depth == 0:
                    var part = trimmed[start..i].Trim();
                    if (part.Length > 0)
                        yield return part;
                    start = i + 1;
                    break;
            }
        }

        var last = trimmed[start..].Trim();
        if (last.Length > 0)
            yield return last;
    }

    /// <summary>
    /// Builds the segmented S.P.E.C.I.A.L. gauge: one cell per point in the
    /// <see cref="SpecialProfile.Minimum"/>..<see cref="SpecialProfile.Maximum"/> range,
    /// lit phosphor-green up to <paramref name="value"/> and dark beyond it.
    /// </summary>
    private Control BuildSpecialGauge(int value)
    {
        var gauge = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 2,
            HorizontalAlignment = HAlignment.Left,
        };

        for (var i = SpecialProfile.Minimum; i <= SpecialProfile.Maximum; i++)
        {
            var filled = i <= value;
            gauge.AddChild(new PanelContainer
            {
                MinSize = new Vector2(14, 16),
                PanelOverride = new StyleBoxFlat
                {
                    BackgroundColor = filled ? HumanoidProfileEditorSheetlet.SpecialGreen : SpecialPanel,
                    BorderColor = SpecialDimGreen,
                    BorderThickness = new Thickness(1),
                },
            });
        }

        return gauge;
    }

    private string GetSpecialEffectDetails(SpecialStat stat, int value)
    {
        var tuning = _entManager.System<SharedSpecialSystem>().GetTuning();

        return stat switch
        {
            SpecialStat.Strength => GetStrengthEffectDetails(value, tuning),
            SpecialStat.Perception => GetPerceptionEffectDetails(value, tuning),
            SpecialStat.Endurance => GetEnduranceEffectDetails(value, tuning),
            SpecialStat.Charisma => GetCharismaEffectDetails(value, tuning),
            SpecialStat.Intelligence => GetIntelligenceEffectDetails(value, tuning),
            SpecialStat.Agility => GetAgilityEffectDetails(value, tuning),
            SpecialStat.Luck => GetLuckEffectDetails(value, tuning),
            _ => "Neutral baseline.",
        };
    }

    private static string GetStrengthEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var melee = delta * tuning.StrengthMeleeDamageMultiplierPerPoint;
        var unarmed = delta * tuning.StrengthUnarmedDamageMultiplierPerPoint;
        var carry = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            tuning.StrengthCarryPullSpeedMultiplierPerPoint);
        var throwSpeed = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            tuning.StrengthThrowSpeedMultiplierPerPoint);
        var duffel = value >= 7
            ? ", ignores duffel bag slowdown"
            : string.Empty;

        return $"melee damage {FormatSignedPercent(melee)}, unarmed damage {FormatSignedPercent(unarmed)}, carry/pull speed {FormatSignedPercent(carry)}, throw speed {FormatSignedPercent(throwSpeed)}{duffel}.";
    }

    private static string GetPerceptionEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var spread = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.PerceptionSpreadMultiplierPerPoint);
        var heavyGun = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.PerceptionHeavyGunMultiplierPerPoint);
        var fireDelay = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.PerceptionFireDelayMultiplierPerPoint);
        var mineDelay = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.PerceptionMineDelayMultiplierPerPoint);

        return $"gun spread/recoil {FormatSignedPercent(spread)}, heavy gun spread/recoil {FormatSignedPercent(heavyGun)}, gun fire delay {FormatSignedPercent(fireDelay)}, mine arm/disarm delay {FormatSignedPercent(mineDelay)}.";
    }

    private static string GetEnduranceEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var health = SharedSpecialSystem.GetCurvedEffectModifier(delta, tuning.EnduranceHealthModifierPerPoint);
        var needs = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.EnduranceNeedDecayMultiplierPerPoint);
        var stamina = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            tuning.EnduranceStaminaRecoveryMultiplierPerPoint);
        var toxin = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.EnduranceToxinDamageMultiplierPerPoint);

        return $"health {health:+0.##;-0.##;0}, hunger/thirst decay {FormatSignedPercent(needs)}, stamina recovery {FormatSignedPercent(stamina)}, poison/rad damage {FormatSignedPercent(toxin)}.";
    }

    private static string GetCharismaEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var loadout = SharedSpecialSystem.GetCharismaLoadoutPointModifier(value);
        var buyPrices = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.CharismaTradeMultiplierPerPoint);
        var sellPayouts = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            tuning.CharismaTradeMultiplierPerPoint);
        var social = value switch
        {
            <= 2 => "awkward examine text and speech quirks",
            < 5 => "awkward examine text",
            >= 7 => "larger chat font",
            _ => "no social penalty",
        };

        return $"loadout points {FormatSignedInt(loadout)}, buy prices {FormatSignedPercent(buyPrices)}, sell payouts {FormatSignedPercent(sellPayouts)}, {social}.";
    }

    private static string GetIntelligenceEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var handCraft = value <= SpecialProfile.Minimum
            ? "hand crafting blocked"
            : $"hand crafting delay {FormatSignedPercent(GetIntelligenceConstructionDelayModifier(value))}";
        var lathe = value <= 3
            ? "lathes locked"
            : $"lathe production time {FormatSignedPercent(GetIntelligenceLatheTimeModifier(value, tuning))}";
        var medical = $"medical action speed {FormatSignedPercent(SharedSpecialSystem.GetIntelligenceMedicalActionSpeed(value) - 1f)} (CPR, healing, surgery, scans), topical healing {FormatSignedPercent(SharedSpecialSystem.GetIntelligenceTopicalHealingMultiplier(value) - 1f)}";
        var extra = value switch
        {
            <= 1 => ", low-intelligence accent",
            >= 10 => ", solution examine on all containers, medical HUD",
            >= 8 => ", solution scan verb",
            >= 7 => ", hand craft workbench recipes",
            _ => string.Empty,
        };

        return $"{handCraft}, {lathe}, {medical}{extra}.";
    }

    private static string GetAgilityEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var doAfter = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            tuning.AgilityDoAfterSpeedMultiplierPerPoint);
        var actionDelay = SharedSpecialSystem.GetCurvedEffectModifier(
            delta,
            -tuning.AgilityActionDelayMultiplierPerPoint);

        return $"do-after speed {FormatSignedPercent(doAfter)}, melee attack delay {FormatSignedPercent(actionDelay)}.";
    }

    private static string GetLuckEffectDetails(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var shotCrit = Math.Clamp(delta * tuning.LuckSingleShotCriticalChancePerPoint, 0f, 1f);
        var revolverCrit = Math.Clamp(shotCrit * 2f, 0f, 1f);
        var luckyLoot = Math.Clamp(delta * tuning.LuckLootChancePerPoint, 0f, 1f);
        var clumsy = value == 1 ? 0.10f : 0f;
        var unlucky = value switch
        {
            2 => 0.05f,
            3 => 0.03f,
            4 => 0.01f,
            _ => 0f,
        };

        var unluckyDamage = 1f - Math.Clamp(tuning.LuckUnluckyDamageMultiplier, 0f, 1f);

        return $"crit chance per hit {FormatUnsignedPercent(shotCrit)} (revolvers {FormatUnsignedPercent(revolverCrit)}), unlucky hit chance {FormatUnsignedPercent(unlucky)} for {FormatSignedPercent(-unluckyDamage)} damage, lucky loot chance {FormatUnsignedPercent(luckyLoot)}, clumsy chance {FormatUnsignedPercent(clumsy)}.";
    }

    private static float GetIntelligenceConstructionDelayModifier(int value)
    {
        var multiplier = value >= SpecialProfile.DefaultValue
            ? 1f - (value - SpecialProfile.DefaultValue) * 0.1f
            : 1f + (SpecialProfile.DefaultValue - value) * 0.15f;

        return MathF.Max(0.1f, multiplier) - 1f;
    }

    private static float GetIntelligenceLatheTimeModifier(int value, SpecialTuningPrototype tuning)
    {
        var delta = SharedSpecialSystem.GetCurvedEffectDelta(value);
        var modifier = -delta * tuning.IntelligenceLatheTimeMultiplierPerPoint;
        var multiplier = 1f + modifier;

        return MathF.Max(0.1f, multiplier) - 1f;
    }

    private static string FormatSignedPercent(float value)
    {
        if (MathF.Abs(value) < 0.0005f)
            return "0%";

        return value > 0f
            ? $"+{value * 100f:0.#}%"
            : $"{value * 100f:0.#}%";
    }

    private static string FormatUnsignedPercent(float value)
    {
        return $"{MathF.Max(0f, value) * 100f:0.#}%";
    }

    private static string FormatSignedInt(int value)
    {
        return value > 0
            ? $"+{value}"
            : value.ToString();
    }

    private void SetSpecialValue(SpecialStat stat, int value)
    {
        if (Profile == null)
            return;

        var special = Profile.Special.With(stat, value);
        if (!special.IsValid)
            return;

        Profile = Profile.WithSpecial(special);
        RefreshSpecial();
        SetDirty();
    }
}
