using Robust.Shared.GameStates;

namespace Content.Shared._ReclamationProject.Hallucinations;

/// <summary>Perceived injury during a private encounter. Separate from actual medical damage.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class HallucinationPainComponent : Component
{
    [AutoNetworkedField] public float Amount;
    [AutoNetworkedField] public bool Collapsing;
    public Guid Encounter;
    public TimeSpan Expires;
    public TimeSpan NextHitAt;
}

[RegisterComponent]
public sealed partial class HallucinationCollapseComponent : Component;
