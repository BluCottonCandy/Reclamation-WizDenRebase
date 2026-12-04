using Content.Shared._Shitmed.Targeting;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Client._Shitmed.UserInterface.Systems.Targeting;

public sealed partial class ClientTargetingSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<TargetingComponent, LocalPlayerAttachedEvent>((_, _, _) => Controller.Refresh());
        SubscribeLocalEvent<TargetingComponent, LocalPlayerDetachedEvent>((_, _, _) => Controller.Hide());
        SubscribeLocalEvent<TargetingComponent, AfterAutoHandleStateEvent>(OnSelectionChanged);
    }

    private TargetingUIController Controller => _ui.GetUIController<TargetingUIController>();

    private void OnSelectionChanged(Entity<TargetingComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        if (_players.LocalEntity == entity.Owner)
            Controller.Refresh();
    }
}
