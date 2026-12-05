using Content.Shared.Spawners.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Shared.Spawners.EntitySystems;

public sealed partial class JobSpawnPointSystem : EntitySystem
{
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private IRobustRandom _random = default!;

    [SubscribeLocalEvent(before: new[] { typeof(ContainerSpawnPointSystem), typeof(SpawnPointSystem), typeof(Content.Shared.Shuttles.Systems.ArrivalsSystem) })]
    private void OnPlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null || !ProtoMan.Resolve(args.Job, out var job) || !job.AlwaysUseSpawner)
            return;

        var candidates = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var point, out var transform))
        {
            if (point.SpawnType != SpawnPointType.Job || point.Job != args.Job)
                continue;
            if (args.Station != null && _stations.GetOwningStation(uid, transform) != args.Station)
                continue;

            candidates.Add(transform.Coordinates);
        }

        if (candidates.Count > 0)
            args.SpawnResult = _spawning.SpawnPlayerMob(_random.Pick(candidates), args.Job, args.HumanoidCharacterProfile, args.Station);
    }
}
