using Content.Server._ReclamationProject.Supplies;
using System.Linq;
using Content.Server.Popups;
using Content.Shared.Storage.Components;
using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Talents.Components;
using Content.Shared._Misfits.Trade;
using Content.Shared._NC.Trade;
using Content.Shared.Access.Components;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Timing;


namespace Content.Server._NC.Trade;


public sealed partial class StoreStructuredSystem : EntitySystem
{
    private const float AutoCloseDistance = 3f;
    private const int MaxVisibleListingIds = 256;
    private const int MaxVisibleListingIdLength = 96;
    private const int WatchedRootSearchLimit = 32;
    private readonly record struct ShoppingSession(EntityUid Store, EntityUid User);
    private readonly Dictionary<ShoppingSession, DynamicScratch> _sessions = new();
    private readonly Dictionary<EntityUid, HashSet<ShoppingSession>> _watchers = new();
    private readonly List<ShoppingSession> _checkSessions = new();
    private TimeSpan _nextCheck;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly NcContractSystem _contracts = default!;
    private readonly NcInventorySnapshot _crateSnapScratch = new();
    private readonly List<EntityUid> _deepCrateItemsScratch = new();
    private readonly List<EntityUid> _deepUserItemsScratch = new();
    [Dependency] private readonly NcStoreInventorySystem _inventory = default!;
    [Dependency] private readonly StoreSystemStructuredLoader _loader = default!;
    [Dependency] private readonly NcStoreLogicSystem _logic = default!;
    [Dependency] private readonly PopupSystem _popups = default!;
    [Dependency] private readonly NcStoreSystem _storeSystem = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    private readonly NcInventorySnapshot _userSnapScratch = new();

