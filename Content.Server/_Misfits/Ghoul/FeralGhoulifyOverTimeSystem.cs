using Content.Server.Chat.Systems;
using Content.Server.Ghost;
using Content.Server.Polymorph.Systems;
using Content.Shared._Misfits.Ghoul;
using Content.Shared.Chat;
using Content.Shared.EntityEffects;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Misfits.Ghoul;

public sealed partial class FeralGhoulifyOverTimeSystem : EntityEffectSystem<FeralGhoulifyOverTimeComponent, ModifyFeralization>
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedMindSystem _minds = default!;
    [Dependency] private readonly GhostSystem _ghosts = default!;
    [Dependency] private readonly PolymorphSystem _polymorph = default!;
    [Dependency] private readonly MobStateSystem _mobs = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedJitteringSystem _jitter = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WarningInterval = TimeSpan.FromMinutes(2);
    private TimeSpan _nextTick;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FeralGhoulifyOverTimeComponent, ExaminedEvent>(OnExamine);
    }

    protected override void Effect(Entity<FeralGhoulifyOverTimeComponent> ent, ref EntityEffectEvent<ModifyFeralization> args)
    {
        var effect = args.Effect;
        if (ent.Comp.CurrentFeral >= effect.MinimumThreshold)
            ent.Comp.CurrentFeral = Math.Max(effect.MinimumThreshold, ent.Comp.CurrentFeral + effect.Delta * args.Scale);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<FeralGhoulifyOverTimeComponent>();
        while (query.MoveNext(out var uid, out var feral))
        {
            if (_mobs.IsDead(uid))
                continue;

            feral.CurrentFeral += feral.FeralPerSecond;
            if (_timing.CurTime < feral.NextWarning)
                continue;

            feral.NextWarning = _timing.CurTime + WarningInterval;
            WarnOrTransform((uid, feral));
        }
    }

    private void WarnOrTransform(Entity<FeralGhoulifyOverTimeComponent> ent)
    {
        var feral = ent.Comp;
        if (feral.CurrentFeral >= feral.FeralThreshold)
        {
            if (_random.Prob(feral.FeralChance))
            {
                _popup.PopupEntity(Loc.GetString("misfits-ghoul-feral-complete"), ent, ent);
                if (_minds.TryGetMind(ent.Owner, out var mind, out _) &&
                    !_ghosts.OnGhostAttempt(mind, false, forced: true))
                    return;
                if (_polymorph.PolymorphEntity(ent, "GhoulFeralPolymorph") != null)
                {
                    RemCompDeferred<FeralGhoulifyOverTimeComponent>(ent);
                }
                return;
            }

            feral.FeralChance = Math.Min(1f, feral.FeralChance + 0.1f);
            _popup.PopupEntity(Loc.GetString("misfits-ghoul-feral-critical"), ent, ent);
            _stun.TryKnockdown(ent.Owner, Interval, false);
            _jitter.DoJitter(ent, WarningInterval, false);
            Emote(ent, "misfits-ghoul-feral-critical-others");
            _audio.PlayPvs(feral.DangerSounds, ent);
        }
        else if (feral.CurrentFeral >= feral.DangerThreshold)
        {
            var snarls = _random.Prob(0.5f);
            _popup.PopupEntity(Loc.GetString(snarls ? "misfits-ghoul-feral-danger2" : "misfits-ghoul-feral-danger1"), ent, ent);
            _jitter.DoJitter(ent, Interval, false);
            Emote(ent, snarls ? "misfits-ghoul-feral-danger2-others" : "misfits-ghoul-feral-danger1-others");
            if (snarls)
                _audio.PlayPvs(feral.DangerSounds, ent);
        }
        else if (feral.CurrentFeral >= feral.WarningThreshold)
        {
            _popup.PopupEntity(Loc.GetString("misfits-ghoul-feral-warning"), ent, ent);
        }
    }

    private void Emote(EntityUid ent, LocId text) => _chat.TrySendInGameICMessage(ent, Loc.GetString(text),
        InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);

    private void OnExamine(Entity<FeralGhoulifyOverTimeComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.CurrentFeral >= ent.Comp.ExamineThreshold)
            args.PushMarkup(Loc.GetString("misfits-ghoul-feral-examine", ("target", Identity.Entity(ent, EntityManager))));
    }
}
