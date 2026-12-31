// SPDX-License-Identifier: AGPL-3.0-only
// Adapted from Reclamation's GhoulifyOnRadiationDeathSystem and GhoulReversalEffect.
using Content.Server.Chat.Systems;
using Content.Shared._Misfits.Ghoul;
using Content.Shared.Body;
using Content.Shared.Chemistry.Events;
using Content.Shared.Damage.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Radiation.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Traits;
using Robust.Shared.Random;

namespace Content.Server._Misfits.Ghoul;

[RegisterComponent]
public sealed partial class GhoulifyOnRadiationDeathComponent : Component
{
    [DataField] public float MinimumRadiationDamage = 30;
    [DataField] public float GammaShieldChance = 0.2f;
    [DataField] public float FeralChance = 0.1f;
}

[RegisterComponent]
public sealed partial class AcquiredGhoulificationComponent : Component
{
    [DataField] public long ReversibleUntil;
    [DataField] public bool GrantedShield;
}

[RegisterComponent]
public sealed partial class GhoulReversalComponent : Component;

public sealed partial class GhoulificationSystem : EntityEffectSystem<AcquiredGhoulificationComponent, ReverseGhoulification>
{
    private static readonly Robust.Shared.Prototypes.EntProtoId MobHumanId = "MobHuman";
    [Dependency] private HumanoidProfileSystem _profiles = default!;
    [Dependency] private SharedVisualBodySystem _appearance = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;

