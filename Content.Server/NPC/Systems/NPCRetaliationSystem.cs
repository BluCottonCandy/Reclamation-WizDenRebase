using Content.Server.NPC.Components;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Robust.Shared.Timing;

namespace Content.Server.NPC.Systems;

/// <summary>
///     Handles NPC which become aggressive after being attacked.
/// </summary>
public sealed partial class NPCRetaliationSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan _nextMemoryExpiry = TimeSpan.MaxValue;

    /// <inheritdoc />
    public override void Initialize()
    {
        SubscribeLocalEvent<NPCRetaliationComponent, ComponentStartup>((uid, comp, _) => ScheduleExistingMemories(comp));
        SubscribeLocalEvent<NPCRetaliationComponent, EntityUnpausedEvent>((Entity<NPCRetaliationComponent> ent, ref EntityUnpausedEvent _) => ScheduleExistingMemories(ent.Comp));
        SubscribeLocalEvent<NPCRetaliationComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<NPCRetaliationComponent, DisarmedEvent>(OnDisarmed);
    }

    private void OnDamageChanged(Entity<NPCRetaliationComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased)
            return;

        if (args.Origin is not {} origin)
            return;

        TryRetaliate(ent, origin);
    }

    private void OnDisarmed(Entity<NPCRetaliationComponent> ent, ref DisarmedEvent args)
    {
        TryRetaliate(ent, args.Source);
    }

    public bool TryRetaliate(Entity<NPCRetaliationComponent> ent, EntityUid target)
    {
        // don't retaliate against inanimate objects.
        if (!HasComp<MobStateComponent>(target))
            return false;

        // don't retaliate against the same faction
        if (_npcFaction.IsEntityFriendly(ent.Owner, target))
            return false;

        _npcFaction.AggroEntity(ent.Owner, target);
        if (ent.Comp.AttackMemoryLength is {} memoryLength)
        {
            var expiry = _timing.CurTime + memoryLength;
            ent.Comp.AttackMemories[target] = expiry;
            ScheduleExpiry(expiry);
        }

        var retaliation = new NpcRetaliatedEvent(target);
        RaiseLocalEvent(ent.Owner, ref retaliation);
        return true;
    }

    private void ScheduleExistingMemories(NPCRetaliationComponent component)
    {
        foreach (var expiry in component.AttackMemories.Values)
            ScheduleExpiry(expiry);
    }

    private void ScheduleExpiry(TimeSpan expiry)
    {
        if (expiry < _nextMemoryExpiry)
            _nextMemoryExpiry = expiry;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextMemoryExpiry)
            return;
        _nextMemoryExpiry = TimeSpan.MaxValue;

        var query = EntityQueryEnumerator<NPCRetaliationComponent, FactionExceptionComponent>();
        while (query.MoveNext(out var uid, out var retaliation, out var exceptions))
        {
            foreach (var (target, expiry) in retaliation.AttackMemories)
            {
                if (expiry > now && !TerminatingOrDeleted(target))
                {
                    ScheduleExpiry(expiry);
                    continue;
                }
                retaliation.AttackMemories.Remove(target);
                _npcFaction.DeAggroEntity((uid, exceptions), target);
            }
        }
    }
}

[ByRefEvent]
public readonly record struct NpcRetaliatedEvent(EntityUid Attacker);
