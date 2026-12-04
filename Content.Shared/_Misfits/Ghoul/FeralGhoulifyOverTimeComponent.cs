using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Misfits.Ghoul;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class FeralGhoulifyOverTimeComponent : Component
{
    [DataField] public float FeralPerSecond = 0.06f;
    [DataField] public float CurrentFeral;
    [DataField] public float FeralChance;
    [DataField] public float WarningThreshold = 40f;
    [DataField] public float ExamineThreshold = 50f;
    [DataField] public float DangerThreshold = 80f;
    [DataField] public float FeralThreshold = 100f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWarning;

    [DataField] public SoundSpecifier DangerSounds = new SoundCollectionSpecifier("N14GhoulIdle",
        AudioParams.Default.WithVolume(-13f).WithMaxDistance(10f));
}
