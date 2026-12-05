using Content.Shared.Buckle.Components;
using Content.Shared.Projectiles;
using Content.Shared.Storage.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Containers;

namespace Content.Shared._Misfits.Vehicles.Vertibird;

/// <summary>
/// Shared Vertibird rules that both sides need to agree on: collision handling for
/// weapons fired from inside the cabin, and whether a crate may be loaded into the
/// cargo bay (the client uses it to decide if a drag is a valid drop, the server to
/// validate the drop it is handed).
/// </summary>
public sealed class SharedVertibirdSystem : EntitySystem
{
    /// <summary>Container holding crates loaded into the cargo bay.</summary>
    public const string CargoContainerId = "vertibird-cargo";

    [Dependency] private readonly SharedContainerSystem _container = default!;

    /// <summary>
    /// A closed crate can be loaded while the bay still has room. Open crates are
    /// refused: their contents are sitting on the floor, so only the empty shell
    /// would travel.
    /// </summary>
    public bool CanStoreCargo(Entity<VertibirdComponent> vertibird, EntityUid crate)
    {
        if (!TryComp<EntityStorageComponent>(crate, out var storage) || storage.Open)
            return false;

        return GetCargo(vertibird).Count < vertibird.Comp.CargoCapacity;
    }

    /// <summary>
    /// Crates currently in the bay. Empty until something has been loaded, since the
    /// container is only created on the first insertion.
    /// </summary>
    public IReadOnlyList<EntityUid> GetCargo(EntityUid vertibird)
    {
        return _container.TryGetContainer(vertibird, CargoContainerId, out var container)
            ? container.ContainedEntities
            : Array.Empty<EntityUid>();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VertibirdComponent, PreventCollideEvent>(OnAircraftCollision);
        SubscribeLocalEvent<VertibirdHiddenOccupantComponent, PreventCollideEvent>(OnPassengerCollision);
    }

    private void OnAircraftCollision(Entity<VertibirdComponent> aircraft, ref PreventCollideEvent args)
    {
        if (HasComp<ProjectileComponent>(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnPassengerCollision(Entity<VertibirdHiddenOccupantComponent> passenger, ref PreventCollideEvent args)
    {
        if (TryComp<ProjectileComponent>(args.OtherEntity, out var projectile) && projectile.Shooter is {} shooter &&
            TryComp<BuckleComponent>(shooter, out var source) && source.BuckledTo is {} aircraft &&
            TryComp<BuckleComponent>(passenger, out var target) && target.BuckledTo == aircraft)
            args.Cancelled = true;
    }
}
