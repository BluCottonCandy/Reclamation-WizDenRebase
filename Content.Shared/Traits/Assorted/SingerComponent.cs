using Content.Shared.Actions;
using Robust.Shared.Prototypes;

namespace Content.Shared.Traits.Assorted;

[RegisterComponent]
public sealed partial class SingerComponent : Component
{
    [DataField] public EntProtoId ActionPrototype = "ActionReclamationSing";
    [DataField] public EntityUid? Action;
}

public sealed partial class SingActionEvent : InstantActionEvent;