    // Finish the death event before reviving. Only qualifying deaths enter this queue.
    private readonly Queue<EntityUid> _deaths = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhoulReversalComponent, BodyInjectedEvent>(OnAdminInjection);
        SubscribeLocalEvent<GhoulifyOnRadiationDeathComponent, MobStateChangedEvent>(OnDeath);
    }

    private void OnDeath(Entity<GhoulifyOnRadiationDeathComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead && TryComp<HumanoidProfileComponent>(ent, out var profile) &&
            profile.Species == "Human" && _damage.GetAllDamage(ent.Owner).DamageDict.GetValueOrDefault("Radiation") >= ent.Comp.MinimumRadiationDamage)
            _deaths.Enqueue(ent.Owner);
    }

    public override void Update(float frameTime)
    {
        while (_deaths.TryDequeue(out var uid))
        {
            if (TerminatingOrDeleted(uid) || !_mobs.IsDead(uid) ||
                !TryComp<GhoulifyOnRadiationDeathComponent>(uid, out var settings) ||
                !TryComp<HumanoidProfileComponent>(uid, out var profile) || profile.Species != "Human" ||
                !TryComp<MobThresholdsComponent>(uid, out var thresholds))
                continue;

            var acquired = EnsureComp<AcquiredGhoulificationComponent>(uid);
            acquired.ReversibleUntil = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds();
            _profiles.SetSpecies((uid, profile), "Ghoul");
            _appearance.ChangeSpeciesSprites(uid, "Human", "Ghoul");
            EnsureComp<GhoulRadiationHealingComponent>(uid);
            var armor = EnsureComp<PerkArmorComponent>(uid);
            armor.Modifiers.Add("Ghoul");
            if (!armor.Modifiers.Contains("N14PhoenixArmor") && !armor.Modifiers.Contains("N14DermalArmor") &&
                !armor.Modifiers.Contains("N14GammaShield") && _random.Prob(settings.GammaShieldChance))
            {
                armor.Modifiers.Add("N14GammaShield");
                acquired.GrantedShield = true;
            }
            Dirty(uid, armor);
            if (_random.Prob(settings.FeralChance))
                EnsureComp<FeralGhoulifyOverTimeComponent>(uid);

            var previous = thresholds.AllowRevives;
            _thresholds.SetAllowRevives(uid, true, thresholds);
            _damage.ClearAllDamage(uid);
            _thresholds.TryGetThresholdForState(uid, MobState.Critical, out var critical, thresholds);
            var recoveryDamage = FixedPoint2.Max(0, (critical ?? 100) - 30);
            _damage.ChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = recoveryDamage } }, ignoreResistances: true);
            _thresholds.SetAllowRevives(uid, previous, thresholds);
            Notify(uid, "ghoulify-on-death-self", "ghoulify-on-death-others");
        }
    }

    protected override void Effect(Entity<AcquiredGhoulificationComponent> ent, ref EntityEffectEvent<ReverseGhoulification> args)
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > ent.Comp.ReversibleUntil ||
            !TryComp<HumanoidProfileComponent>(ent, out var profile) || profile.Species != "Ghoul")
            return;

        RestoreHuman((ent.Owner, profile), ent.Comp);
        Notify(ent, "ghoul-reversal-reagent-self", "ghoul-reversal-reagent-others");
    }

    private void OnAdminInjection(Entity<GhoulReversalComponent> syringe, ref BodyInjectedEvent args)
    {
        if (!TryComp<HumanoidProfileComponent>(args.Target, out var profile) || profile.Species.Id is not ("Ghoul" or "GhoulGlowing"))
        {
            _popup.PopupEntity(Loc.GetString("ghoul-reversal-not-ghoul"), args.User, args.User);
            return;
        }

        TryComp<AcquiredGhoulificationComponent>(args.Target, out var acquired);
        RestoreHuman((args.Target, profile), acquired);
        Notify(args.Target, "ghoul-reversal-self", "ghoul-reversal-others");
    }

    private void RestoreHuman(Entity<HumanoidProfileComponent> ent, AcquiredGhoulificationComponent? acquired)
    {
        var previous = ent.Comp.Species;
        _profiles.SetSpecies(ent, "Human");
        _appearance.ChangeSpeciesSprites(ent, previous, "Human");
        if (acquired != null)
        {
            if (TryComp<PerkArmorComponent>(ent, out var armor))
            {
                armor.Modifiers.Remove("Ghoul");
                if (acquired.GrantedShield)
                    armor.Modifiers.Remove("N14GammaShield");
                Dirty(ent, armor);
            }
            RemComp<AcquiredGhoulificationComponent>(ent);
        }
        else
        {
            // A round-start ghoul has species defenses and thresholds on its body prototype.
            var human = ProtoMan.Index<EntityPrototype>(MobHumanId);
            if (human.TryComp<DamageableComponent>(out var normalDamage, Factory))
                _damage.SetDamageModifierSetId(ent.Owner, normalDamage.DamageModifierSetId);
            if (human.TryComp<MobThresholdsComponent>(out var normalThresholds, Factory) &&
                TryComp<MobThresholdsComponent>(ent, out var thresholds))
            {
                foreach (var (damage, state) in normalThresholds.Thresholds)
                {
                    if (state is MobState.Critical or MobState.Dead)
                        _thresholds.SetMobStateThreshold(ent, damage, state, thresholds);
                }
            }
            EntityManager.System<SatiationDamageSystem>().ApplySpeciesThresholds(ent, human);
            EntityManager.System<SatiationSpeedModifierSystem>().ApplySpeciesThresholds(ent, human);
            if (previous == "GhoulGlowing")
            {
                RemComp<RadiationSourceComponent>(ent);
                RemComp<PointLightComponent>(ent);
            }
            EnsureComp<GhoulifyOnRadiationDeathComponent>(ent);
        }
        RemComp<GhoulRadiationHealingComponent>(ent);
        RemComp<FeralGhoulifyOverTimeComponent>(ent);
        RemComp<GhoulRadiationExposureComponent>(ent);
        EntityManager.System<Content.Shared.Movement.Systems.MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(ent.Owner);
    }

    private void Notify(EntityUid uid, LocId self, LocId emote)
    {
        _popup.PopupEntity(Loc.GetString(self), uid, uid);
        _chat.TrySendInGameICMessage(uid, Loc.GetString(emote), InGameICChatType.Emote,
            ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }
}
