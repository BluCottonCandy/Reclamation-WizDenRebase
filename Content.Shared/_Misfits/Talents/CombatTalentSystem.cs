using Content.Shared._Misfits.Special;
using Content.Shared._Misfits.Talents.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared._Misfits.Talents;

public sealed partial class CombatTalentSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobThresholdSystem _threshold = default!;
    [Dependency] private SharedSpecialSystem _special = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
    }

    public bool IsEnraged(EntityUid? user)
    {
        if (user is not {} uid || !HasComp<TraitNerdRageComponent>(uid) ||
            !_threshold.TryGetThresholdForState(uid, MobState.Critical, out var critical) || critical <= 0)
            return false;

        return _damage.GetTotalDamage(uid) > critical * 0.75f;
    }

    public float ActionSpeed(EntityUid? user) => IsEnraged(user) ? 1.15f : 1f;

    private void OnMobStateChanged(MobStateChangedEvent ev)
    {
        if (!_net.IsServer || ev.NewMobState != MobState.Dead || ev.Origin is not {} killer || killer == ev.Target ||
            !TryComp<TraitFortunesFavorComponent>(killer, out var fortune) || fortune.BonusStrikeReady)
            return;

        if (!_random.Prob(_special.GetLuckRollChance(killer, fortune.BaseKillChance, 0f)))
            return;
        fortune.BonusStrikeReady = true;
        Dirty(killer, fortune);
    }
}
