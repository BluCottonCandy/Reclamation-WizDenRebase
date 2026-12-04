using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Server.Resist;
using Content.Server.Popups;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.DoAfter;
using Content.Shared.Buckle.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Climbing.Events;
using Content.Shared.Carrying;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.ActionBlocker;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Throwing;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared._Misfits.Carrying;
using Content.Shared._Misfits.PowerArmor;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Server.GameObjects;

using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared._Misfits.Special;

namespace Content.Server.Carrying
{
    public sealed partial class CarryingSystem : EntitySystem
    {
        [Dependency] private SharedHandsSystem _hands = default!;
        [Dependency] private SharedVirtualItemSystem _virtualItemSystem = default!;
        [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
        [Dependency] private StandingStateSystem _standingState = default!;
        [Dependency] private ActionBlockerSystem _actionBlockerSystem = default!;
        [Dependency] private PullingSystem _pullingSystem = default!;
        [Dependency] private MobStateSystem _mobStateSystem = default!;
        [Dependency] private EscapeInventorySystem _escapeInventorySystem = default!;
        [Dependency] private PopupSystem _popupSystem = default!;
        [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
        [Dependency] private TransformSystem _transform = default!;
        [Dependency] private ChatSystem _chat = default!;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<CarriableComponent, GetVerbsEvent<AlternativeVerb>>(AddCarryVerb);
            SubscribeLocalEvent<CarryingComponent, RefreshMovementSpeedModifiersEvent>(OnCarrySpeed);
            SubscribeLocalEvent<BeingCarriedComponent, EntParentChangedMessage>(OnCarriedParentChanged);
            SubscribeLocalEvent<CarryingComponent, VirtualItemDeletedEvent>(OnVirtualItemDeleted);
            SubscribeLocalEvent<CarryingComponent, BeforeThrowEvent>(OnThrow);
            SubscribeLocalEvent<CarryingComponent, EntParentChangedMessage>(OnParentChanged);
            SubscribeLocalEvent<CarryingComponent, MobStateChangedEvent>(OnMobStateChanged);
            SubscribeLocalEvent<BeingCarriedComponent, InteractionAttemptEvent>(OnInteractionAttempt);
            SubscribeLocalEvent<BeingCarriedComponent, MoveInputEvent>(OnMoveInput);
            SubscribeLocalEvent<BeingCarriedComponent, UpdateCanMoveEvent>(OnMoveAttempt);
            SubscribeLocalEvent<BeingCarriedComponent, StandAttemptEvent>(OnStandAttempt);
            SubscribeLocalEvent<BeingCarriedComponent, GettingInteractedWithAttemptEvent>(OnInteractedWith);
            SubscribeLocalEvent<BeingCarriedComponent, PullAttemptEvent>(OnPullAttempt);
            SubscribeLocalEvent<BeingCarriedComponent, StartClimbEvent>(OnStartClimb);
            SubscribeLocalEvent<BeingCarriedComponent, BuckledEvent>(OnBuckled);
            SubscribeLocalEvent<CarriableComponent, CarryDoAfterEvent>(OnDoAfter);
        }

        private void AddCarryVerb(EntityUid uid, CarriableComponent component, GetVerbsEvent<AlternativeVerb> args)
        {
            if (!args.CanInteract || !args.CanAccess || !_mobStateSystem.IsAlive(args.User)
                || !CanCarry(args.User, uid, component)
                || HasComp<CarryingComponent>(args.User)
                || HasComp<BeingCarriedComponent>(args.User) || HasComp<BeingCarriedComponent>(args.Target)
                || args.User == args.Target)
                return;

            AlternativeVerb verb = new()
            {
                Act = () =>
                {
                    TryStartCarry(args.User, uid, component);
                },
                Text = Loc.GetString("carry-verb"),
                Priority = 2
            };
            args.Verbs.Add(verb);
        }

        /// <summary>
        /// Since the carried entity is stored as 2 virtual items, when deleted we want to drop them.
        /// </summary>
        private void OnVirtualItemDeleted(EntityUid uid, CarryingComponent component, VirtualItemDeletedEvent args)
        {
            if (component.Carried != args.BlockingEntity)
                return;

            DropCarried(uid, args.BlockingEntity);
        }

        /// <summary>
        /// Transfer the throw to the passenger when a hand holding them is used.
        /// </summary>
        private void OnThrow(EntityUid uid, CarryingComponent component, ref BeforeThrowEvent args)
        {
            if (!TryComp<VirtualItemComponent>(args.ItemUid, out var virtItem)
                || !HasComp<CarriableComponent>(virtItem.BlockingEntity))
                return;

            args.ItemUid = virtItem.BlockingEntity;

            var thrownName = Identity.Entity(args.ItemUid, EntityManager);
            _chat.TrySendInGameICMessage(uid,
                Loc.GetString("misfits-chat-carry-throw", ("victim", thrownName)),
                InGameICChatType.Emote,
                ChatTransmitRange.Normal,
                ignoreActionBlocker: true);

            args.ThrowSpeed *= Math.Clamp(MassRatio(uid, virtItem.BlockingEntity), 0.5f, 1.5f)
                            * StaminaRatio(uid, virtItem.BlockingEntity);
        }

        private void OnParentChanged(EntityUid uid, CarryingComponent component, ref EntParentChangedMessage args)
        {
            var xform = Transform(uid);
            if (xform.MapUid != args.OldMapId || xform.ParentUid == xform.GridUid)
                return;

            DropCarried(uid, component.Carried);
        }

        private void OnMobStateChanged(EntityUid uid, CarryingComponent component, MobStateChangedEvent args)
        {
            DropCarried(uid, component.Carried);
        }

        /// <summary>
        /// Only let the person being carried interact with their carrier and things on their person.
        /// </summary>
        private void OnInteractionAttempt(EntityUid uid, BeingCarriedComponent component, ref InteractionAttemptEvent args)
        {
            if (args.Target == null)
                return;

            var targetParent = Transform(args.Target.Value).ParentUid;

            if (args.Target.Value != component.Carrier && targetParent != component.Carrier && targetParent != uid)
                args.Cancelled = true;
        }

        /// <summary>
        /// Try to escape via the escape inventory system.
        /// </summary>
        private void OnMoveInput(EntityUid uid, BeingCarriedComponent component, ref MoveInputEvent args)
        {
            if (!TryComp<CanEscapeInventoryComponent>(uid, out var escape)
                || !args.HasDirectionalMovement)
                return;

            // Check if the victim is in any way incapacitated, and if not make an escape attempt.
            // Escape time scales with the inverse of a mass contest. Being lighter makes escape harder.
            if (_actionBlockerSystem.CanInteract(uid, component.Carrier))
            {
                var disadvantage = Math.Clamp(MassRatio(component.Carrier, uid), 0.5f, 1.5f);
                _escapeInventorySystem.AttemptEscape(uid, component.Carrier, escape, disadvantage);
            }
        }

        private void OnMoveAttempt(EntityUid uid, BeingCarriedComponent component, UpdateCanMoveEvent args)
        {
            args.Cancel();
        }

        private void OnStandAttempt(EntityUid uid, BeingCarriedComponent component, StandAttemptEvent args)
        {
            args.Cancel();
        }

        private void OnInteractedWith(EntityUid uid, BeingCarriedComponent component, ref GettingInteractedWithAttemptEvent args)
        {
            if (args.Uid != component.Carrier)
                args.Cancelled = true;
        }

        private void OnPullAttempt(EntityUid uid, BeingCarriedComponent component, PullAttemptEvent args)
        {
            args.Cancelled = true;
        }

        private void OnStartClimb(EntityUid uid, BeingCarriedComponent component, ref StartClimbEvent args)
        {
            DropCarried(component.Carrier, uid);
        }

        private void OnBuckled(EntityUid uid, BeingCarriedComponent component, ref BuckledEvent args)
        {
            DropCarried(component.Carrier, uid);
        }

        private void OnDoAfter(EntityUid uid, CarriableComponent component, CarryDoAfterEvent args)
        {
            if (component.Pickup != args.DoAfter.Id)
                return;
            component.Pickup = null;
            if (args.Handled || args.Cancelled)
                return;

            if (!TryCarry(args.Args.User, uid, component))
                return;
            args.Handled = true;
        }
        public bool TryStartCarry(EntityUid carrier, EntityUid carried, CarriableComponent? component = null)
        {
            if (!Resolve(carried, ref component, false) || !CanCarry(carrier, carried, component))
                return false;

            var length = TimeSpan.FromSeconds(component.PickupDuration
                        * Math.Clamp(MassRatio(carried, carrier), 0.01f, 2f)
                        * StaminaRatio(carrier, carried)
                        * (_standingState.IsDown(carried) ? 0.5f : 1));


            var ev = new CarryDoAfterEvent();
            var args = new DoAfterArgs(EntityManager, carrier, length, ev, carried, target: carried)
            {
                BreakOnMove = true,
                NeedHand = true
            };

            if (!_doAfterSystem.TryStartDoAfter(args, out component.Pickup))
                return false;

            // Show a popup to the person getting picked up
            _popupSystem.PopupEntity(Loc.GetString("carry-started", ("carrier", carrier)), carried, carried);
            return true;
        }

        private bool Carry(EntityUid carrier, EntityUid carried, CarriableComponent target)
        {
            if (TryComp<PullableComponent>(carried, out var pullable))
                _pullingSystem.TryStopPull(carried, pullable);

            for (var hand = 0; hand < target.FreeHandsRequired; hand++)
            {
                if (_virtualItemSystem.TrySpawnVirtualItemInHand(carried, carrier))
                    continue;
                _virtualItemSystem.DeleteInHandsMatching(carrier, carried);
                return false;
            }

            _transform.SetCoordinates(carried, new Robust.Shared.Map.EntityCoordinates(carrier, Vector2.Zero));
            EnsureComp<CarryingComponent>(carrier).Carried = carried;
            var carriedComp = EnsureComp<BeingCarriedComponent>(carried);
            carriedComp.Carrier = carrier;
            carriedComp.WasStanding = !_standingState.IsDown(carried);
            _standingState.Down(carried, playSound: false, dropHeldItems: false);
            _movementSpeed.RefreshMovementSpeedModifiers(carrier);

            var carriedName = Identity.Entity(carried, EntityManager);
            _chat.TrySendInGameICMessage(carrier, Loc.GetString("misfits-chat-carry-pickup", ("carried", carriedName)),
                InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);

            _actionBlockerSystem.UpdateCanMove(carried);
            return true;
        }

        public bool TryCarry(EntityUid carrier, EntityUid toCarry, CarriableComponent? carriedComp = null)
        {
            return Resolve(toCarry, ref carriedComp, false) && CanCarry(carrier, toCarry, carriedComp)
                && Carry(carrier, toCarry, carriedComp);
        }

        public void DropCarried(EntityUid carrier, EntityUid carried)
        {
            if (!TryComp<BeingCarriedComponent>(carried, out var passenger) || passenger.Carrier != carrier)
                return;
            if (_mobStateSystem.IsAlive(carrier))
            {
                var dropName = Identity.Entity(carried, EntityManager);
                _chat.TrySendInGameICMessage(carrier, Loc.GetString("misfits-chat-carry-drop", ("carried", dropName)),
                    InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
            }

            RemComp<CarryingComponent>(carrier); // get rid of this first so we don't recursively fire that event
            RemComp<BeingCarriedComponent>(carried);
            _actionBlockerSystem.UpdateCanMove(carried);
            _virtualItemSystem.DeleteInHandsMatching(carrier, carried);
            if (Transform(carried).ParentUid == carrier)
                _transform.AttachToGridOrMap(carried);
            if (passenger.WasStanding)
                _standingState.Stand(carried);
            _movementSpeed.RefreshMovementSpeedModifiers(carrier);
        }

        private void OnCarrySpeed(EntityUid carrier, CarryingComponent component, RefreshMovementSpeedModifiersEvent args)
        {
            if (HasComp<CanFiremanCarryComponent>(carrier))
                return;
            var ratio = MassRatio(carrier, component.Carried);
            var modifier = Math.Max(0.1f, 1f - 0.15f / (ratio * ratio));
            args.ModifySpeed(modifier * EntityManager.System<SharedSpecialSystem>().GetCarryPullSpeedMultiplier(carrier));
        }

        private float MassRatio(EntityUid a, EntityUid b)
        {
            return TryComp<PhysicsComponent>(a, out var source) && TryComp<PhysicsComponent>(b, out var target) &&
                source.Mass > 0 && target.Mass > 0 ? source.Mass / target.Mass : 1f;
        }

        private float StaminaRatio(EntityUid a, EntityUid b)
        {
            if (!TryComp<StaminaComponent>(a, out var source) || !TryComp<StaminaComponent>(b, out var target))
                return 1f;
            static float Available(StaminaComponent stamina) =>
                1 - Math.Clamp(stamina.StaminaDamage / Math.Max(1f, stamina.CritThreshold), 0f, 0.25f);
            return Available(source) / Available(target);
        }

        public bool CanCarry(EntityUid carrier, EntityUid carried, CarriableComponent? carriedComp = null)
        {
            if (!Resolve(carried, ref carriedComp, false)
                || carriedComp.Pickup != null
                || carrier == carried || HasComp<CarryingComponent>(carrier) || HasComp<CarryingComponent>(carried)
                || !_mobStateSystem.IsAlive(carrier) || HasComp<ItemComponent>(carrier)
                || MassRatio(carried, carrier) > 2f
                || TryComp<BuckleComponent>(carried, out var buckle) && buckle.Buckled
                || !EntityManager.System<Content.Shared.Interaction.SharedInteractionSystem>().InRangeUnobstructed(carrier, carried)
                || !HasComp<MapGridComponent>(Transform(carrier).ParentUid)
                || HasComp<BeingCarriedComponent>(carrier)
                || HasComp<BeingCarriedComponent>(carried)
                || !TryComp<HandsComponent>(carrier, out var hands)
                || _hands.GetEmptyHandCount((carrier, hands)) < carriedComp.FreeHandsRequired)
                return false;

            // #Misfits Change Add: Power armor wearers can only be picked up by other power armor wearers.
            if (HasComp<PowerArmorWornComponent>(carried) && !HasComp<PowerArmorWornComponent>(carrier))
                return false;

            return true;
        }

        private void OnCarriedParentChanged(EntityUid carried, BeingCarriedComponent passenger, ref EntParentChangedMessage args)
        {
            if (Transform(carried).ParentUid != passenger.Carrier)
                DropCarried(passenger.Carrier, carried);
        }
    }
}
