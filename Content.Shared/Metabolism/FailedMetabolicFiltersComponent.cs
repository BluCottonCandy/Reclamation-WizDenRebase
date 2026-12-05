// SPDX-License-Identifier: AGPL-3.0-only
using Robust.Shared.GameStates;

namespace Content.Shared.Metabolism;

/// <summary>
/// The body is missing an expected filter or all its filters of that kind have failed.
/// The presence of this component suspends all stages of reagent metabolism.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FailedMetabolicFiltersComponent : Component
{
    [DataField] public int Count;
}
