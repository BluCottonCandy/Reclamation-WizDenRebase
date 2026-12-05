using Content.Shared.Maps;
using Content.Shared.Tiles;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.Tiles;

public sealed partial class TileEntityEffectSystem
{
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ITileDefinitionManager _tiles = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;

    private const string WaterContainer = "water";

    private void CoverPools(ref FinishedFloorPlacedEvent ev)
    {
        var tile = ev.PreviousTile;
        var grid = Comp<MapGridComponent>(tile.GridUid);
        var center = _maps.GridTileToLocal(tile.GridUid, grid, tile.GridIndices);
        Container? container = null;
        CoveredPoolComponent? cover = null;

        foreach (var uid in _lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices,
                     flags: LookupFlags.All & ~LookupFlags.Contained, gridComp: grid))
        {
            if (!HasComp<CoverableWaterComponent>(uid))
                continue;

            var xform = Transform(uid);
            if (xform.ParentUid != tile.GridUid || _maps.TileIndicesFor(tile.GridUid, grid, xform.Coordinates) != tile.GridIndices)
                continue;

            if (container == null)
            {
                var holder = Spawn(null, center);
                _transform.AnchorEntity(holder);
                cover = EnsureComp<CoveredPoolComponent>(holder);
                cover.WetFloor = _tiles[tile.Tile.TypeId].ID;
                container = _containers.EnsureContainer<Container>(holder, WaterContainer);
            }

            var placement = new PoolPlacement
            {
                Offset = xform.LocalPosition - center.Position,
                Rotation = xform.LocalRotation,
                Anchored = xform.Anchored,
            };
            if (_containers.Insert(uid, container))
                cover!.Pools.Add(uid, placement);
        }
        if (container != null && cover!.Pools.Count == 0)
            QueueDel(container.Owner);
    }

    private void UncoverPools(ref TileChangedEvent ev)
    {
        if (!HasComp<TileHistoryComponent>(ev.Entity))
            return;

        foreach (var change in ev.Changes)
        {
            foreach (var holder in _maps.GetAnchoredEntities(ev.Entity, change.GridIndices))
            {
                if (!TryComp<CoveredPoolComponent>(holder, out var cover) || cover.Pools.Count == 0)
                    continue;
                var next = (ContentTileDefinition)_tiles[change.NewTile.TypeId];
                if (next.ID != cover.WetFloor && !next.IsSubFloor && !change.NewTile.IsEmpty)
                    continue;

                var container = _containers.GetContainer(holder, WaterContainer);
                var center = _maps.GridTileToLocal(ev.Entity, ev.Entity.Comp, change.GridIndices);
                foreach (var (uid, original) in cover.Pools)
                {
                    if (!Exists(uid) || !_containers.Remove(uid, container, force: true,
                            destination: center.Offset(original.Offset), localRotation: original.Rotation))
                        continue;
                    if (original.Anchored && !change.NewTile.IsEmpty)
                        _transform.AnchorEntity(uid);
                    if (TryComp<PhysicsComponent>(uid, out var body))
                        _physics.SetCanCollide(uid, true, body: body);
                }
                cover.Pools.Clear();
                QueueDel(holder);
                break;
            }
        }
    }
}
