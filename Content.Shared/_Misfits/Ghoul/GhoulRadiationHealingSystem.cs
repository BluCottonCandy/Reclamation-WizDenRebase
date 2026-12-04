using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Systems;
using Content.Shared.Radiation.Events;
using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._Misfits.Ghoul;

[RegisterComponent, NetworkedComponent]
public sealed partial class GhoulRadiationHealingComponent : Component
{
    [DataField] public bool Immune;
    [DataField] public float HealPerRad = 0.25f;
}

// Only irradiated bodies need updates after leaving a source.
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GhoulRadiationExposureComponent : Component
{
    [DataField, AutoNetworkedField] public float Exposure;
}

public sealed partial class GhoulRadiationHealingSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    private static readonly string[] Healable = ["Blunt", "Slash", "Piercing", "Heat", "Cold", "Caustic"];

    public override void Initialize()
    {
        SubscribeLocalEvent<GhoulRadiationHealingComponent, BeforeDamageChangedEvent>(OnDose);
        SubscribeLocalEvent<OrganComponent, BeforeDamageChangedEvent>(OnOrganDose);
        SubscribeLocalEvent<GhoulRadiationHealingComponent, OnIrradiatedEvent>(OnIrradiated);
        SubscribeLocalEvent<GhoulRadiationExposureComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    private void OnDose(Entity<GhoulRadiationHealingComponent> ent, ref BeforeDamageChangedEvent args)
    {
        var rads = args.Damage.DamageDict.GetValueOrDefault("Radiation");
        if (rads <= 0)
            return;

        var changed = new DamageSpecifier(args.Damage);
        foreach (var type in Healable)
            changed.DamageDict[type] = changed.DamageDict.GetValueOrDefault(type) - rads * ent.Comp.HealPerRad;
        if (ent.Comp.Immune)
            changed.DamageDict.Remove("Radiation");
        args.Damage = changed;
    }

    private void OnOrganDose(Entity<OrganComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Damage.DamageDict.GetValueOrDefault("Radiation") <= 0 || ent.Comp.Body is not {} body ||
            !TryComp<GhoulRadiationHealingComponent>(body, out var healing) || !healing.Immune)
            return;

        args.Damage = new DamageSpecifier(args.Damage);
        args.Damage.DamageDict.Remove("Radiation");
    }

    private void OnIrradiated(Entity<GhoulRadiationHealingComponent> ent, ref OnIrradiatedEvent args)
    {
        if (!_net.IsServer || args.TotalRads <= 0)
            return;
        var exposure = EnsureComp<GhoulRadiationExposureComponent>(ent);
        exposure.Exposure += args.TotalRads;
        Dirty(ent, exposure);
        _movement.RefreshMovementSpeedModifiers(ent.Owner);
    }

    private bool CanHeal(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damage) || _damage.GetTotalDamage((uid, damage)) >= 90)
            return false;
        var groups = _damage.GetDamagePerGroup((uid, damage));
        return groups.GetValueOrDefault("Brute") > 0 || groups.GetValueOrDefault("Burn") > 0;
    }

    private void OnSpeed(Entity<GhoulRadiationExposureComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (TryComp<GhoulRadiationHealingComponent>(ent, out var healing) && !healing.Immune && CanHeal(ent))
            args.ModifySpeed(Math.Clamp(1 - ent.Comp.Exposure * 0.5f, 0.5f, 1f));
    }

    public override void Update(float frameTime)
    {
        if (!_net.IsServer)
            return;
        // Exposure decays continuously. Applying fixed-point healing in quarter-second
        // intervals avoids rounding away small doses and sending a network update each tick.
        _elapsed += frameTime;
        if (_elapsed < 0.25f)
            return;

        var elapsed = _elapsed;
        _elapsed = 0;
        var query = EntityQueryEnumerator<GhoulRadiationExposureComponent>();
        while (query.MoveNext(out var uid, out var exposure))
        {
            if (CanHeal(uid))
            {
                var spent = Math.Min(exposure.Exposure, exposure.Exposure * elapsed);
                var amount = FixedPoint2.New(-spent * 0.1f);
                _damage.ChangeDamage(uid, new DamageSpecifier { DamageDict = {
                    ["Blunt"] = amount, ["Slash"] = amount, ["Piercing"] = amount, ["Heat"] = amount } },
                    interruptsDoAfters: false);
                exposure.Exposure -= spent;
            }
            exposure.Exposure = Math.Max(0f, exposure.Exposure - 0.25f * elapsed);
            if (exposure.Exposure == 0)
                RemCompDeferred<GhoulRadiationExposureComponent>(uid);
            else
                Dirty(uid, exposure);
            _movement.RefreshMovementSpeedModifiers(uid);
        }
    }

    private float _elapsed;
}
