using Content.Shared.Interaction.Events;

namespace Content.Shared._ReclamationProject.Hallucinations;

public sealed partial class HallucinationConsciousnessSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnConsciousAttempt(Entity<HallucinationPainComponent> body, ref ConsciousAttemptEvent args)
    {
        if (body.Comp.Collapsing)
            args.Cancelled = true;
    }
}
