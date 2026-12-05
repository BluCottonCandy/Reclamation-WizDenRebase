using Content.Server._ReclamationProject.Supplies;
using Content.Server._Misfits.Trade; // #Misfits Add — NcContractRosterComponent
using Content.Shared._Misfits.Trade; // #Misfits Add — NcTierProgressComponent, TierRosterEntry
using Content.Shared._NC.Trade;
using Content.Shared.Stacks;
using Robust.Shared.Containers;


namespace Content.Server._NC.Trade;

public sealed partial class StoreStructuredSystem : EntitySystem
{
    public void UpdateDynamicState(EntityUid uid, NcStoreComponent comp, EntityUid user)
    {
        var session = new ShoppingSession(uid, user);
        if (!_sessions.TryGetValue(session, out var scratch) || !scratch.ClientReady || !_ui.IsUiOpen(uid, NcStoreUiKey.Key, user))
            return;

        var supplyVendor = HasComp<FactionSupplyVendorComponent>(uid);
        var supplies = EntityManager.System<FactionSupplySystem>();
        EntityUid? crateUid = null;
        if (supplyVendor ? supplies.TryGetPulledCrate(user, out var pulledCrate) : _logic.TryGetPulledClosedCrate(user, out pulledCrate))
            crateUid = pulledCrate;

        UpdateStoreWatch(session, scratch, crateUid);
        var hasBuyTab = false;
        var hasSellTab = false;
        foreach (var l in comp.Listings)
        {
            if (l.Mode == StoreMode.Buy)
                hasBuyTab = true;
            else if (l.Mode == StoreMode.Sell)
                hasSellTab = true;
            if (hasBuyTab && hasSellTab)
                break;
        }

        var hasContractsTab = comp.ContractPresets.Count > 0;

        var needUserSnap = hasContractsTab;
        if (!needUserSnap && comp.CurrencyWhitelist.Count > 0)
            needUserSnap = true;
        if (!needUserSnap)
        {
            foreach (var l in comp.Listings)
                if (!string.IsNullOrWhiteSpace(l.ProductEntity))
                {
                    needUserSnap = true;
                    break;
                }
        }

        var needCrateScan = !supplyVendor && crateUid != null && (hasSellTab || hasContractsTab);

        NcInventorySnapshot? userSnap = null;
        NcInventorySnapshot? crateSnap = null;

        if (needUserSnap)
        {
            _inventory.ScanInventory(user, _deepUserItemsScratch, _userSnapScratch);
            userSnap = _userSnapScratch;
        }

        if (needCrateScan && crateUid is { } crateEntity)
        {
            if (hasContractsTab)
            {
                _inventory.ScanInventory(crateEntity, _deepCrateItemsScratch, _crateSnapScratch);
                crateSnap = _crateSnapScratch;
            }
            else
                _inventory.ScanInventoryItems(crateEntity, _deepCrateItemsScratch);
        }

        var buf = scratch.GetWriteBuffer();

        buf.Clear();

        if (userSnap != null)
        {
            foreach (var cur in comp.CurrencyWhitelist)
            {
                if (string.IsNullOrWhiteSpace(cur))
                    continue;
                buf.BalancesByCurrency[cur] = FactionSupplySystem.IsCurrency(cur)
                    ? EntityManager.System<FactionSupplySystem>().Balance(cur)
                    : userSnap.StackTypeCounts.TryGetValue(cur, out var b) ? b : 0;
            }
        }

        foreach (var l in comp.Listings)
        {
            if (string.IsNullOrWhiteSpace(l.Id))
                continue;
            if (l.Mode == StoreMode.Buy && !scratch.ShouldSendBuyDynamicFor(l.Id))
                continue;

            if (l.RemainingCount != -1)
                buf.RemainingById[l.Id] = l.RemainingCount;

            if (userSnap != null && !string.IsNullOrWhiteSpace(l.ProductEntity))
            {
                var owned = _inventory.GetOwnedFromSnapshot(userSnap, l.ProductEntity, l.MatchMode);
                if (owned > 0)
                    buf.OwnedById[l.Id] = owned;
            }
        }

        if (supplyVendor)
        {
            foreach (var listing in comp.Listings)
            {
                if (listing.Mode != StoreMode.Sell || !FactionSupplySystem.IsCrateProduct(listing.ProductEntity)) continue;
                var offered = supplies.GetRedeemableCrate(user, uid, listing.ProductEntity);
                buf.OwnedById[listing.Id] = offered != null ? 1 : 0;
                if (crateUid != null && offered == crateUid)
                {
                    buf.CrateUnitsById[listing.Id] = 1;
                    foreach (var cur in comp.CurrencyWhitelist)
                        if (FactionSupplySystem.IsCurrency(cur)) buf.CrateTotals[cur] = Math.Min(supplies.GetCrateReward(crateUid.Value), FactionSupplySystem.Capacity - supplies.Balance(cur));
                }
            }
        }
        if (hasSellTab && needCrateScan && crateUid is { } crate)
        {
            var plan = _logic.ComputeMassSellPlanFromCachedItems(comp, crate, _deepCrateItemsScratch, user);
            foreach (var kvp in plan.UnitsByListingId)
                if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value > 0)
                    buf.CrateUnitsById[kvp.Key] = kvp.Value;
            foreach (var kvp in plan.IncomeByCurrency)
                if (!string.IsNullOrWhiteSpace(kvp.Key) && kvp.Value > 0)
                    buf.CrateTotals[kvp.Key] = kvp.Value;
        }

