using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.PowerCell;
using Content.Shared.Interaction.Events;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Audio.Systems;

namespace Content.Shared.Medical.HealthAnalyzer;

public abstract partial class HealthAnalyzerSystem : EntitySystem
{
    [Dependency] private PowerCellSystem _cells = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;

    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery;
    [Dependency] private EntityQuery<UnrevivableComponent> _unrevivableQuery;

    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<HealthAnalyzerComponent> analyzer, ref UseInHandEvent args)
    {
        if (args.Handled || !analyzer.Comp.SelfScanOnUse || !CanScan(analyzer, args.User))
            return;

        args.Handled = true;
        var completed = new HealthAssessmentCompletedEvent(args.User, args.User);
        RaiseLocalEvent(analyzer.Owner, ref completed);
    }

    public bool CanScan(Entity<HealthAnalyzerComponent> analyzer, EntityUid? user = null) =>
        !analyzer.Comp.RequiresPower || _cells.HasDrawCharge(analyzer.Owner, user, predicted: true);

    /// <summary>
    /// Trigger the doafter for scanning.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnAfterInteract(Entity<HealthAnalyzerComponent> analyzer, ref AfterInteractEvent args)
    {
        if (args.Target == null || !args.CanReach || !_mobStateQuery.HasComp(args.Target.Value))
            return;

        if (!CanScan(analyzer, args.User))
            return;

        _audio.PlayPredicted(analyzer.Comp.ScanningBeginSound, analyzer, args.User);

        var doAfterCancelled = !_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, analyzer.Comp.ScanDelay, new HealthAnalyzerDoAfterEvent(), analyzer, target: args.Target, used: analyzer)
        {
            NeedHand = true,
            BreakOnMove = true,
        });

        if (args.Target == args.User || doAfterCancelled || analyzer.Comp.Silent)
            return;

        var msg = Loc.GetString("health-analyzer-popup-scan-target", ("user", Identity.Entity(args.User, EntityManager)));
        _popup.PopupEntity(msg, args.Target.Value, args.Target.Value, PopupType.Medium);
    }

    [SubscribeLocalEvent]
    private void OnDoAfter(Entity<HealthAnalyzerComponent> analyzer, ref HealthAnalyzerDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target == null || Deleted(args.Target.Value))
            return;

        if (!analyzer.Comp.Silent)
            _audio.PlayPredicted(analyzer.Comp.ScanningEndSound, analyzer, args.User);

        var completed = new HealthAssessmentCompletedEvent(args.User, args.Target.Value);
        RaiseLocalEvent(analyzer.Owner, ref completed);
        args.Handled = true;
    }

    /// <summary>
    /// Creates a HealthAnalyzerState based on the current state of an entity.
    /// </summary>
    /// <param name="target">The entity being scanned.</param>
    /// <param name="scanMode">Whether the analyzer is still scanning.</param>
    /// <returns>Returns a <see cref="HealthAnalyzerUiState"/> without a valid temperature.</returns>
    public virtual HealthAnalyzerUiState GetHealthAnalyzerUiState(EntityUid? target, bool scanMode)
    {
        if (!target.HasValue || Deleted(target.Value))
            return new HealthAnalyzerUiState();

        var entity = target.Value;
        var bloodAmount = float.NaN;
        var bleeding = false;
        var unrevivable = false;

        if (_bloodstreamQuery.TryComp(entity, out var bloodstream) &&
            _solutionContainer.ResolveSolution(entity, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out _))
        {
            bloodAmount = _bloodstream.GetBloodLevel(entity);
            bleeding = bloodstream.BleedAmount > 0;
        }

        if (_unrevivableQuery.TryComp(entity, out var unrevivableComp) && unrevivableComp.Analyzable)
            unrevivable = true;

        return new HealthAnalyzerUiState(
            GetNetEntity(entity),
            float.NaN,
            bloodAmount,
            scanMode,
            bleeding,
            unrevivable
        );
    }

}

[ByRefEvent]
public readonly record struct HealthAssessmentCompletedEvent(EntityUid User, EntityUid Patient);
