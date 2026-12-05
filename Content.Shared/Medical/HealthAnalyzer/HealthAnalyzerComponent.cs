using Content.Shared.Medical.Cryogenics;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared.Medical.HealthAnalyzer;

/// <summary>
/// After scanning, retrieves the target Uid to use with its related UI.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(HealthAnalyzerSystem), typeof(SharedCryoPodSystem))]
public sealed partial class HealthAnalyzerComponent : Component
{
    /// <summary>Whether the monitor must draw power from a cell while open.</summary>
    [DataField]
    public bool RequiresPower;

    /// <summary>Standalone analyzers can be used in-hand to inspect their holder.</summary>
    [DataField]
    public bool SelfScanOnUse;

    /// <summary>
    /// How long it takes to scan someone.
    /// </summary>
    [DataField]
    public TimeSpan ScanDelay = TimeSpan.FromSeconds(0.8);

    /// <summary>
    /// The maximum range in tiles at which the analyzer can receive continuous updates, a value of null will be infinite range.
    /// </summary>
    [DataField]
    public float? MaxScanRange = 2.5f;

    /// <summary>
    /// Sound played on scanning begin.
    /// </summary>
    [DataField]
    public SoundSpecifier? ScanningBeginSound;

    /// <summary>
    /// Sound played on scanning end.
    /// </summary>
    [DataField]
    public SoundSpecifier ScanningEndSound = new SoundPathSpecifier("/Audio/Items/Medical/healthscanner.ogg");

    /// <summary>
    /// Whether to show up the popup.
    /// </summary>
    [DataField]
    public bool Silent;
}
