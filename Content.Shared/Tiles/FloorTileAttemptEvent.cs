using Robust.Shared.Map;

namespace Content.Shared.Tiles;

/// <summary>
/// Raised directed on a grid when attempting a floor tile placement.
/// </summary>
[ByRefEvent]
public record struct FloorTileAttemptEvent(Vector2i GridIndices, bool Cancelled = false);

/// <summary>Raised after construction covers a supporting tile with a finished floor.</summary>
[ByRefEvent]
public readonly record struct FinishedFloorPlacedEvent(TileRef PreviousTile);
