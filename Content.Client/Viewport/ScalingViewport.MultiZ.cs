// Origin: ColonialMarinesUniverse (AU-14) — Multi Z system
// Ported to misfits-14
// #Cythisiax Ported — Multi-Z viewport rendering
//
// Main-viewport multi-pass approach matching CMU's RenderZLevelPasses.
// Each Z-level renders through the main viewport's full pipeline (entities,
// FOV, lights all work). Lowest level renders first with clear to black,
// higher levels render without clearing so empty space reveals the level below.

using Content.Shared._MultiZ;
using Content.Shared._MultiZ.Core;
using Content.Shared._MultiZ.Core.Components;
using Content.Shared._MultiZ.Core.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client.Viewport;

public sealed partial class ScalingViewport
{

    private IRenderTexture? _mzBlurBuffer;

    private bool TryRenderLowerLevel()
    {
        if (_viewport == null || _eye == null)
            return false;

        if (!_cfg.GetCVar(MZCVars.Enabled) || !_cfg.GetCVar(MZCVars.RenderEnabled))
            return false;

        var playerManager = IoCManager.Resolve<IPlayerManager>();
        var player = playerManager.LocalSession?.AttachedEntity;
        if (player == null)
            return false;

        if (!_entityManager.TryGetComponent<TransformComponent>(player, out var xform))
            return false;

        if (xform.MapUid is not { } mapUid)
            return false;

        if (!_entityManager.TryGetComponent<MZMapComponent>(mapUid, out var zMap))
            return false;

        var zSystem = _entityManager.System<MZSharedSystem>();
        var eye = _eye;

        // Only empty sky/observation layers should replace the normal viewport
        // render with a lower-level pass. Normal maps need the stock render path.
        if (!zSystem.TryMapDown((mapUid, zMap), out var belowMap) || HasRenderableGrids(mapUid))
            return false;

        if (!_entityManager.TryGetComponent<MapComponent>(belowMap.Value, out var belowMC))
            return false;

        var savedEye = _viewport.Eye;

        // Pass 1: render the below map with a plain eye so the upper sky layer
        // cannot blank it out through FOV / lighting state.
        var belowCoords = new MapCoordinates(eye.Position.Position, belowMC.MapId);
        var altitudeZoom = MathF.Max(_cfg.GetCVar(MZCVars.SkyAltitudeZoom), 1f);
        var previousClearColor = _viewport.ClearColor;
        try
        {
            _viewport.Eye = CloneEye(eye, belowCoords, drawFov: false, drawLight: true, zoomMultiplier: altitudeZoom);
            _viewport.ClearColor = Color.Black;
            _viewport.Render();
            _mzBlurBuffer ??= _clyde.CreateRenderTarget(_viewport.RenderTarget.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "multiz-sky-blur-buffer");
            _clyde.BlurRenderTarget(_viewport, _viewport.RenderTarget, _mzBlurBuffer, eye, 10f);
        }
        finally
        {
            _viewport.Eye = savedEye;
            _viewport.ClearColor = previousClearColor;
        }
        return true;
    }

    private static Robust.Shared.Graphics.Eye CloneEye(
        IEye source,
        MapCoordinates position,
        bool drawFov,
        bool drawLight,
        float zoomMultiplier = 1f)
    {
        return new Robust.Shared.Graphics.Eye
        {
            Position = position,
            Rotation = source.Rotation,
            Scale = source.Scale,
            Zoom = source.Zoom * zoomMultiplier,
            Offset = source.Offset,
            DrawFov = drawFov,
            DrawLight = drawLight,
        };
    }

    private bool HasRenderableGrids(EntityUid mapUid)
    {
        var query = _entityManager.EntityQueryEnumerator<TransformComponent, MapGridComponent>();
        while (query.MoveNext(out _, out var xform, out _))
        {
            if (xform.MapUid == mapUid)
                return true;
        }

        return false;
    }
}
