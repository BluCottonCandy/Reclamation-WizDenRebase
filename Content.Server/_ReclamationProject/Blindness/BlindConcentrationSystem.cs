using Content.Server.Hands.Systems;
using Content.Server.Chat.Systems;
using Content.Shared._Misfits.Genetics.Abilities;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared._ReclamationProject.Blindness;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Timing;

namespace Content.Server._ReclamationProject.Blindness;

public sealed partial class BlindConcentrationSystem : EntitySystem
{
    private static readonly Robust.Shared.Prototypes.EntProtoId ReclamationActionBlindConcentrateId = "ReclamationActionBlindConcentrate";
    public const float WhisperRange = 7f;
    public const float SpeakingRange = 14f;
    [Dependency] private BlindAwarenessSystem _awareness = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private StorageSystem _storage = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<BlindConcentrationComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<BlindConcentrationComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BlindConcentrationComponent, BlindConcentrateActionEvent>(OnAction);
        SubscribeLocalEvent<BlindConcentrationComponent, BlindConcentrateDoAfterEvent>(OnFinished);
        SubscribeLocalEvent<BlindConcentrationComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<BlindConcentrationComponent, FocusEyesChangedEvent>(OnEyesChanged);
        SubscribeLocalEvent<BlindConcentrationComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<SensitiveHearingComponent, MapInitEvent>(OnSensitiveInit);
        SubscribeLocalEvent<SensitiveHearingComponent, ComponentShutdown>(OnSensitiveShutdown);
        SubscribeLocalEvent<LoudVoiceEvent>(OnLoudVoice);
    }

    private void OnInit(EntityUid uid, BlindConcentrationComponent comp, MapInitEvent args)
    {
        if (HasComp<SensitiveHearingComponent>(uid))
            EnableAutomaticFocus(uid, comp);
        else
            _actions.AddAction(uid, ref comp.Action, ReclamationActionBlindConcentrateId);
        // Exclusive loadouts delete the default bag and its contents later in this tick.
        // Wait for equipment selection to finish before creating the one starting blindfold.
        Timer.Spawn(0, () =>
        {
            if (TerminatingOrDeleted(uid) ||
                !TryComp<BlindConcentrationComponent>(uid, out var current) || current != comp)
                return;
            var blindfold = Spawn("ClothingEyesBlindfold", Transform(uid).Coordinates);
            if (!TryStoreBlindfold(uid, blindfold))
                _hands.TryPickupAnyHand(uid, blindfold, false, false, false);
        });
    }

    private void OnSensitiveInit(EntityUid uid, SensitiveHearingComponent component, MapInitEvent args)
    {
        if (TryComp<BlindConcentrationComponent>(uid, out var focus))
            EnableAutomaticFocus(uid, focus);
    }

    private void EnableAutomaticFocus(EntityUid uid, BlindConcentrationComponent focus)
    {
        CancelBar(focus);
        _actions.RemoveAction(focus.Action);
        focus.Action = null;
        if (focus.LastInterruption == null)
            focus.StartProgress = 1f;
        else if (!focus.Concentrating)
        {
            focus.StartProgress = focus.Progress(_timing.CurTime);
            focus.TransitionStart = _timing.CurTime;
        }
        focus.Concentrating = true;
        focus.OpenEyeRadiusMultiplier = 4f;
        focus.ClosedEyeBonus = _awareness.EyesClosed(uid);
        Dirty(uid, focus);
    }

    private void OnSensitiveShutdown(EntityUid uid, SensitiveHearingComponent component, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<BlindConcentrationComponent>(uid, out var focus))
            return;
        focus.OpenEyeRadiusMultiplier = BlindConcentrationComponent.DefaultOpenEyeRadiusMultiplier;
        Stop(uid, focus);
        _actions.AddAction(uid, ref focus.Action, ReclamationActionBlindConcentrateId);
    }

    public bool HasExtendedHearing(EntityUid uid)
    {
        return TryComp<BlindConcentrationComponent>(uid, out var focus) && focus.Concentrating &&
            !HasComp<DeafComponent>(uid) &&
            (focus.LastInterruption == null || !HasComp<SensitiveHearingComponent>(uid) || focus.Progress(_timing.CurTime) >= 1f);
    }

    private void OnLoudVoice(LoudVoiceEvent args)
    {
        var source = Transform(args.Source);
        var chat = EntityManager.System<ChatSystem>();
        var listeners = EntityQueryEnumerator<BlindConcentrationComponent, TransformComponent>();
        while (listeners.MoveNext(out var uid, out var focus, out var listener))
        {
            if (!focus.Concentrating || HasComp<DeafComponent>(uid) ||
                !source.Coordinates.TryDistance(EntityManager, listener.Coordinates, out var distance) ||
                distance > args.Range || !chat.SharesVoiceGrid(args.Source, uid))
                continue;

            if (!HasComp<SensitiveHearingComponent>(uid))
                Stop(uid, focus);
            focus.StartProgress = 0f;
            focus.LastInterruption = focus.TransitionStart = _timing.CurTime;
            Dirty(uid, focus);
        }
    }

    private bool TryStoreBlindfold(EntityUid uid, EntityUid blindfold)
    {
        var slots = _inventory.GetSlotEnumerator(uid, SlotFlags.BACK);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } bag || !TryComp<StorageComponent>(bag, out var storage))
                continue;
            if (storage.Container.Contains(blindfold) ||
                _storage.Insert(bag, blindfold, out _, null, storage, false, false))
                return true;
        }
        return false;
    }

    private void OnShutdown(EntityUid uid, BlindConcentrationComponent comp, ref ComponentShutdown args)
    {
        _doAfter.Cancel(comp.DoAfter);
        _actions.RemoveAction(comp.Action);
    }

    private void OnAction(EntityUid uid, BlindConcentrationComponent comp, BlindConcentrateActionEvent args)
    {
        if (args.Handled || args.Performer != uid || HasComp<SensitiveHearingComponent>(uid))
            return;
        args.Handled = true;
        if (comp.Concentrating)
        {
            Stop(uid, comp);
            return;
        }
        if (!TryComp<PermanentBlindnessComponent>(uid, out var trait) || trait.Blindness != 0 ||
            !_mob.IsAlive(uid))
            return;

        var progress = comp.Progress(_timing.CurTime);
        comp.ClosedEyeBonus = _awareness.EyesClosed(uid);
        if (!StartBar(uid, comp, progress))
            return;
        comp.StartProgress = progress;
        comp.TransitionStart = _timing.CurTime;
        comp.Concentrating = true;
        _actions.SetToggled(comp.Action, true);
        Dirty(uid, comp);
    }

    private bool StartBar(EntityUid uid, BlindConcentrationComponent comp, float progress)
    {
        var delay = TimeSpan.FromSeconds(Math.Max(0.1f, (1f - progress) * comp.BuildDuration));
        var doAfter = new DoAfterArgs(EntityManager, uid, delay, new BlindConcentrateDoAfterEvent(), uid)
        {
            BreakOnMove = true,
            MovementThreshold = 0.01f,
            NeedHand = false,
            Hidden = true,
            CancelDuplicate = false
        };
        if (!_doAfter.TryStartDoAfter(doAfter, out var id))
            return false;
        comp.DoAfter = id;
        return true;
    }

    private void OnEyesChanged(EntityUid uid, BlindConcentrationComponent comp, ref FocusEyesChangedEvent args)
    {
        if (!comp.Concentrating)
            return;
        var progress = comp.Progress(_timing.CurTime);
        CancelBar(comp);
        comp.StartProgress = progress;
        comp.TransitionStart = _timing.CurTime;
        comp.ClosedEyeBonus = _awareness.EyesClosed(uid);
        if (progress < 1f && !HasComp<SensitiveHearingComponent>(uid) && !StartBar(uid, comp, progress))
            Stop(uid, comp);
        Dirty(uid, comp);
    }

    private void OnFinished(EntityUid uid, BlindConcentrationComponent comp, BlindConcentrateDoAfterEvent args)
    {
        if (args.Handled || comp.DoAfter is not { } id || id.Index != args.DoAfter.Index)
            return;
        args.Handled = true;
        comp.DoAfter = null;
        if (args.Cancelled)
            Stop(uid, comp);
        // Fully concentrated perception persists until movement or toggling off.
    }

    private void OnMove(EntityUid uid, BlindConcentrationComponent comp, ref MoveEvent args)
    {
        if (comp.Concentrating && !args.OnlyRotation && !HasComp<SensitiveHearingComponent>(uid))
            Stop(uid, comp);
    }

    private void OnMobState(EntityUid uid, BlindConcentrationComponent comp, ref MobStateChangedEvent args)
    {
        if (!_mob.IsAlive(uid) && !HasComp<SensitiveHearingComponent>(uid))
            Stop(uid, comp);
    }

    private void Stop(EntityUid uid, BlindConcentrationComponent comp)
    {
        if (!comp.Concentrating)
            return;
        comp.StartProgress = comp.Progress(_timing.CurTime);
        comp.TransitionStart = _timing.CurTime;
        comp.Concentrating = false;
        CancelBar(comp);
        _actions.SetToggled(comp.Action, false);
        Dirty(uid, comp);
    }

    private void CancelBar(BlindConcentrationComponent comp)
    {
        var id = comp.DoAfter;
        comp.DoAfter = null;
        _doAfter.Cancel(id);
    }
}
