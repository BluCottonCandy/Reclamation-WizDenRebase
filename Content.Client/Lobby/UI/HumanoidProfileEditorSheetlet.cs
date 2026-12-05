using Content.Client.Resources;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client.Lobby.UI;

[CommonSheetlet]
public sealed class HumanoidProfileEditorSheetlet : Sheetlet<PalettedStylesheet>
{
    internal static readonly Color SpecialGreen = Color.FromHex("#33FF66");
    internal static readonly Color SpecialBorder = Color.FromHex("#163E1E");

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        return
        [
            E<Label>().Class("SpecialHeading")
                .Font(ResCache.GetFont("/EngineFonts/NotoSans/NotoSansMono-Regular.ttf", 20))
                .FontColor(SpecialGreen),
            E<PanelContainer>().Class("SpecialDivider")
                .Prop(PanelContainer.StylePropertyPanel, new StyleBoxFlat { BackgroundColor = SpecialGreen }),
            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class("SpecialButton").ParentOf(E<Label>())
                .Font(ResCache.GetFont("/EngineFonts/NotoSans/NotoSansMono-Regular.ttf", 16))
                .FontColor(SpecialGreen),
            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class("SpecialButton").Pseudo(ContainerButton.StylePseudoClassNormal)
                .Prop(Control.StylePropertyModulateSelf, SpecialBorder),
            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class("SpecialButton").Pseudo(ContainerButton.StylePseudoClassHover)
                .Prop(Control.StylePropertyModulateSelf, Color.FromHex("#205A2C")),
            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class("SpecialButton").Pseudo(ContainerButton.StylePseudoClassPressed)
                .Prop(Control.StylePropertyModulateSelf, Color.FromHex("#2E7D3F")),
            E<ContainerButton>().Class(ContainerButton.StyleClassButton).Class("SpecialButton").Pseudo(ContainerButton.StylePseudoClassDisabled)
                .Prop(Control.StylePropertyModulateSelf, Color.FromHex("#10240F")),
            E<TextureButton>()
                .Identifier("SpeciesInfoDefault")
                .Prop(TextureButton.StylePropertyTexture,
                    ResCache.GetTexture("/Textures/Interface/VerbIcons/information.svg.192dpi.png")),
        ];
    }
}
