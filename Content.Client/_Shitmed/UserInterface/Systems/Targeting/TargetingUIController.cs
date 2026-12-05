using Content.Client.Gameplay;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Shared._Shitmed.Targeting;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controllers;

namespace Content.Client._Shitmed.UserInterface.Systems.Targeting;

public sealed class TargetingUIController : UIController, IOnStateEntered<GameplayState>
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IEntityNetworkManager _network = default!;
    [Dependency] private readonly IPlayerManager _players = default!;

    private TargetingControl? Doll => UIManager.GetActiveUIWidgetOrNull<TargetingControl>();

    public void OnStateEntered(GameplayState state) => Refresh();

    public void Hide() => Doll?.SetTargetDollVisible(false);

    public void Refresh()
    {
        if (Doll is not {} doll)
            return;
        var hasAim = _entities.TryGetComponent<TargetingComponent>(_players.LocalEntity, out var target);
        doll.SetTargetDollVisible(hasAim);
        if (hasAim)
            doll.SetBodyPartsVisible(target!.Target);
    }

    public void CycleTarget(TargetBodyPart part)
    {
        if (!_entities.HasComponent<TargetingComponent>(_players.LocalEntity))
            return;
        _network.SendSystemNetworkMessage(new SelectTargetPartEvent(part));
        Doll?.SetBodyPartsVisible(part);
    }
}
