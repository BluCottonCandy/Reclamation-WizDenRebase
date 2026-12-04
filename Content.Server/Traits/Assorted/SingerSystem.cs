using Content.Server.Instruments;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage.Events;
using Content.Shared.Instruments;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Player;

namespace Content.Server.Traits.Assorted;

public sealed partial class SingerSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private InstrumentSystem _instrument = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SingerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<SingerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SingerComponent, SingActionEvent>(OnSing);
        SubscribeLocalEvent<SingerComponent, BeforeForceSayEvent>((uid, _, _) => Stop(uid));
        SubscribeLocalEvent<SingerComponent, PlayerDetachedEvent>((uid, _, _) => Stop(uid));
        SubscribeLocalEvent<SingerComponent, StunnedEvent>((Entity<SingerComponent> ent, ref StunnedEvent _) => Stop(ent));
        SubscribeLocalEvent<SingerComponent, KnockedDownEvent>((Entity<SingerComponent> ent, ref KnockedDownEvent _) => Stop(ent));
        SubscribeLocalEvent<SingerComponent, SleepStateChangedEvent>((Entity<SingerComponent> ent, ref SleepStateChangedEvent ev) =>
        {
            if (ev.FellAsleep)
                Stop(ent);
        });
        SubscribeLocalEvent<SingerComponent, MobStateChangedEvent>((uid, _, ev) =>
        {
            if (ev.NewMobState != MobState.Alive)
                Stop(uid);
        });
    }

    private void OnStartup(Entity<SingerComponent> ent, ref ComponentStartup args)
    {
        var voice = EnsureComp<InstrumentComponent>(ent);
        _instrument.SetInstrumentProgram(ent, voice, 52, 0);
        _ui.SetUi((ent, EnsureComp<UserInterfaceComponent>(ent)), InstrumentUiKey.Key,
            new InterfaceData("InstrumentBoundUserInterface", requireInputValidation: false));
        _actions.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionPrototype);
    }

    private void OnShutdown(Entity<SingerComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Comp.Action);
        Stop(ent);
    }

    private void OnSing(Entity<SingerComponent> ent, ref SingActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner)
            return;
        args.Handled = true;
        if (!_blocker.CanSpeak(ent))
        {
            _popup.PopupEntity(Loc.GetString("no-sing-while-no-speak"), ent, ent);
            return;
        }
        _instrument.ToggleInstrumentUi(ent, ent);
    }

    private void Stop(EntityUid uid) => _ui.CloseUi(uid, InstrumentUiKey.Key, uid);
}
