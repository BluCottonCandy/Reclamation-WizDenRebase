using Robust.Shared.GameStates;

namespace Content.Shared.Tiles;

/// <summary>A pool that can be bridged and covered by a constructed floor.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CoverableWaterComponent : Component;
