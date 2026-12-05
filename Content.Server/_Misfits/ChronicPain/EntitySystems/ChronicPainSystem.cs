// #Misfits Change - Ported from Delta-V chronic pain system
using Content.Server.Chat.Managers;
using Content.Shared._Misfits.ChronicPain.Components;
using Content.Shared._Misfits.ChronicPain.EntitySystems;
using Content.Shared.Chat;
using Robust.Server.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Player;

namespace Content.Server._Misfits.ChronicPain.EntitySystems;

/// <summary>
///     Server-side chronic pain handler. Sends pain messages as private emote-channel
///     messages so only the affected player sees them — no visible popup to others.
/// </summary>
public sealed partial class ChronicPainSystem : SharedChronicPainSystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;

    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    private TimeSpan _nextScan;

    // #Misfits Change — send as a private self-emote (ChatChannel.Emotes to the owning session only)
    private void ShowPainEffect(Entity<ChronicPainComponent> entity, string message)
    {
        if (!_playerManager.TryGetSessionByEntity(entity.Owner, out var session))
            return;

        _chatManager.ChatMessageToOne(
            ChatChannel.Emotes,
            message,
            message,
            EntityUid.Invalid,
            false,
            session.Channel);
    }

    private void ShowPainPopup(Entity<ChronicPainComponent> entity)
    {
        if (IsChronicPainSuppressed((entity.Owner, entity.Comp)))
            return;

        if (!_prototypes.TryIndex(entity.Comp.DatasetPrototype, out var dataset))
            return;

        var effects = dataset.Values;
        if (effects.Count == 0)
            return;

        var message = Loc.GetString(_random.Pick(effects));
        // #Misfits Change — delegate display to the server override (private emote, self-only)
        ShowPainEffect(entity, message);

        var delaySeconds = _random.NextDouble()
            * (entity.Comp.MaximumPopupDelay - entity.Comp.MinimumPopupDelay).TotalSeconds
            + entity.Comp.MinimumPopupDelay.TotalSeconds;
        entity.Comp.NextPopupTime = Timing.CurTime + TimeSpan.FromSeconds(delaySeconds);
    }

    public override void Update(float frameTime)
    {
        var curTime = Timing.CurTime;
        if (curTime < _nextScan)
            return;
        _nextScan = curTime + TimeSpan.FromSeconds(5);
        var query = EntityQueryEnumerator<ChronicPainComponent, ActorComponent>();

        while (query.MoveNext(out var uid, out var component, out _))
        {
            if (curTime < component.NextUpdateTime)
                continue;

            if (curTime >= component.NextPopupTime)
                ShowPainPopup((uid, component));

            component.NextUpdateTime = curTime + TimeSpan.FromSeconds(5);
        }
    }
}
