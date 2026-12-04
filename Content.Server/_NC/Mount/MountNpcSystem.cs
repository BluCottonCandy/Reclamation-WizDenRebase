using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._NC.Mountable;
using Content.Shared._NC.Mountable.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.Player;

namespace Content.Server._NC.Mount;

public sealed partial class MountNpcSystem : EntitySystem
{
    [Dependency] private SharedMountSystem _mounts = default!;
    [Dependency] private NPCSystem _npcs = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MountableComponent, PlayerAttachedEvent>((uid, comp, _) => _mounts.RefreshRiderControl((uid, comp)), after: [typeof(HTNSystem)]);
        SubscribeLocalEvent<MountableComponent, PlayerDetachedEvent>((uid, comp, _) => _mounts.RefreshRiderControl((uid, comp)), after: [typeof(HTNSystem)]);
        SubscribeLocalEvent<MountableComponent, MountRiderControlChangedEvent>(OnControlChanged);
        SubscribeLocalEvent<MountableComponent, MountMovementControlAttemptEvent>(OnControlAttempt);
    }

    private void OnControlAttempt(Entity<MountableComponent> mount, ref MountMovementControlAttemptEvent args)
    {
        if (HasComp<ActorComponent>(mount))
            args.Cancelled = true;
    }

    private void OnControlChanged(Entity<MountableComponent> mount, ref MountRiderControlChangedEvent args)
    {
        if (!TryComp<HTNComponent>(mount, out var ai))
            return;

        if (args.Enabled)
        {
            mount.Comp.HadActiveNpcBeforeMount = HasComp<ActiveNPCComponent>(mount);
            if (mount.Comp.HadActiveNpcBeforeMount)
                _npcs.SleepNPC(mount, ai);
            return;
        }

        if (mount.Comp.HadActiveNpcBeforeMount && _mobs.IsAlive(mount.Owner) && !HasComp<ActorComponent>(mount))
            _npcs.WakeNPC(mount, ai);
        mount.Comp.HadActiveNpcBeforeMount = false;
    }
}
