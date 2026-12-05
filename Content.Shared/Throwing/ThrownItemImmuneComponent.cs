using Robust.Shared.GameStates;

namespace Content.Shared.Throwing;

/// <summary>
/// Thrown items collide with this entity without triggering hit effects such as damage or embedding.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ThrownItemImmuneComponent : Component;
