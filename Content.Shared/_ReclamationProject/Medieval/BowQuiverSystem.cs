using Content.Shared._ReclamationProject.Pack;
using Robust.Shared.Prototypes;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Verbs;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._ReclamationProject.Medieval;

[RegisterComponent]
public sealed partial class QuiverFedBowComponent : Component;

[RegisterComponent]
public sealed partial class BowQuiverComponent : Component;

/// <summary>Transfer an actual arrow from worn storage when a bow needs one.</summary>
public sealed partial class BowQuiverSystem : EntitySystem
{
    private static readonly ProtoId<TagPrototype> ArrowTag = "Arrow";

    [Dependency] private ItemToggleSystem _toggles = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private TagSystem _tags = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<BowQuiverComponent, GetVerbsEvent<AlternativeVerb>>(OnMagnetVerbs);
        SubscribeLocalEvent<QuiverFedBowComponent, AttemptShootEvent>(OnAttempt, after: [typeof(GunAgilityRequirementSystem)]);
        SubscribeLocalEvent<QuiverFedBowComponent, GunShotEvent>(OnShot, after: [typeof(CrossbowSystem)]);
    }

    private void OnMagnetVerbs(Entity<BowQuiverComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp<ItemToggleComponent>(ent, out var toggle))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(toggle.Activated ? toggle.VerbToggleOff : toggle.VerbToggleOn),
            Act = () => _toggles.Toggle((ent.Owner, toggle), user, predicted: toggle.Predictable),
        });
    }

    private void OnAttempt(Entity<QuiverFedBowComponent> bow, ref AttemptShootEvent args)
    {
        if (!args.Cancelled)
            TryNock(bow.Owner, args.User);
    }

    private void OnShot(Entity<QuiverFedBowComponent> bow, ref GunShotEvent args) => TryNock(bow.Owner, args.User, onlyWhenEmpty: false);

    public void TryNock(EntityUid bow, EntityUid user, bool onlyWhenEmpty = true)
    {
        if (!HasComp<QuiverFedBowComponent>(bow) || !TryComp<InventoryComponent>(user, out var inventory) ||
            TryComp<CrossbowComponent>(bow, out var crossbow) && !crossbow.Spanned)
            return;

        ItemSlot? slot = null;
        if (TryComp<ItemSlotsComponent>(bow, out var slots))
            _slots.TryGetSlot((bow, slots), "projectiles", out slot);
        TryComp<BallisticAmmoProviderComponent>(bow, out var magazine);
        if (slot != null ? slot.HasItem : magazine == null || _guns.IsFull((bow, magazine)) ||
            onlyWhenEmpty && _guns.GetAmmoCount(bow) > 0)
            return;

        var equipment = _inventory.GetSlotEnumerator((user, inventory));
        while (equipment.MoveNext(out var container))
        {
            if (container.ContainedEntity is not {} quiver || !HasComp<BowQuiverComponent>(quiver) ||
                !TryComp<StorageComponent>(quiver, out var storage))
                continue;
            foreach (var arrow in storage.Container.ContainedEntities)
            {
                if (!HasComp<AmmoComponent>(arrow) || !_tags.HasTag(arrow, ArrowTag))
                    continue;

                if (slot != null ? _slots.TryInsert(bow, slot, arrow, user) : _guns.TryBallisticInsert((bow, magazine!), arrow, user))
                    return;
            }
        }
    }
}
