using System.Diagnostics.CodeAnalysis;
using Content.Shared.Localizations;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.Roles;

/// <summary>Unlock a rank through its preceding role or through service across its faction.</summary>
[Serializable, NetSerializable]
public sealed partial class FactionPromotionRequirement : JobRequirement
{
    [DataField(required: true)] public ProtoId<PlayTimeTrackerPrototype> Previous;
    [DataField(required: true)] public LocId PreviousName;
    [DataField(required: true)] public TimeSpan PreviousTime;
    [DataField(required: true)] public HashSet<ProtoId<PlayTimeTrackerPrototype>> FactionTrackers = new();
    [DataField(required: true)] public TimeSpan FactionTime;

    public override bool Check(IEntityManager entManager, IPrototypeManager protoManager, HumanoidCharacterProfile? profile,
        IReadOnlyDictionary<string, TimeSpan> playTimes, [NotNullWhen(false)] out FormattedMessage? reason)
    {
        playTimes.TryGetValue(Previous, out var previous);
        var total = TimeSpan.Zero;
        foreach (var tracker in FactionTrackers)
        {
            if (playTimes.TryGetValue(tracker, out var service))
                total += service;
        }

        reason = null;
        if ((previous >= PreviousTime || total >= FactionTime) != Inverted)
            return true;

        reason = FormattedMessage.FromUnformatted(Loc.GetString("reclamation-promotion-requirement",
            ("rank", Loc.GetString(PreviousName)),
            ("rankTime", ContentLocalizationManager.FormatPlaytime(PreviousTime)),
            ("factionTime", ContentLocalizationManager.FormatPlaytime(FactionTime))));
        return false;
    }
}
