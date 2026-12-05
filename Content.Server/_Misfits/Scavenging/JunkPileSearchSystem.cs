using Content.Shared._Misfits.Special;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Content.Shared._Misfits.Scavenging;
using Content.Shared._Misfits.Talents.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Misfits.Scavenging;

[RegisterComponent]
public sealed partial class DepletedJunkPileComponent : Component;

/// <summary>
/// Gives mapped junk piles a deliberate, shared search interaction and a cooldown that begins on a successful search.
/// </summary>
public sealed partial class JunkPileSearchSystem : EntitySystem
{
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedSpecialSystem _special = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        SubscribeLocalEvent<JunkPileSearchableComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<JunkPileSearchableComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<JunkPileSearchableComponent, JunkPileSearchDoAfterEvent>(OnSearchComplete);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextRefresh)
            return;
        _nextRefresh = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<DepletedJunkPileComponent, JunkPileSearchableComponent>();
        while (query.MoveNext(out var uid, out _, out var component))
        {
            if (component.CooldownEnd > _timing.CurTime)
                continue;

            RemCompDeferred<DepletedJunkPileComponent>(uid);
            component.CooldownEnd = TimeSpan.Zero;
            component.FinderSearchUsed = false;
            UpdateAppearance((uid, component), false);
        }
    }

    private void OnStartup(Entity<JunkPileSearchableComponent> ent, ref ComponentStartup args)
    {
        var depleted = ent.Comp.CooldownEnd > _timing.CurTime;
        if (depleted)
            EnsureComp<DepletedJunkPileComponent>(ent);
        UpdateAppearance(ent, depleted);
    }

    private void OnInteractHand(Entity<JunkPileSearchableComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        StartSearch(ent, args.User);
    }

    private void StartSearch(Entity<JunkPileSearchableComponent> ent, EntityUid user)
    {
        if (ent.Comp.CooldownEnd > _timing.CurTime)
        {
            if (HasComp<TraitJunkerFinderComponent>(user) && !ent.Comp.FinderSearchUsed)
            {
                StartDoAfter(ent, user, true);
                return;
            }

            var remaining = (int) Math.Ceiling((ent.Comp.CooldownEnd - _timing.CurTime).TotalMinutes);
            _popup.PopupEntity(Loc.GetString("junk-pile-search-cooldown", ("minutes", remaining)), ent, user, PopupType.SmallCaution);
            return;
        }

        StartDoAfter(ent, user, false);
    }

    private void StartDoAfter(Entity<JunkPileSearchableComponent> ent, EntityUid user, bool finderSearch)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.SearchDuration,
            new JunkPileSearchDoAfterEvent { FinderSearch = finderSearch }, ent, ent)
        {
            BlockDuplicate = true,
            BreakOnDamage = true,
            BreakOnMove = true,
            DistanceThreshold = 2f,
        });
    }

    private void OnSearchComplete(Entity<JunkPileSearchableComponent> ent, ref JunkPileSearchDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target != ent.Owner)
            return;

        var onCooldown = ent.Comp.CooldownEnd > _timing.CurTime;
        if (args.FinderSearch != onCooldown || (onCooldown && (ent.Comp.FinderSearchUsed || !HasComp<TraitJunkerFinderComponent>(args.User))))
            return;

        if (ent.Comp.Contents.Count == 0)
            return;

        args.Handled = true;
        if (onCooldown)
        {
            ent.Comp.FinderSearchUsed = true;
        }
        else
        {
            ent.Comp.CooldownEnd = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.CooldownSeconds);
            ent.Comp.FinderSearchUsed = false;
            EnsureComp<DepletedJunkPileComponent>(ent);
            UpdateAppearance(ent, true);
        }
        var coordinates = Transform(ent).Coordinates;
        foreach (var prototype in EntitySpawnCollection.GetSpawns(ent.Comp.Contents, _random))
            SpawnSearchLoot(args.User, prototype, coordinates);

        if (ent.Comp.BonusContents.Count > 0 && _random.Prob(_special.GetLuckRollChance(args.User, 0f, 0.06666667f)))
        {
            foreach (var prototype in EntitySpawnCollection.GetSpawns(ent.Comp.BonusContents, _random))
                SpawnSearchLoot(args.User, prototype, coordinates);
        }

        _popup.PopupEntity(Loc.GetString(args.FinderSearch
            ? "junk-pile-search-finder-complete"
            : "junk-pile-search-complete"), ent, args.User);
    }

    public EntityUid SpawnSearchLoot(EntityUid user, EntProtoId prototype, EntityCoordinates coordinates)
    {
        var item = Spawn(prototype, coordinates);
        if (!HasComp<TraitScroungerComponent>(user))
            return item;

        EntProtoId round;
        int count;
        if (TryComp<CartridgeAmmoComponent>(item, out var cartridge) && !cartridge.Spent)
        {
            round = prototype;
            count = 1;
        }
        else if (TryComp<BallisticAmmoProviderComponent>(item, out var magazine) && magazine.Proto is {} ammo &&
                 !HasComp<GunComponent>(item))
        {
            round = ammo;
            count = magazine.Count;
        }
        else
            return item;

        // Two extra rounds per five found. Roll only the remainder for small or odd-sized finds.
        var numerator = count * 2;
        var extra = numerator / 5;
        if (numerator % 5 != 0 && _random.Prob((numerator % 5) / 5f))
            extra++;
        for (var i = 0; i < extra; i++)
            Spawn(round, coordinates);
        return item;
    }

    private void UpdateAppearance(Entity<JunkPileSearchableComponent> ent, bool depleted)
    {
        _appearance.SetData(ent, JunkPileVisuals.Depleted, depleted);
    }
}