        // #Misfits Add — retrieve player's unlocked tiers for locking contracts on the client
        // #Misfits Fix — snapshot the set so the StoreDynamicState doesn't hold a mutable reference
        HashSet<string>? unlockedTiers = null;
        if (hasContractsTab && TryComp(user, out NcTierProgressComponent? tp))
            unlockedTiers = new HashSet<string>(tp.GetUnlockedTiers(comp.ContractTierProfile));

        if (hasContractsTab && comp.Contracts.Count > 0)
        {
            foreach (var c in comp.Contracts.Values)
            {
                var cd = MapContractToClient(c, user, userSnap, crateSnap);
                // #Misfits Add — lock contract if this tier is not yet unlocked by the player
                if (!IsTierUnlocked(user, comp.ContractTierProfile, c.Difficulty))
                    cd.Locked = true;
                buf.Contracts.Add(cd);
            }
        }

        var stateUnlockedTiers = unlockedTiers ?? new HashSet<string>
        {
            NcTierProgressComponent.GetEntryTier(comp.ContractTierProfile)
        };

        if (scratch.EqualsLast(
                buf,
                scratch.CatalogRevision,
                hasBuyTab,
                hasSellTab,
                hasContractsTab,
                comp.ContractTierProfile,
                stateUnlockedTiers))
            return;

        comp.UiRevision = unchecked(comp.UiRevision + 1);

        // #Misfits Add — gather Hall of Fame roster from vendor component
        var roster = TryComp(uid, out NcContractRosterComponent? rosterComp)
            ? rosterComp.GetSnapshot()
            : new List<TierRosterEntry>();

        _ui.ServerSendUiMessage(
            uid,
            NcStoreUiKey.Key,
            new StoreDynamicState(
                comp.UiRevision,
                scratch.CatalogRevision,
                buf.BalancesByCurrency,
                buf.RemainingById,
                buf.OwnedById,
                buf.CrateUnitsById,
                buf.CrateTotals,
                buf.Contracts,
                hasBuyTab,
                hasSellTab,
                hasContractsTab,
                // #Misfits Add — tier progression data for the client
                comp.ContractTierProfile,
                stateUnlockedTiers,
                roster
            ), user
        );

        scratch.Commit(
            scratch.CatalogRevision,
            hasBuyTab,
            hasSellTab,
            hasContractsTab,
            comp.ContractTierProfile,
            stateUnlockedTiers);
    }

    private bool TryFindWatchedRoot(EntityUid start, out EntityUid watchedRoot)
    {
        watchedRoot = default;
        if (_watchers.Count == 0)
            return false;
        var cur = start;
        for (var i = 0; i < WatchedRootSearchLimit; i++)
        {
            if (_watchers.TryGetValue(cur, out _))
            {
                watchedRoot = cur;
                return true;
            }

            if (!TryComp(cur, out TransformComponent? xform))
                return false;
            var parent = xform.ParentUid;
            if (parent == EntityUid.Invalid || parent == cur)
                return false;
            cur = parent;
        }

        return false;
    }

    private void RefreshStoresAffectedBy(EntityUid changedRoot)
    {
        if (_watchers.Count == 0)
            return;

        _inventory.InvalidateInventoryCache(changedRoot);
        if (_watchers.TryGetValue(changedRoot, out var sessions))
        {
            foreach (var key in sessions)
                _sessions[key].NeedsRefresh = true;
        }
    }

    private void OnUserEntInserted(EntityUid uid, ContainerManagerComponent comp, EntInsertedIntoContainerMessage args)
    {
        if (_watchers.Count == 0)
            return;

        if (TryFindWatchedRoot(uid, out var r))
            RefreshStoresAffectedBy(r);
    }

    private void OnUserEntRemoved(EntityUid uid, ContainerManagerComponent comp, EntRemovedFromContainerMessage args)
    {
        if (_watchers.Count == 0)
            return;

        if (TryFindWatchedRoot(uid, out var r))
            RefreshStoresAffectedBy(r);
    }

    private void OnStackCountChanged(EntityUid uid, StackComponent comp, ref StackCountChangedEvent args)
    {
        if (_watchers.Count == 0)
            return;

        if (TryFindWatchedRoot(uid, out var r))
            RefreshStoresAffectedBy(r);
    }


}
