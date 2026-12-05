using Content.Shared.Construction;
using Robust.Shared.Prototypes;

namespace Content.Shared._ReclamationProject.Construction;

[DataDefinition]
public sealed partial class WendoverWallNodeEntity : IGraphNodeEntity
{
    [DataField(required: true)]
    public EntProtoId Station;

    [DataField(required: true)]
    public EntProtoId Wendover;

    public string GetId(EntityUid? uid, EntityUid? userUid, GraphNodeEntityArgs args)
    {
        var location = uid ?? userUid;
        if (location is { } entity &&
            args.EntityManager.TryGetComponent<TransformComponent>(entity, out var transform) &&
            transform.MapUid is { } map && args.EntityManager.HasComponent<WendoverMapComponent>(map))
            return Wendover;

        return Station;
    }
}
