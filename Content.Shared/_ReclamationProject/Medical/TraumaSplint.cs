// SPDX-License-Identifier: AGPL-3.0-only
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._ReclamationProject.Medical;

[RegisterComponent]
public sealed partial class TraumaSplintComponent : Component;

[Serializable, NetSerializable]
public sealed partial class TraumaSplintDoAfterEvent : DoAfterEvent
{
    [DataField] public NetEntity Part;
    public override DoAfterEvent Clone() => new TraumaSplintDoAfterEvent { Part = Part };
}
