// SPDX-License-Identifier: AGPL-3.0-only
// From BluCottonCandy/Reclamation-Project, Content.Shared/_Misfits/Special/SpecialEvents.cs
namespace Content.Shared._Misfits.Special;

/// <summary>
/// Raised whenever a character's effective SPECIAL values may have changed.
/// </summary>
[ByRefEvent]
public readonly record struct SpecialChangedEvent(EntityUid ChangedEntity);

/// <summary>
/// Raised before cached stat side effects should be removed from a deleted component.
/// </summary>
[ByRefEvent]
public readonly record struct SpecialShutdownEvent(EntityUid Entity);
