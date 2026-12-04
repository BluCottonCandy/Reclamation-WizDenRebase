using System.Linq;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private readonly TalentTreeView _perkTree = new() { HorizontalExpand = true };

    private void OnPerkPressed(string id, bool select)
    {
        if (Profile == null)
            return;
        Profile = select ? Profile.WithTraitPreference(id, _prototypeManager) : Profile.WithoutTraitPreference(id, _prototypeManager);
        SetDirty();
        RefreshTraits();
    }

    public void RefreshTraits()
    {
        TabContainer.SetTabTitle(3, Loc.GetString("humanoid-profile-editor-traits-tab"));
        if (Profile == null)
        {
            ReclamationPerkPoints.Text = string.Empty;
            _perkTree.SetTrees([]);
            return;
        }

        var owned = Profile.TraitPreferences.Select(id => id.Id).ToHashSet();
        var usable = new HashSet<string>();
        var branches = new Dictionary<string, List<TreePerk>>();
        var points = _cfgManager.GetCVar(CCVars.GameTraitsDefaultPoints);
        var pets = _cfgManager.GetCVar(CCVars.GamePetsDefaultPoints);
        var preferredJob = ReclamationPerk.PreferredJob(Profile);
        var played = _requirements.FetchOverallPlaytime();
        foreach (var trait in _prototypeManager.EnumeratePrototypes<TraitPrototype>())
        {
            var category = trait.Category is {} categoryId ? _prototypeManager.Index(categoryId).ID : TraitCategoryPrototype.Default;
            if (!branches.TryGetValue(category, out var list))
                branches.Add(category, list = []);
            var picked = owned.Contains(trait.ID);
            var description = trait.Description is {} desc ? Loc.GetString(desc) : null;
            if (trait.Reclamation is not {} perk)
            {
                if (picked || Profile.WithTraitPreference(trait.ID, _prototypeManager).TraitPreferences.Contains(trait.ID))
                    usable.Add(trait.ID);
                list.Add(new TreePerk(trait.ID, Loc.GetString(trait.Name), -trait.Cost, -1, null, description));
                continue;
            }
            if (picked)
            {
                if (category is "PetsSmall" or "PetsMedium" or "PetsLarge")
                    pets -= trait.Cost;
                else
                    points -= trait.Cost;
            }
            if (picked || ReclamationPerk.Valid(Profile, Profile.TraitPreferences.Append((ProtoId<TraitPrototype>)trait.ID),
                    _prototypeManager, preferredJob, played))
                usable.Add(trait.ID);
            var parent = perk.Requirements.FirstOrDefault(r => r.Kind == ReclamationRequirementKind.Trait && !r.Inverted);
            list.Add(new TreePerk(trait.ID, Loc.GetString(trait.Name), -trait.Cost, perk.Tier,
                parent?.Values.Length == 1 ? parent.Values[0] : null,
                description));
        }

        ReclamationPerkPoints.Text = Loc.GetString("reclamation-perk-points", ("points", points), ("pets", pets));
        var trees = branches.OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => new TreeBranch(
            group.Key == TraitCategoryPrototype.Default ? Loc.GetString("reclamation-perk-general") :
                Loc.GetString(_prototypeManager.Index<TraitCategoryPrototype>(group.Key).Name),
            group.Value.OrderBy(perk => perk.Tier).ThenBy(perk => perk.Name, StringComparer.Ordinal).ToList())).ToList();
        _perkTree.SetTrees(trees);
        _perkTree.RefreshStates(owned, usable);
    }
}
