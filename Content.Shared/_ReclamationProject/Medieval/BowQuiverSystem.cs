using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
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
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly TagSystem _tags = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<QuiverFedBowComponent, AttemptShootEvent>(OnAttempt);
        SubscribeLocalEvent<QuiverFedBowComponent, GunShotEvent>(OnShot);
    }

    private void OnAttempt(Entity<QuiverFedBowComponent> bow, ref AttemptShootEvent args)
    {
        if (!args.Cancelled)
            TryNock(bow.Owner, args.User);
    }

    private void OnShot(Entity<QuiverFedBowComponent> bow, ref GunShotEvent args) => TryNock(bow.Owner, args.User);

    private void TryNock(EntityUid bow, EntityUid user)
    {
        if (!_slots.TryGetSlot(bow, "projectiles", out var slot) || slot.HasItem || !TryComp<InventoryComponent>(user, out var inventory))
            return;
        var equipment = _inventory.GetSlotEnumerator((user, inventory));
        while (equipment.MoveNext(out var container))
        {
            if (container.ContainedEntity is not {} quiver || !HasComp<BowQuiverComponent>(quiver) ||
                !TryComp<StorageComponent>(quiver, out var storage))
                continue;
            foreach (var arrow in storage.Container.ContainedEntities)
            {
                if (HasComp<AmmoComponent>(arrow) && _tags.HasTag(arrow, "Arrow") && _slots.TryInsert(bow, slot, arrow, user))
                    return;
            }
        }
    }
}