    [Dependency] private readonly SharedTransformSystem _xform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NcStoreComponent, ActivatableUIOpenAttemptEvent>(OnUiOpenAttempt);
        SubscribeLocalEvent<NcStoreComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<NcStoreComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<SpecialChangedEvent>((ref SpecialChangedEvent ev) => RefreshQuotes(ev.ChangedEntity));
        SubscribeLocalEvent<TraitEducatedComponent, ComponentStartup>((uid, _, _) => RefreshQuotes(uid));
        SubscribeLocalEvent<TraitEducatedComponent, ComponentShutdown>((uid, _, _) => RefreshQuotes(uid));
        SubscribeLocalEvent<NcStoreComponent, RequestUiRefreshMessage>(OnUiRefreshRequest);
        SubscribeLocalEvent<NcStoreComponent, StoreSetVisibleListingsBoundUiMessage>(OnSetVisibleListings);
        SubscribeLocalEvent<AccessReaderComponent, AccessReaderConfigurationChangedEvent>(OnAccessReaderChanged);
        SubscribeLocalEvent<NcStoreComponent, ComponentShutdown>(OnStoreShutdown);
        SubscribeLocalEvent<ContainerManagerComponent, EntInsertedIntoContainerMessage>(OnUserEntInserted);
        SubscribeLocalEvent<ContainerManagerComponent, EntRemovedFromContainerMessage>(OnUserEntRemoved);
        SubscribeLocalEvent<StackComponent, StackCountChangedEvent>(OnStackCountChanged);
        SubscribeLocalEvent<NcStoreComponent, ClaimContractBoundMessage>(OnClaimContract);
        SubscribeLocalEvent<EntityStorageComponent, StorageAfterOpenEvent>(OnStorageOpen);
        SubscribeLocalEvent<EntityStorageComponent, StorageAfterCloseEvent>(OnStorageClose);
    }


    private void OnSetVisibleListings(EntityUid uid, NcStoreComponent comp, StoreSetVisibleListingsBoundUiMessage msg)
    {
        var key = new ShoppingSession(uid, msg.Actor);
        if (!_sessions.TryGetValue(key, out var scratch))
            return;

        var ids = msg.Ids;
        if (ids.Length > MaxVisibleListingIds)
            ids = ids.Take(MaxVisibleListingIds).ToArray();

        if (ids.Length > 0)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                if (id.Length is 0 or > MaxVisibleListingIdLength)
                    ids[i] = string.Empty;
            }
        }

        if (scratch.UpdateVisibleIds(ids))
            scratch.NeedsRefresh = true;
    }

    private void OnStorageOpen(EntityUid uid, EntityStorageComponent comp, ref StorageAfterOpenEvent args)
    {
        if (_watchers.ContainsKey(uid))
            RefreshStoresAffectedBy(uid);
    }

    private void OnStorageClose(EntityUid uid, EntityStorageComponent comp, ref StorageAfterCloseEvent args)
    {
        if (_watchers.ContainsKey(uid))
            RefreshStoresAffectedBy(uid);
    }

    private void OnStoreShutdown(EntityUid uid, NcStoreComponent comp, ComponentShutdown args)
    {
        foreach (var session in _sessions.Keys.Where(key => key.Store == uid).ToArray())
            Forget(session);
    }

    public void RefreshCatalog(EntityUid uid, NcStoreComponent comp)
    {
        comp.BumpCatalogRevision();
        foreach (var (session, view) in _sessions)
        {
            if (session.Store != uid)
                continue;
            view.NeedsCatalog = true;
        }
    }

    private void RefreshQuotes(EntityUid user)
    {
        if (!_watchers.TryGetValue(user, out var viewers))
            return;
        foreach (var session in viewers)
        {
            if (session.User == user)
                _sessions[session].NeedsCatalog = true;
        }
    }

    public void StockChanged(EntityUid store)
    {
        foreach (var (session, view) in _sessions)
        {
            if (session.Store == store)
                view.NeedsRefresh = true;
        }
    }

    public override void Update(float frameTime)
    {
        if (_sessions.Count == 0 || _timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + TimeSpan.FromMilliseconds(250);
        _checkSessions.Clear();
        _checkSessions.AddRange(_sessions.Keys);
        foreach (var session in _checkSessions)
        {
            if (!_sessions.TryGetValue(session, out var view))
                continue;
            var (store, user) = session;
            if (!TryComp<NcStoreComponent>(store, out var comp) || !_ui.IsUiOpen(store, NcStoreUiKey.Key, user))
            {
                Forget(session);
                continue;
            }

            if (_timing.CurTime >= view.NextCheck)
            {
                view.NextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);
                if (!CanContinue(store, comp, user))
                {
                    _ui.CloseUi(store, NcStoreUiKey.Key, user);
                    continue;
                }
                var hasCrate = HasComp<FactionSupplyVendorComponent>(store)
                    ? EntityManager.System<FactionSupplySystem>().TryGetPulledCrate(user, out var crate)
                    : _logic.TryGetPulledClosedCrate(user, out crate);
                UpdateStoreWatch(session, view, hasCrate ? crate : null);
                // Faction balances accrue with round time even without an inventory change.
                if (HasComp<FactionSupplyVendorComponent>(store))
                    view.NeedsRefresh = true;
            }

            if (!view.ClientReady)
                continue;
            if (view.NeedsCatalog)
            {
                view.NeedsCatalog = false;
                view.CatalogRevision++;
                SendCatalog(store, comp, user, view.CatalogRevision);
                view.NeedsRefresh = true;
            }
            if (!view.NeedsRefresh)
                continue;
            view.NeedsRefresh = false;
            UpdateDynamicState(store, comp, user);
        }
    }

    private bool CanContinue(EntityUid store, NcStoreComponent comp, EntityUid user) =>
        TryComp<TransformComponent>(user, out var transform) &&
        _xform.InRange(Transform(store).Coordinates, transform.Coordinates, AutoCloseDistance) &&
        _storeSystem.CanUseStore(store, comp, user);

    private void AddWatch(EntityUid root, ShoppingSession session)
    {
        if (!_watchers.TryGetValue(root, out var viewers))
            _watchers[root] = viewers = new();
        viewers.Add(session);
        _inventory.InvalidateInventoryCache(root);
    }

    private void RemoveWatch(EntityUid root, ShoppingSession session)
    {
        if (!_watchers.TryGetValue(root, out var viewers))
            return;
        viewers.Remove(session);
        if (viewers.Count == 0)
            _watchers.Remove(root);
    }

    private void UpdateStoreWatch(ShoppingSession session, DynamicScratch view, EntityUid? crate)
    {
        if (view.Crate == crate)
            return;
        if (view.Crate is {} oldCrate)
            RemoveWatch(oldCrate, session);
        if (crate is {} newCrate)
            AddWatch(newCrate, session);
        view.Crate = crate;
        view.NeedsRefresh = true;
    }

    private void Forget(ShoppingSession session)
    {
        if (!_sessions.Remove(session, out var view))
            return;
        RemoveWatch(session.User, session);
        if (view.Crate is {} crate)
            RemoveWatch(crate, session);
    }

    private void OnUiOpenAttempt(EntityUid uid, NcStoreComponent comp, ActivatableUIOpenAttemptEvent args)
    {
        if (_storeSystem.CanUseStore(uid, comp, args.User))
            return;
        args.Cancel();
        if (!args.Silent)
            _popups.PopupEntity(Loc.GetString("nc-store-popup-no-access"), uid, args.User);
    }

    private void OnUiOpened(EntityUid uid, NcStoreComponent comp, BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(NcStoreUiKey.Key))
            return;
        var user = args.Actor;
        if (!CanContinue(uid, comp, user))
        {
            _ui.CloseUi(uid, NcStoreUiKey.Key, user);
            return;
        }
        var session = new ShoppingSession(uid, user);
        if (_sessions.TryAdd(session, new DynamicScratch()))
            AddWatch(user, session);

        _loader.EnsureLoaded(uid, comp, "UiOpenAttempt");

        if (comp.ContractPresets.Count > 0)
            RaiseLocalEvent(user, new MisfitsContractFirstAccessEvent(uid, user, comp.ContractTierProfile), broadcast: true);

    }

    private void SendCatalog(EntityUid store, NcStoreComponent comp, EntityUid user, int revision)
    {
        if (!_ui.IsUiOpen(store, NcStoreUiKey.Key, user))
            return;

        var list = new List<StoreListingStaticData>(comp.Listings.Count);

        foreach (var l in comp.Listings)
        {
            if (string.IsNullOrWhiteSpace(l.Id) || string.IsNullOrWhiteSpace(l.ProductEntity))
                continue;

            if (l.Mode == StoreMode.Buy && !EntityManager.System<FactionSupplySystem>().CanPurchase(store, user, l.ProductEntity)) continue;
            var cat = l.Categories.Count > 0 ? l.Categories[0] : Loc.GetString("nc-store-category-fallback");

            if (!TryPickUiCurrencyAndPrice(comp, l, user, out var cur, out var price))
                continue;

            list.Add(
                new(
                    l.Id,
                    l.Mode,
                    cat,
                    l.ProductEntity,
                    price,
                    cur,
                    l.UnitsPerPurchase
                ));
        }

        {
            var hasBuy = false;
            var hasSell = false;

            foreach (var l in list)
            {
                if (l.Mode == StoreMode.Buy)
                    hasBuy = true;
                else if (l.Mode == StoreMode.Sell)
                    hasSell = true;

                if (hasBuy && hasSell)
                    break;
            }

            var msg = new StoreCatalogMessage(
                revision,
                list,
                hasBuy,
                hasSell,
                comp.ContractPresets.Count > 0
            );

            _ui.ServerSendUiMessage((store, null), NcStoreUiKey.Key, msg, user);
        }
    }

    private void OnUiClosed(EntityUid uid, NcStoreComponent comp, BoundUIClosedEvent ev)
    {
        if (!ev.UiKey.Equals(NcStoreUiKey.Key))
            return;
        Forget(new ShoppingSession(uid, ev.Actor));
    }

    private void OnUiRefreshRequest(EntityUid uid, NcStoreComponent comp, RequestUiRefreshMessage msg)
    {
        if (_sessions.TryGetValue(new ShoppingSession(uid, msg.Actor), out var view) && !view.ClientReady)
        {
            view.ClientReady = true;
            view.NeedsCatalog = true;
        }
    }

    private void OnAccessReaderChanged(EntityUid uid, AccessReaderComponent comp, AccessReaderConfigurationChangedEvent args)
    {
        if (!TryComp<NcStoreComponent>(uid, out var store))
            return;
        foreach (var session in _sessions.Keys.Where(key => key.Store == uid).ToArray())
        {
            if (!_storeSystem.CanUseStore(uid, store, session.User))
                _ui.CloseUi(uid, NcStoreUiKey.Key, session.User);
        }
    }

    private void OnClaimContract(EntityUid uid, NcStoreComponent comp, ClaimContractBoundMessage msg)
    {
        var user = msg.Actor;
        if (!_sessions.ContainsKey(new ShoppingSession(uid, user)) || !_ui.IsUiOpen(uid, NcStoreUiKey.Key, user))
            return;

        if (!_storeSystem.CanUseStore(uid, comp, user))
            return;

        if (TryComp(uid, out TransformComponent? sX) && TryComp(user, out TransformComponent? uX) &&
            !_xform.InRange(sX.Coordinates, uX.Coordinates, AutoCloseDistance))
            return;

        var offer = comp.Contracts.Values.FirstOrDefault(contract => contract.OfferId == msg.ContractId);
        if (offer == null || !IsTierUnlocked(user, comp.ContractTierProfile, offer.Difficulty))
            return;

        if (_contracts.TryClaim(uid, user, offer.Id))
        {
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg"), user);
            _popups.PopupEntity(Loc.GetString("nc-store-contract-completed"), uid, user);

            RaiseLocalEvent(user, new MisfitsContractClaimedEvent(uid, user, offer.Id, offer.Difficulty, comp.ContractTierProfile), broadcast: true);

            StockChanged(uid);
            return;
        }

        // Refresh the displayed progress after an unsuccessful delivery.
        UpdateDynamicState(uid, comp, user);
    }

    private bool IsTierUnlocked(EntityUid user, string profile, string tier) =>
        TryComp<NcTierProgressComponent>(user, out var progress)
            ? progress.GetUnlockedTiers(profile).Contains(tier)
            : NcTierProgressComponent.GetEntryTier(profile) == tier;

    private bool TryPickUiCurrencyAndPrice(
        NcStoreComponent comp,
        NcStoreListingDef listing,
        EntityUid user,
        out string currencyId,
        out int price
    )
    {
        currencyId = string.Empty;
        price = 0;
        if (listing.Cost.Count == 0)
            return false;
        foreach (var cur in comp.CurrencyWhitelist)
        {
            if (string.IsNullOrWhiteSpace(cur))
                continue;
            if (listing.Cost.TryGetValue(cur, out var p) && p > 0)
            {
                currencyId = cur;
                price = ApplyUiCharismaPrice(listing, user, p);
                return true;
            }
        }

        KeyValuePair<string, int>? best = null;
        foreach (var kv in listing.Cost)
        {
            if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                continue;

            if (best == null || string.CompareOrdinal(kv.Key, best.Value.Key) < 0)
                best = kv;
        }

        if (best == null)
            return false;

        currencyId = best.Value.Key;
        price = ApplyUiCharismaPrice(listing, user, best.Value.Value);
        return true;
    }

    private int ApplyUiCharismaPrice(NcStoreListingDef listing, EntityUid user, int price)
    {
        if (listing.Cost.Keys.Any(FactionSupplySystem.IsCurrency)) return price;
        return listing.Mode switch
        {
            StoreMode.Buy => _logic.ApplyCharismaBuyPrice(user, price),
            StoreMode.Sell or StoreMode.Exchange => _logic.ApplyCharismaSellReward(user, price),
            _ => price,
        };
    }

    private ContractClientData MapContractToClient(ContractServerData c, EntityUid user, NcInventorySnapshot? inventory, NcInventorySnapshot? crate)
    {
        int Carried(string product, PrototypeMatchMode match, int required)
        {
            var held = inventory == null ? 0 : _logic.GetOwnedFromSnapshot(inventory, product, match);
            var pulled = crate == null ? 0 : _logic.GetOwnedFromSnapshot(crate, product, match);
            return Math.Min(required, held + pulled);
        }

        var targets = new List<ContractTargetClientData>();

        if (c.Targets is { Count: > 0, })
        {
            foreach (var t in c.Targets)
            {
                if (string.IsNullOrWhiteSpace(t.TargetItem) || t.Required <= 0)
                    continue;

                targets.Add(
                    new(t.TargetItem, t.Required, Carried(t.TargetItem, t.MatchMode, t.Required))
                    {
                        MatchMode = t.MatchMode
                    });
            }
        }
        else if (!string.IsNullOrWhiteSpace(c.TargetItem) && c.Required > 0)
        {
            targets.Add(
                new(c.TargetItem, c.Required, Carried(c.TargetItem, c.MatchMode, c.Required))
                {
                    MatchMode = c.MatchMode
                });
        }

        var rewards = new List<ContractRewardData>();
        if (c.Rewards is { Count: > 0, })
        {
            foreach (var reward in c.Rewards)
            {
                var amount = reward.Type == StoreRewardType.Currency
                    ? _logic.ApplyCharismaSellReward(user, reward.Amount)
                    : reward.Amount;
                rewards.Add(reward with { Amount = amount });
            }
        }

        return new(
            c.OfferId,
            c.Name,
            c.Difficulty,
            c.Description,
            c.Repeatable,
            targets.Count > 0 && targets.All(t => t.Progress >= t.Required),
            c.TargetItem,
            targets.Sum(t => t.Required),
            targets.Sum(t => t.Progress),
            targets,
            rewards
        );
    }

    private sealed class DynamicScratch
    {
        private readonly DynamicStateBuffer[] _buffers = { new(), new(), };
        private readonly HashSet<string> _visibleListingIds = new();
        private int _activeIndex;
        private int _catalogRevision;
        private string _contractTierProfile = string.Empty;
        private bool _hasBuyTab;
        private bool _hasContracts;
        private bool _hasMeta;
        private bool _hasSellTab;
        private bool _hasVisibleIds;
        private HashSet<string> _unlockedTiers = new();
        private int _visibleSig;
        public TimeSpan NextCheck;
        public EntityUid? Crate;
        public bool ClientReady;
        public int CatalogRevision;
        public bool NeedsCatalog;
        public bool NeedsRefresh = true;


        public DynamicStateBuffer GetReadBuffer() => _buffers[_activeIndex];

        public DynamicStateBuffer GetWriteBuffer() => _buffers[1 - _activeIndex];

        public bool UpdateVisibleIds(string[]? ids)
        {
            if (ids == null || ids.Length == 0)
            {
                if (!_hasVisibleIds)
                    return false;

                _visibleListingIds.Clear();
                _visibleSig = 0;
                _hasVisibleIds = false;
                return true;
            }

            var sig = 17;
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                sig = unchecked(sig * 31 + id.GetHashCode());
            }

            if (_hasVisibleIds && sig == _visibleSig && _visibleListingIds.Count == ids.Length)
            {
                var all = true;
                for (var i = 0; i < ids.Length; i++)
                {
                    var id = ids[i];
                    if (string.IsNullOrWhiteSpace(id))
                        continue;
                    if (!_visibleListingIds.Contains(id))
                    {
                        all = false;
                        break;
                    }
                }

                if (all)
                    return false;
            }

            _visibleListingIds.Clear();
            for (var i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                if (!string.IsNullOrWhiteSpace(id))
                    _visibleListingIds.Add(id);
            }

            _visibleSig = sig;
            _hasVisibleIds = true;
            return true;
        }

        public bool ShouldSendBuyDynamicFor(string listingId)
        {
            if (!_hasVisibleIds)
                return true;

            return _visibleListingIds.Contains(listingId);
        }

        public bool EqualsLast(
            DynamicStateBuffer next,
            int catalogRevision,
            bool hasBuyTab,
            bool hasSellTab,
            bool hasContracts,
            string contractTierProfile,
            HashSet<string> unlockedTiers
        )
        {
            if (!_hasMeta)
                return false;

            if (_catalogRevision != catalogRevision ||
                _hasBuyTab != hasBuyTab ||
                _hasSellTab != hasSellTab ||
                _hasContracts != hasContracts ||
                _contractTierProfile != contractTierProfile ||
                !_unlockedTiers.SetEquals(unlockedTiers))
                return false;

            var prev = GetReadBuffer();

            return DictEquals(prev.BalancesByCurrency, next.BalancesByCurrency) &&
                DictEquals(prev.RemainingById, next.RemainingById) &&
                DictEquals(prev.OwnedById, next.OwnedById) &&
                DictEquals(prev.CrateUnitsById, next.CrateUnitsById) &&
                DictEquals(prev.CrateTotals, next.CrateTotals) &&
                ListEquals(prev.Contracts, next.Contracts);
        }

        public void Commit(
            int catalogRevision,
            bool hasBuyTab,
            bool hasSellTab,
            bool hasContracts,
            string contractTierProfile,
            HashSet<string> unlockedTiers)
        {
            _activeIndex = 1 - _activeIndex;

            _catalogRevision = catalogRevision;
            _hasBuyTab = hasBuyTab;
            _hasSellTab = hasSellTab;
            _hasContracts = hasContracts;
            _contractTierProfile = contractTierProfile;
            _unlockedTiers = new(unlockedTiers);
            _hasMeta = true;
        }

        private static bool DictEquals(Dictionary<string, int> a, Dictionary<string, int> b)
        {
            if (ReferenceEquals(a, b))
                return true;

            if (a.Count != b.Count)
                return false;

            foreach (var (k, v) in a)
                if (!b.TryGetValue(k, out var bv) || bv != v)
                    return false;

            return true;
        }

        // Snapshots contain new objects each time. Compare the visible contract fields.
        private static bool ListEquals(List<ContractClientData> a, List<ContractClientData> b)
        {
            if (ReferenceEquals(a, b))
                return true;

            if (a.Count != b.Count)
                return false;

            for (var i = 0; i < a.Count; i++)
            {
                var ca = a[i];
                var cb = b[i];

                if (ca.Id != cb.Id ||
                    ca.Completed != cb.Completed ||
                    ca.Progress != cb.Progress ||
                    ca.Required != cb.Required ||
                    ca.Locked != cb.Locked ||
                    ca.Difficulty != cb.Difficulty ||
                    ca.Name != cb.Name ||
                    ca.Repeatable != cb.Repeatable ||
                    ca.TargetItem != cb.TargetItem ||
                    ca.Targets.Count != cb.Targets.Count ||
                    !ca.Rewards.SequenceEqual(cb.Rewards))
                    return false;
                for (var t = 0; t < ca.Targets.Count; t++)
                {
                    var left = ca.Targets[t];
                    var right = cb.Targets[t];
                    if (left.TargetItem != right.TargetItem || left.MatchMode != right.MatchMode ||
                        left.Required != right.Required || left.Progress != right.Progress)
                        return false;
                }
            }

            return true;
        }
    }

    private sealed class DynamicStateBuffer
    {
        public readonly Dictionary<string, int> BalancesByCurrency = new();
        public readonly List<ContractClientData> Contracts = new();
        public readonly Dictionary<string, int> CrateTotals = new();
        public readonly Dictionary<string, int> CrateUnitsById = new();
        public readonly Dictionary<string, int> OwnedById = new();
        public readonly Dictionary<string, int> RemainingById = new();

        public void Clear()
        {
            BalancesByCurrency.Clear();
            RemainingById.Clear();
            OwnedById.Clear();
            CrateUnitsById.Clear();
            CrateTotals.Clear();
            Contracts.Clear();
        }
    }
}
