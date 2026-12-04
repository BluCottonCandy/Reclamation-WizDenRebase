using System.Linq;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Content.Shared.Preferences;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared.Traits;

/// <summary>Reclamation's character, role and prerequisite restrictions for a perk.</summary>
[DataDefinition]
public sealed partial class ReclamationTraitRequirement
{
    [DataField(required: true)] public ReclamationRequirementKind Kind;
    [DataField] public string[] Values = [];
    [DataField] public bool Inverted;
    [DataField] public ReclamationTraitRequirement[] Children = [];
    [DataField] public int Seconds;

    public bool Matches(HumanoidCharacterProfile profile, IReadOnlyCollection<string> selected,
        string? job, TimeSpan? playtime, IPrototypeManager prototypes)
    {
        var matches = Kind switch
        {
            ReclamationRequirementKind.Job => job != null && Values.Contains(job),
            ReclamationRequirementKind.Department => job != null && Values.Any(id =>
                prototypes.TryIndex<DepartmentPrototype>(id, out var department) && department.Roles.Contains(job)),
            ReclamationRequirementKind.Species => Values.Contains(profile.Species) ||
                prototypes.TryIndex<SpeciesPrototype>(profile.Species, out var species) &&
                species.CountsAs is {} alias && Values.Contains(alias.Id),
            ReclamationRequirementKind.Trait => Values.Any(selected.Contains),
            ReclamationRequirementKind.OverallTime => playtime == null || playtime.Value.TotalSeconds >= Seconds,
            ReclamationRequirementKind.Any => Children.Any(c => c.Matches(profile, selected, job, playtime, prototypes)),
            ReclamationRequirementKind.All => Children.All(c => c.Matches(profile, selected, job, playtime, prototypes)),
            _ => false,
        };
        return matches != Inverted;
    }
}

public enum ReclamationRequirementKind : byte
{
    Job, Department, Species, Trait, OverallTime, Any, All,
}

[DataDefinition]
public sealed partial class ReclamationPerk
{
    [DataField] public int Tier = -1;
    [DataField] public string? ExclusiveGroup;
    [DataField] public ReclamationTraitRequirement[] Requirements = [];

    public static string? PreferredJob(HumanoidCharacterProfile profile) =>
        profile.JobPriorities.Where(pair => pair.Value != JobPriority.Never)
            .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.Id, StringComparer.Ordinal)
            .Select(pair => pair.Key.Id).FirstOrDefault();

    public static bool Valid(HumanoidCharacterProfile profile, IEnumerable<ProtoId<TraitPrototype>> ids,
        IPrototypeManager prototypes, string? job, TimeSpan? playtime)
    {
        var selected = ids.Distinct().Where(prototypes.HasIndex).Select(id => prototypes.Index(id))
            .Where(t => t.Reclamation != null).ToList();
        if (selected.Count == 0)
            return true;
        var names = selected.Select(trait => trait.ID).ToHashSet();
        var groups = new HashSet<string>();
        var perks = 0;
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        var points = cfg.GetCVar(CCVars.GameTraitsDefaultPoints);
        var petPoints = cfg.GetCVar(CCVars.GamePetsDefaultPoints);
        var small = 0;
        var medium = 0;
        var large = 0;
        foreach (var trait in selected)
        {
            var perk = trait.Reclamation!;
            if (perk.ExclusiveGroup != null && !groups.Add(perk.ExclusiveGroup) ||
                !perk.Requirements.All(r => r.Matches(profile, names, job, playtime, prototypes)))
                return false;

            switch (trait.Category?.Id)
            {
                case "PetsSmall": small++; break;
                case "PetsMedium": medium++; break;
                case "PetsLarge": large++; break;
                default:
                    perks++;
                    points -= trait.Cost;
                    continue;
            }
            petPoints -= trait.Cost;
        }

        return perks <= cfg.GetCVar(CCVars.GameTraitsMax) && points >= 0 && petPoints >= 0 &&
            small <= cfg.GetCVar(CCVars.GamePetsMaxSmall) && medium <= cfg.GetCVar(CCVars.GamePetsMaxMedium) &&
            large <= cfg.GetCVar(CCVars.GamePetsMaxLarge) && small + medium + large <= cfg.GetCVar(CCVars.GamePetsMaxTotal);
    }
}
