using Content.Shared._Misfits.Special;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private readonly Dictionary<SpecialStat, (Button Lower, Label Value, Button Raise)> _specialRows = new();

    private void InitializeSpecial()
    {
        Robust.Client.UserInterface.Controls.TabContainer.SetTabTitle(SpecialTab, Loc.GetString("reclamation-special-tab"));
        foreach (var stat in SpecialStats.All)
        {
            var name = Loc.GetString($"reclamation-special-{stat.ToString().ToLowerInvariant()}");
            var lower = new Button { Text = "−", ToolTip = Loc.GetString("reclamation-special-lower", ("stat", name)) };
            var value = new Label { MinWidth = 24, Align = Label.AlignMode.Center };
            var raise = new Button { Text = "+", ToolTip = Loc.GetString("reclamation-special-raise", ("stat", name)) };
            lower.OnPressed += _ => ChangeSpecial(stat, -1);
            raise.OnPressed += _ => ChangeSpecial(stat, 1);

            SpecialRows.AddChild(new Label { Text = name });
            SpecialRows.AddChild(lower);
            SpecialRows.AddChild(value);
            SpecialRows.AddChild(raise);
            _specialRows.Add(stat, (lower, value, raise));
        }
    }

    private void RefreshSpecial()
    {
        var allocation = Profile?.Special;
        SpecialPoints.Text = allocation == null ? string.Empty :
            Loc.GetString("reclamation-special-available", ("points", allocation.AvailablePoints));
        foreach (var (stat, row) in _specialRows)
        {
            var value = allocation?.Get(stat);
            row.Value.Text = value?.ToString() ?? string.Empty;
            row.Lower.Disabled = allocation == null || value <= SpecialProfile.Minimum;
            row.Raise.Disabled = allocation == null || allocation.AvailablePoints <= 0 || value >= allocation.GetMaximum(stat);
        }
    }

    private void ChangeSpecial(SpecialStat stat, int delta)
    {
        if (Profile == null)
            return;

        var current = Profile.Special;
        var allocation = current.With(stat, current.Get(stat) + delta);
        if (!allocation.IsValid || allocation.Equals(current))
            return;

        Profile = Profile.WithSpecial(allocation);
        RefreshSpecial();
        SetDirty();
    }
}
