using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Timing;

namespace Content.Shared.Chemistry.EntitySystems;

public sealed partial class SolutionRegenerationSystem : EntitySystem
{
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SolutionRegenerationComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SolutionRegenerationComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SolutionRegenerationComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SolutionRegenerationComponent, SolutionChangedEvent>(OnSolutionChanged);
    }

    private void OnMapInit(Entity<SolutionRegenerationComponent> ent, ref MapInitEvent args)
    {
        // The transient timer marker belongs to running maps only.
        RefreshActivity(ent);
        if (ent.Comp.RefillOnDrain)
            return;

        ent.Comp.NextRegenTime = _timing.CurTime + ent.Comp.Duration;

        Dirty(ent);
    }

    private void OnStartup(Entity<SolutionRegenerationComponent> ent, ref ComponentStartup args)
    {
        if (MetaData(ent.Owner).EntityLifeStage == EntityLifeStage.MapInitialized)
            RefreshActivity(ent);
    }

    private void RefreshActivity(Entity<SolutionRegenerationComponent> ent)
    {
        if (!ent.Comp.RefillOnDrain)
            EnsureComp<ActiveSolutionRegenerationComponent>(ent);
        else if (TryComp<SolutionComponent>(ent, out var solution))
            RefreshRefill(ent, solution);
    }

    private void OnShutdown(Entity<SolutionRegenerationComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<ActiveSolutionRegenerationComponent>(ent);
    }

    private void OnSolutionChanged(Entity<SolutionRegenerationComponent> ent, ref SolutionChangedEvent args)
    {
        if (ent.Comp.RefillOnDrain && ent.Owner == args.Solution.Owner &&
            MetaData(ent.Owner).EntityLifeStage == EntityLifeStage.MapInitialized)
            RefreshRefill(ent, args.Solution.Comp);
    }

    private void RefreshRefill(Entity<SolutionRegenerationComponent> ent, SolutionComponent solution)
    {
        if (solution.Solution.AvailableVolume <= 0)
        {
            RemCompDeferred<ActiveSolutionRegenerationComponent>(ent);
            return;
        }

        if (EnsureComp<ActiveSolutionRegenerationComponent>(ent, out _))
            return;

        if (ent.Comp.NextRegenTime <= _timing.CurTime)
        {
            ent.Comp.NextRegenTime = _timing.CurTime + ent.Comp.Duration;
            Dirty(ent);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveSolutionRegenerationComponent, SolutionRegenerationComponent, SolutionComponent>();
        while (query.MoveNext(out var uid, out _, out var regen, out var solution))
        {
            if (_timing.CurTime < regen.NextRegenTime)
                continue;

            // timer ignores if its full, it's just a fixed cycle
            regen.NextRegenTime += regen.Duration;
            // Needs to be networked and dirtied so that the client can reroll it during prediction
            Dirty(uid, regen);
            var amount = FixedPoint2.Min(solution.Solution.AvailableVolume, regen.Generated.Volume);
            if (amount <= FixedPoint2.Zero)
                continue;

            // Don't bother cloning and splitting if adding the whole thing
            var generated = amount == regen.Generated.Volume
                ? regen.Generated
                : regen.Generated.Clone().SplitSolution(amount);

            _solutionContainer.TryAddSolution((uid, solution), generated);
        }
    }
}
