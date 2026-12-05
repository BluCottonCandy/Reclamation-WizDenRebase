using Content.Shared.Body;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Shared._Shitmed.Targeting;

[Serializable, NetSerializable]
public sealed class SelectTargetPartEvent(TargetBodyPart part) : EntityEventArgs
{
    public readonly TargetBodyPart Part = part;
}

public sealed partial class AimedHitSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;

    public override void Initialize()
    {
        SubscribeNetworkEvent<SelectTargetPartEvent>((msg, args) =>
        {
            if (args.SenderSession.AttachedEntity is {} user)
                SelectPart(user, msg.Part);
        });
    }

    public void SelectPart(EntityUid user, TargetBodyPart part)
    {
        if (!TryComp<TargetingComponent>(user, out var aim) || aim.Target == part || Category(part) == null)
            return;
        aim.Target = part;
        Dirty(user, aim);
    }

    public bool TryResolveAim(EntityUid? attacker, EntityUid patient, out TargetBodyPart part, out EntityUid organ)
    {
        part = TargetBodyPart.Torso;
        organ = default;
        if (!TryComp<TargetingComponent>(attacker, out var aim) || !HasComp<TargetingComponent>(patient))
            return false;

        part = aim.Target;
        return TryFindLimb(patient, part, out organ);
    }

    public bool TryFindLimb(EntityUid patient, TargetBodyPart part, out EntityUid organ)
    {
        var category = Category(part);
        organ = default;
        if (category == null)
            return false;

        foreach (var candidate in _body.EnumerateOrgans<OrganComponent>(patient))
        {
            if (candidate.Comp1.Category?.Id != category)
                continue;

            organ = candidate.Owner;
            return true;
        }
        return false;
    }

    public static float Multiplier(TargetBodyPart part) => part switch
    {
        TargetBodyPart.Head => 0.5f,
        TargetBodyPart.Torso => 1f,
        _ => 0.7f,
    };

    public static string? Category(TargetBodyPart part) => part switch
    {
        TargetBodyPart.Head => "Head",
        TargetBodyPart.Torso => "Torso",
        TargetBodyPart.LeftArm => "ArmLeft",
        TargetBodyPart.RightArm => "ArmRight",
        TargetBodyPart.LeftHand => "HandLeft",
        TargetBodyPart.RightHand => "HandRight",
        TargetBodyPart.LeftLeg => "LegLeft",
        TargetBodyPart.RightLeg => "LegRight",
        TargetBodyPart.LeftFoot => "FootLeft",
        TargetBodyPart.RightFoot => "FootRight",
        _ => null,
    };
}
