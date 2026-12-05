using Content.Shared._NC.Mountable.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Shared.Network;
using Content.Shared.Weapons.Melee.Events;


namespace Content.Shared._NC.Mountable;

/// <summary>
/// The system responsible for mount management
/// </summary>
public sealed partial class SharedMountSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    public override void Initialize()
    {
        base.Initialize();

        // #Misfits Fix — subscribe to the MOUNT's MoveEvent, not the rider's.
        // The rider is parented to the mount after buckle, so modifying rider
        // position from the rider's own MoveEvent used the wrong coordinate space
        // (mountXform.LocalPosition + offset treated as local-to-mount) and
        // triggered BuckleTransformCheck, causing instant unbuckle & teleports.
        SubscribeLocalEvent<MountableComponent, MoveEvent>(OnMountMove);
        SubscribeLocalEvent<MountableComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
        SubscribeLocalEvent<RiderComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MountableComponent, MeleeHitEvent>(OnMeleeHit);

        SubscribeLocalEvent<MountableComponent, DownAttemptEvent>(OnDownAttempt);
        SubscribeLocalEvent<MountableComponent, StrapAttemptEvent>(OnStrapAttempt);
        SubscribeLocalEvent<MountableComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<MountableComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<MountableComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    /// <summary>
    /// Responsible for shifting the rider when the mount rotates.
    /// The rider is parented to the mount, so LocalPosition is relative to mount.
    /// We only need the direction-dependent offset, not the mount's grid position.
    /// </summary>
    private void OnMountMove(Entity<MountableComponent> ent, ref MoveEvent args)
    {
        // #Misfits Fix — only update rider offset when mount rotation changes
        if (args.NewRotation == args.OldRotation)
            return;

        UpdateRiderOffset(ent, args.NewRotation.GetDir());
    }

    private void UpdateRiderOffset(Entity<MountableComponent> mount, Direction direction)
    {
        var offset = mount.Comp.RiderOffset + mount.Comp.DirectionOffsets.GetValueOrDefault(direction);
        _buckle.SetBuckleOffset(mount.Owner, offset);
    }

    private void OnStrapAttempt(Entity<MountableComponent> mount, ref StrapAttemptEvent args)
    {
        if (!_mobState.IsAlive(mount.Owner) || mount.Comp.Rider != null)
            args.Cancelled = true;
    }

    private void OnMeleeHit(Entity<MountableComponent> ent, ref MeleeHitEvent args)
    {
        if (args.User == ent.Comp.Rider) // Don't hit your own horse
            args.Handled = true;
    }

    /// <summary>
    /// Checking that you can't drop a mount with a rider
    /// </summary>
    private void OnDownAttempt(Entity<MountableComponent> ent, ref DownAttemptEvent args)
    {
        if (ent.Comp.Rider != null)
            args.Cancel();
    }

    /// <summary>
    /// The method of attaching a rider to a mount
    /// </summary>
    private void OnStrapped(Entity<MountableComponent> ent, ref StrappedEvent args)
    {
        EnsureComp<InputMoverComponent>(ent);
        var rider = EnsureComp<RiderComponent>(args.Buckle.Owner);
        rider.Mount = ent.Owner;
        ent.Comp.Rider = args.Buckle.Owner;

        Dirty(args.Buckle.Owner, rider);
        UpdateRiderOffset(ent, Transform(ent).LocalRotation.GetDir());

        Dirty(ent);
        RefreshRiderControl(ent);
        if (_standing.IsDown(ent.Owner))
            _standing.Stand(ent.Owner);

    }

    public void RefreshRiderControl(Entity<MountableComponent> mount)
    {
        if (mount.Comp.Rider is not {} rider || !_net.IsServer)
            return;
        var attempt = new MountMovementControlAttemptEvent(rider);
        RaiseLocalEvent(mount.Owner, ref attempt);
        SetRiderControl(mount, rider, mount.Comp.ControlMovement && !attempt.Cancelled);
    }

    private void SetRiderControl(Entity<MountableComponent> mount, EntityUid rider, bool enabled)
    {
        if (mount.Comp.RiderControlsMovement == enabled)
            return;
        mount.Comp.RiderControlsMovement = enabled;
        Dirty(mount);
        if (enabled)
            _mover.SetRelay(rider, mount.Owner);
        else if (TryComp<RelayInputMoverComponent>(rider, out var relay) && relay.RelayEntity == mount.Owner)
            RemComp(rider, relay);
        var changed = new MountRiderControlChangedEvent(enabled);
        RaiseLocalEvent(mount.Owner, ref changed);
        _movement.RefreshMovementSpeedModifiers(mount.Owner);
    }

    private void OnRefreshSpeed(Entity<MountableComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Rider != null && ent.Comp.RiderControlsMovement)
            args.ModifySpeed(ent.Comp.MountedSpeed);
    }

    private void OnUnstrapped(Entity<MountableComponent> ent, ref UnstrappedEvent args)
    {
        SetRiderControl(ent, args.Buckle.Owner, false);
        RemComp<RiderComponent>(args.Buckle.Owner);
        ent.Comp.Rider = null;
        Dirty(ent);
    }

    /// <summary>
    /// Resets the rider if he starts to die
    /// </summary>
    private void OnMobStateChanged(Entity<RiderComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive || ent.Comp.Mount == null)
            return;

        _buckle.Unbuckle(ent.Owner, null);
    }

    /// <summary>
    /// Resets the rider if the mount starts to die and returns everything as it was if everything is fine with it
    /// </summary>
    private void OnMobStateChanged(Entity<MountableComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive && ent.Comp.Rider is {} rider)
            _buckle.Unbuckle(rider, null);
    }
}

[ByRefEvent]
public record struct MountMovementControlAttemptEvent(EntityUid Rider)
{
    public bool Cancelled;
}

[ByRefEvent]
public readonly record struct MountRiderControlChangedEvent(bool Enabled);
