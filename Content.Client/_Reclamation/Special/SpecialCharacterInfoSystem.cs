using Content.Client.CharacterInfo;
using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Special.Components;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Reclamation.Special;

public sealed partial class SpecialCharacterInfoSystem : EntitySystem
{
    [Dependency] private SharedSpecialSystem _special = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpecialComponent, CharacterInfoSystem.GetCharacterInfoControlsEvent>(OnCharacterInfo);
    }

    private void OnCharacterInfo(Entity<SpecialComponent> ent, ref CharacterInfoSystem.GetCharacterInfoControlsEvent args)
    {
        var grid = new GridContainer { Columns = 2, HSeparationOverride = 12 };
        foreach (var stat in SpecialStats.All)
        {
            var allocated = _special.GetBase(ent, stat, ent.Comp);
            var effective = _special.GetEffective(ent, stat, ent.Comp);
            grid.AddChild(new Label { Text = Loc.GetString($"special-character-creation-{stat.ToString().ToLowerInvariant()}") });
            grid.AddChild(new Label
            {
                Text = effective == allocated ? allocated.ToString() :
                    Loc.GetString("reclamation-special-modified", ("base", allocated), ("effective", effective)),
            });
        }

        args.Controls.Add(new Label { Text = Loc.GetString("humanoid-profile-editor-specials-tab") });
        args.Controls.Add(grid);
    }
}
