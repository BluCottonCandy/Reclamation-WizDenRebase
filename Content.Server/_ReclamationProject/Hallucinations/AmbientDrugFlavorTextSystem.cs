using Content.Server._ReclamationProject.Symptoms;
using Content.Server.Chat.Managers;
using Content.Shared._ReclamationProject.Hallucinations;
using Content.Shared.Chat;
using Content.Shared.StatusEffectNew;
using Content.Shared._ReclamationProject.Symptoms;
using Robust.Shared.Prototypes;
using System.Linq;
using Content.Shared.EntityEffects;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._ReclamationProject.Hallucinations;

public sealed partial class AmbientDrugFlavorTextSystem : EntityEffectSystem<ActorComponent, AmbientDrugFlavorText>
{
    private static readonly Robust.Shared.Prototypes.ProtoId<SymptomSpeechPrototype> SymptomDrugHighId = "SymptomDrugHigh";
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SymptomSpeechSystem _speech = default!;

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    protected override void Effect(Entity<ActorComponent> ent, ref EntityEffectEvent<AmbientDrugFlavorText> args)
    {
        var flavor = args.Effect;
        if (flavor.MessageKeys.Count == 0)
            return;
        if (!HasComp<DrugHallucinationResistanceComponent>(ent) &&
            _prototypes.Index<SymptomSpeechPrototype>(SymptomDrugHighId).SourceMessages.Any(key => flavor.MessageKeys.Contains(key)))
            _status.TryUpdateStatusEffectDuration(ent, "ReclamationDrugHigh", TimeSpan.FromSeconds(5));
        var cooldowns = EnsureComp<DrugAmbienceCooldownComponent>(ent);
        if (cooldowns.NextAllowed.GetValueOrDefault(flavor.CooldownId) > _timing.CurTime)
            return;
        cooldowns.NextAllowed[flavor.CooldownId] = _timing.CurTime + TimeSpan.FromSeconds(flavor.Cooldown);
        var text = Loc.GetString(_random.Pick(flavor.MessageKeys));
        if (!_speech.TryReplaceNotification(ent, text))
            _chat.ChatMessageToOne(ChatChannel.Local, text, text, EntityUid.Invalid, false, ent.Comp.PlayerSession.Channel);
    }
}

[RegisterComponent]
public sealed partial class DrugAmbienceCooldownComponent : Component
{
    public readonly Dictionary<string, TimeSpan> NextAllowed = new();
}
