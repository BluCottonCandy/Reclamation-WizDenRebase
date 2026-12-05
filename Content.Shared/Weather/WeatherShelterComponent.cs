using Robust.Shared.GameStates;

namespace Content.Shared.Weather;

/// <summary>Tiles with weather protection that still receive outdoor light.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WeatherShelterComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<Vector2i, ulong> Data = new();
}
