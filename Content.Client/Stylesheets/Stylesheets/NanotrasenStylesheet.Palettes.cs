using Content.Client.Stylesheets.Palette;
using Content.Shared._Misfits.UI;

namespace Content.Client.Stylesheets.Stylesheets;

public partial class NanotrasenStylesheet
{
    public override ColorPalette PrimaryPalette { get; }
    public override ColorPalette SecondaryPalette => PrimaryPalette;
    public override ColorPalette PositivePalette => Palettes.Green;
    public override ColorPalette NegativePalette => Palettes.Red;
    public override ColorPalette HighlightPalette => PrimaryPalette;

    private static ColorPalette CreatePalette(UiThemePrototype theme) => Palettes.Green with
    {
        Base = theme.Accent,
        Text = theme.Accent,
        TextDark = theme.AccentDim,
        Element = theme.ButtonDefault,
        HoveredElement = theme.ButtonHovered,
        PressedElement = theme.ButtonPressed,
        DisabledElement = theme.ButtonDisabled,
        Background = theme.PanelBg,
        BackgroundLight = theme.ButtonDefault,
        BackgroundDark = Color.InterpolateBetween(theme.PanelBg, Color.Black, 0.4f),
    };
}
