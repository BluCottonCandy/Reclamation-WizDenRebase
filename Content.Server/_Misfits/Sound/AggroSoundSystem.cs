using Content.Server.NPC.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Server._Misfits.Sound;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class AggroSoundComponent : Component
{
    [DataField(required: true)] public SoundSpecifier Sound = default!;
    [DataField] public float CooldownMin = 10f;
    [DataField] public float CooldownMax = 15f;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSound;
}

/// <summary>Check the vocalization cooldown only when a creature attacks or enters combat.</summary>
public sealed partial class AggroSoundSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<AggroSoundComponent, MeleeAttackEvent>(OnMelee);
        SubscribeLocalEvent<AggroSoundComponent, GunShotEvent>(OnShot);
        SubscribeLocalEvent<NPCMeleeCombatComponent, ComponentInit>((uid, _, _) => OnCombatStart(uid));
        SubscribeLocalEvent<NPCRangedCombatComponent, ComponentInit>((uid, _, _) => OnCombatStart(uid));
    }

    private void OnMelee(Entity<AggroSoundComponent> ent, ref MeleeAttackEvent args) => Play(ent);
    private void OnShot(Entity<AggroSoundComponent> ent, ref GunShotEvent args) => Play(ent);

    private void OnCombatStart(EntityUid uid)
    {
        if (TryComp<AggroSoundComponent>(uid, out var sound))
            Play((uid, sound));
    }

    private void Play(Entity<AggroSoundComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextSound ||
            TryComp<MobStateComponent>(ent, out var state) && state.CurrentState == MobState.Dead)
            return;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        ent.Comp.NextSound = _timing.CurTime + TimeSpan.FromSeconds(
            _random.NextFloat(ent.Comp.CooldownMin, ent.Comp.CooldownMax));
    }
}
