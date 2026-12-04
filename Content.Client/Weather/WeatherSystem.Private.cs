using Content.Shared.Weather;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client.Weather;

public sealed partial class WeatherSystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    private EntityUid? _privateOwner;
    private EntityUid? _privateSound;
    private EntityUid? _privateMap;
    private WeatherStatusEffectComponent? _privateWeather;
    private TimeSpan _privateStart;
    private TimeSpan _privateEnd;
    private List<WeatherStatusEffectComponent>? _variants;

    public bool StartHallucination(EntityUid owner, TimeSpan duration)
    {
        StopHallucination();
        if (duration <= TimeSpan.Zero || _playerManager.LocalEntity != owner || Transform(owner).MapUid is not {} map)
            return false;
        if (_variants == null)
        {
            _variants = new();
            foreach (var prototype in ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!prototype.Abstract && prototype.TryComp<WeatherStatusEffectComponent>(out var weather, Factory))
                    _variants.Add(weather);
            }
        }
        if (_variants.Count == 0)
            return false;
        _privateOwner = owner;
        _privateMap = map;
        _privateStart = Timing.CurTime;
        _privateEnd = _privateStart + duration;
        _privateWeather = _random.Pick(_variants);
        _privateSound = _audio.PlayGlobal(_privateWeather.Sound, Filter.Local(), true)?.Entity;
        return true;
    }

    public bool TryGetPrivateWeather(EntityUid map, out WeatherStatusEffectComponent? weather, out float alpha)
    {
        weather = _privateWeather;
        alpha = 0f;
        if (weather == null || map != _privateMap)
            return false;
        alpha = (float) Math.Clamp(Math.Min((Timing.CurTime - _privateStart).TotalSeconds,
            (_privateEnd - Timing.CurTime).TotalSeconds) / 2, 0, 1);
        return true;
    }

    private void UpdatePrivateWeather()
    {
        if (_privateWeather != null && (Timing.CurTime >= _privateEnd || _playerManager.LocalEntity != _privateOwner ||
            !TryComp<TransformComponent>(_privateOwner, out var transform) || transform.MapUid != _privateMap))
            StopHallucination();
    }

    public void StopHallucination()
    {
        _privateWeather = null;
        _privateSound = _audio.Stop(_privateSound);
        _privateOwner = null;
        _privateMap = null;
    }

    public override void Shutdown()
    {
        StopHallucination();
        base.Shutdown();
    }
}
