// #Misfits Change - Ported from Delta-V chronic pain system
using Content.Shared._Misfits.ChronicPain.Components;
using JetBrains.Annotations;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._Misfits.ChronicPain.EntitySystems;

/// <summary>
///     Tracks when medication suppresses chronic pain.
///     The client owns the overlay and the server sends symptoms to the affected player.
/// </summary>
public abstract partial class SharedChronicPainSystem : EntitySystem
{
    [Dependency] protected IGameTiming Timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ChronicPainComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ChronicPainComponent, ComponentInit>(OnChronicPainInit);
        SubscribeLocalEvent<ChronicPainComponent, ComponentShutdown>(OnChronicPainShutdown);
        SubscribeLocalEvent<ChronicPainComponent, LocalPlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<ChronicPainComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);
    }

    /// <summary>
    ///     Returns true if the entity's chronic pain is currently suppressed (e.g. by medication).
    /// </summary>
    [PublicAPI]
    public bool IsChronicPainSuppressed(Entity<ChronicPainComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return true; // No component = no pain = suppressed

        return Timing.CurTime < entity.Comp.SuppressionEndTime;
    }

    /// <summary>
    ///     Suppresses chronic pain for a given duration. If no duration is given, uses DefaultSuppressionTime.
    /// </summary>
    [PublicAPI]
    public bool TrySuppressChronicPain(Entity<ChronicPainComponent?> entity, TimeSpan? duration)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return true;

        if (!duration.HasValue)
            duration = entity.Comp.DefaultSuppressionTime;

        entity.Comp.SuppressionEndTime = Timing.CurTime + duration.Value;
        Dirty(entity.Owner, entity.Comp);
        return true;
    }

    protected void OnMapInit(Entity<ChronicPainComponent> entity, ref MapInitEvent args)
    {
        entity.Comp.NextUpdateTime = Timing.CurTime;
        entity.Comp.NextPopupTime = Timing.CurTime;
    }

    protected virtual void OnChronicPainInit(Entity<ChronicPainComponent> entity, ref ComponentInit args)
    {
        // Give the player a grace period before they need medication
        if (TrySuppressChronicPain((entity.Owner, entity.Comp), entity.Comp.DefaultSuppressionTimeOnInit))
            entity.Comp.NextUpdateTime = Timing.CurTime + entity.Comp.DefaultSuppressionTimeOnInit;
    }

    protected virtual void OnChronicPainShutdown(Entity<ChronicPainComponent> entity, ref ComponentShutdown args)
    {
        // Overridden in client to clean up overlay
    }

    protected virtual void OnPlayerAttached(Entity<ChronicPainComponent> entity, ref LocalPlayerAttachedEvent args)
    {
        // Overridden in client to show/hide overlay
    }

    protected virtual void OnPlayerDetached(Entity<ChronicPainComponent> entity, ref LocalPlayerDetachedEvent args)
    {
        // Overridden in client to remove overlay
    }

}
