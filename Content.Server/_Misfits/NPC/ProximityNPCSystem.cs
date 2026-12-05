using System.Numerics;
using Content.Server._Misfits.Pets;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._NC.Mountable.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Misfits.NPC;

[RegisterComponent]
public sealed partial class ProximityNPCComponent : Component
{
    [DataField] public bool StartAsleep = true;
    [ViewVariables] public EntityUid? PursuitTarget;
    [ViewVariables] public TimeSpan PursuitUntil;
}

/// <summary>Run wasteland AI near players and during retaliation. The same 30-tile threshold applies in either direction.</summary>
public sealed partial class ProximityNPCSystem : EntitySystem
{
    private const float Range = 30f;
    private const float PursuitRange = 64f;
    private const int TransitionsPerTick = 32;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private HTNSystem _plans = default!;
    [Dependency] private NPCSystem _npcs = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private readonly HashSet<Entity<ProximityNPCComponent>> _spatialResults = [];
    private readonly HashSet<EntityUid> _nearby = [];
    private readonly List<EntityUid> _pending = [];
    private readonly HashSet<EntityUid> _pursuits = [];
    private int _next;
    private TimeSpan _nextScan;

    public override void Initialize()
    {
        SubscribeLocalEvent<ProximityNPCComponent, MapInitEvent>(OnMapInit, after: [typeof(HTNSystem)]);
        SubscribeLocalEvent<ProximityNPCComponent, NpcRetaliatedEvent>(OnRetaliated);
    }

    private void OnMapInit(Entity<ProximityNPCComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.StartAsleep && !HasComp<ActorComponent>(ent))
            _npcs.SleepNPC(ent);
    }

    private void OnRetaliated(Entity<ProximityNPCComponent> ent, ref NpcRetaliatedEvent args)
    {
        if (HasComp<ActorComponent>(ent) || !_mobs.IsAlive(ent.Owner))
            return;
        _pursuits.Add(ent.Owner);
        ent.Comp.PursuitTarget = args.Attacker;
        ent.Comp.PursuitUntil = _timing.CurTime + TimeSpan.FromSeconds(30);
        if (!HasPursuit(ent) || RiderIsSteering(ent.Owner) || !TryComp<HTNComponent>(ent, out var ai))
            return;
        ai.Blackboard.SetValue("Target", args.Attacker);
        if (!HasComp<ActiveNPCComponent>(ent))
            _npcs.WakeNPC(ent, ai);
        _plans.Replan(ai);
    }

    public override void Update(float frameTime)
    {
        if (_next == _pending.Count)
        {
            if (_timing.CurTime < _nextScan)
                return;
            _nextScan = _timing.CurTime + TimeSpan.FromSeconds(5);
            CollectCandidates();
        }

        var end = Math.Min(_pending.Count, _next + TransitionsPerTick);
        while (_next < end)
        {
            var uid = _pending[_next++];
            if (!TryComp<ProximityNPCComponent>(uid, out var proximity) ||
                !TryComp<HTNComponent>(uid, out var ai) || Paused(uid) ||
                HasComp<ActorComponent>(uid) || RiderIsSteering(uid))
                continue;

            var awake = HasComp<ActiveNPCComponent>(uid);
            var inRange = _nearby.Contains(uid) || HasPursuit((uid, proximity));
            if (!awake && inRange && _mobs.IsAlive(uid))
                _npcs.WakeNPC(uid, ai);
            else if (awake && !inRange &&
                     !(TryComp<ReclamationCompanionComponent>(uid, out var pet) && pet.Commander != null))
                _npcs.SleepNPC(uid, ai);
        }
    }

    private void CollectCandidates()
    {
        _pending.Clear();
        _nearby.Clear();
        _next = 0;
        _pursuits.RemoveWhere(PursuitExpired);
        if (EntityManager.Count<ProximityNPCComponent>() == 0)
            return;

        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            var pos = _transform.GetMapCoordinates(uid, xform);
            if (pos.MapId == MapId.Nullspace)
                continue;
            _spatialResults.Clear();
            _lookup.GetEntitiesInRange(pos, Range + 0.01f, _spatialResults);
            foreach (var mob in _spatialResults)
            {
                var target = _transform.GetMapCoordinates(mob.Owner);
                if (Within(pos, target, Range) && _nearby.Add(mob.Owner))
                    _pending.Add(mob.Owner);
            }
        }

        _spatialResults.Clear();
        foreach (var uid in _pursuits)
        {
            if (!_nearby.Contains(uid) && !HasComp<ActiveNPCComponent>(uid))
                _pending.Add(uid);
        }

        // Only awake NPCs outside the player searches need a sleep decision.
        var awake = EntityQueryEnumerator<ActiveNPCComponent, ProximityNPCComponent>();
        while (awake.MoveNext(out var uid, out _, out _))
        {
            if (!_nearby.Contains(uid))
                _pending.Add(uid);
        }
    }

    private bool PursuitExpired(EntityUid uid) =>
        !TryComp<ProximityNPCComponent>(uid, out var proximity) || _timing.CurTime >= proximity.PursuitUntil;

    private bool RiderIsSteering(EntityUid uid) =>
        TryComp<MountableComponent>(uid, out var mount) && mount.RiderControlsMovement;

    public bool TryGetPursuitTarget(EntityUid uid, out EntityUid target)
    {
        target = default;
        if (!TryComp<ProximityNPCComponent>(uid, out var comp) || comp.PursuitTarget is not {} attacker ||
            HasComp<ActorComponent>(uid) || RiderIsSteering(uid) || !HasPursuit((uid, comp)))
            return false;
        target = attacker;
        return true;
    }

    public float GetTargetRange(EntityUid uid, EntityUid target, float ordinaryRange)
    {
        return TryComp<ProximityNPCComponent>(uid, out var comp) && comp.PursuitTarget == target &&
               _timing.CurTime < comp.PursuitUntil ? Math.Max(ordinaryRange, PursuitRange) : ordinaryRange;
    }

    private bool HasPursuit(Entity<ProximityNPCComponent> ent)
    {
        return ent.Comp.PursuitTarget is {} target && _timing.CurTime < ent.Comp.PursuitUntil &&
               !TerminatingOrDeleted(target) && _mobs.IsAlive(target) &&
               Within(_transform.GetMapCoordinates(ent.Owner), _transform.GetMapCoordinates(target), PursuitRange);
    }

    private static bool Within(MapCoordinates a, MapCoordinates b, float range) =>
        a.MapId == b.MapId && Vector2.DistanceSquared(a.Position, b.Position) <= range * range;
}
