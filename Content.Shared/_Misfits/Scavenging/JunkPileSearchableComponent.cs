using Content.Shared.Storage;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Misfits.Scavenging;

/// <summary>
/// Marks a junk pile as searchable for loot, then unavailable until its shared cooldown expires.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class JunkPileSearchableComponent : Component
{
    /// <summary>Weighted rewards available on a successful SPECIAL Luck roll.</summary>
    [DataField]
    public List<EntitySpawnEntry> BonusContents = new();

    [DataField("searchDuration")]
    public float SearchDuration = 3f;

    [DataField("cooldownSeconds")]
    public float CooldownSeconds = 3600f;

    [DataField]
    public List<EntitySpawnEntry> Contents = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CooldownEnd = TimeSpan.Zero;

    /// <summary>
    /// Whether Junker Finder has already uncovered the one extra find available during this cooldown.
    /// </summary>
    [DataField]
    public bool FinderSearchUsed;
}

[Serializable, NetSerializable]
public enum JunkPileVisuals : byte
{
    Depleted,
}
