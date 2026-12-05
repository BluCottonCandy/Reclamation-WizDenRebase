using System.Numerics;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;

namespace Content.Server.Tiles;

/// <summary>Holds the original water entities underneath one constructed crossing.</summary>
[RegisterComponent]
public sealed partial class CoveredPoolComponent : Component
{
    [DataField]
    public ProtoId<ContentTileDefinition> WetFloor;

    [DataField]
    public Dictionary<EntityUid, PoolPlacement> Pools = new();
}

[DataDefinition]
public sealed partial class PoolPlacement
{
    [DataField] public Vector2 Offset;
    [DataField] public Angle Rotation;
    [DataField] public bool Anchored;
}
