using System.Linq;
using Content.Server.Chat.Managers;
using Content.Shared._Misfits.Hallucinations;
using Content.Shared.Chat;
using Content.Shared.Dataset;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Misfits.Hallucinations;

public sealed partial class MentalParacusiaSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popups = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly ProtoId<LocalizedDatasetPrototype> Flavor = "ParacusiaHallucinations";
    private static readonly ProtoId<LocalizedDatasetPrototype> Whispers = "ParacusiaWhispers";
    private static readonly ProtoId<LocalizedDatasetPrototype> Names = "NamesFirst";
    private static readonly SoundSpecifier Step = new SoundCollectionSpecifier("FootstepFloor", AudioParams.Default.WithVolume(-4));
    private static readonly SoundSpecifier Shot = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/pistol.ogg", AudioParams.Default.WithVolume(-8));
    private static readonly SoundSpecifier WhisperSound = new SoundPathSpecifier("/Audio/Effects/clang.ogg", AudioParams.Default.WithVolume(-12));
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        SubscribeLocalEvent<MisfitsParacusiaComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<MisfitsParacusiaComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.CurrentLevel != 0)
            return;

        ent.Comp.StartTime = _timing.CurTime;
        ent.Comp.CurrentLevel = 1;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + TimeSpan.FromMilliseconds(500);
        var query = EntityQueryEnumerator<MisfitsParacusiaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var trait, out var actor))
        {
            if (now < trait.NextEvent)
                continue;
            trait.CurrentLevel = TierAt(now - trait.StartTime);
            trait.NextEvent = now + TimeSpan.FromSeconds(_random.NextFloat(12f, 40f) / trait.CurrentLevel);
            PlayEpisode(uid, trait, actor);
        }
    }

    public static int TierAt(TimeSpan elapsed) => elapsed.TotalMinutes switch
    {
        >= 60 => 4,
        >= 30 => 3,
        >= 10 => 2,
        _ => 1,
    };

    private void PlayEpisode(EntityUid user, MisfitsParacusiaComponent trait, ActorComponent actor)
    {
        var roll = _random.NextFloat();
        if (trait.CurrentLevel >= 3)
        {
            if (roll < 0.4f)
            {
                var whisper = DrawLine(trait, Whispers);
                _chat.ChatMessageToOne(ChatChannel.Emotes, whisper,
                    $"[italic]{FormattedMessage.EscapeText(whisper)}[/italic]", user, false, actor.PlayerSession.Channel);
                _audio.PlayEntity(WhisperSound, user, user);
                return;
            }
            if (roll < 0.55f)
            {
                SendVoice(user, actor, RandomName(), DrawLine(trait, Flavor));
                return;
            }
            if (roll < 0.7f && trait.Heard.Count > 0)
            {
                var index = _random.Next(trait.Heard.Count);
                var echo = trait.Heard.ElementAt(index);
                if (trait.Heard.Count > 1 && trait.LastEcho == echo)
                    echo = trait.Heard.ElementAt((index + 1) % trait.Heard.Count);
                trait.LastEcho = echo;
                SendVoice(user, actor, _random.Prob(0.3f) ? RandomName() : echo.Speaker, echo.Words);
                return;
            }
        }
        else if (trait.CurrentLevel == 2)
        {
            if (roll < 0.45f)
                _audio.PlayEntity(_random.Prob(0.5f) ? Step : Shot, user, user);
            else if (roll < 0.65f)
            {
                SendVoice(user, actor, RandomName(), DrawLine(trait, Flavor));
                return;
            }
        }
        _popups.PopupEntity(DrawLine(trait, Flavor), user, user, PopupType.SmallCaution);
    }

    private void SendVoice(EntityUid user, ActorComponent actor, string speaker, string words)
    {
        var wrapped = Loc.GetString("paracusia-voice", ("speaker", FormattedMessage.EscapeText(speaker)),
            ("words", FormattedMessage.EscapeText(words)));
        _chat.ChatMessageToOne(ChatChannel.Local, words, wrapped, user, false, actor.PlayerSession.Channel);
    }

    private string RandomName()
    {
        var values = ProtoMan.Index(Names).Values;
        return Loc.GetString(values[_random.Next(values.Count)]);
    }

    private string DrawLine(MisfitsParacusiaComponent trait, ProtoId<LocalizedDatasetPrototype> dataset)
    {
        var values = ProtoMan.Index(dataset).Values;
        if (!trait.LineOrder.TryGetValue(dataset.Id, out var order) || order.Count == 0)
        {
            var indices = Enumerable.Range(0, values.Count).ToList();
            _random.Shuffle(indices);
            order = new Queue<int>(indices);
            trait.LineOrder[dataset.Id] = order;
        }
        return Loc.GetString(values[order.Dequeue()]);
    }
}
