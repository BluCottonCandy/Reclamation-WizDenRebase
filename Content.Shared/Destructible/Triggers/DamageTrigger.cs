using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared.Destructible.Thresholds.Triggers;

/// <summary>
/// A trigger that will activate when the total amount of damage received
/// is above the specified threshold.
/// </summary>
[Serializable, NetSerializable]
[DataDefinition]
public sealed partial class DamageTrigger : IThresholdTrigger
{
    /// <summary>
    /// The amount of damage at which this threshold will trigger.
    /// </summary>
    [DataField(required: true)]
    public FixedPoint2 Damage = default!;

    /// <summary>
    /// Exclusive upper limit for a break stage that a large hit can skip.
    /// </summary>
    [DataField]
    public FixedPoint2? BelowDamage;

    public bool Reached(Entity<DamageableComponent> damageable, SharedDestructibleSystem system)
    {
        var total = system.Damageable.GetTotalDamage(damageable.AsNullable());
        return total >= Damage && (BelowDamage is not { } limit || total < limit);
    }

    public int CompareTo(IThresholdTrigger? other)
    {
        if (other is DamageTrigger trigger)
        {
            var lower = Damage.CompareTo(trigger.Damage);
            return lower != 0 ? lower : Nullable.Compare(BelowDamage, trigger.BelowDamage);
        }

        return 0;
    }

    public bool Equals(IThresholdTrigger? other)
    {
        return other is DamageTrigger trigger && trigger.Damage == Damage && trigger.BelowDamage == BelowDamage;
    }
}
