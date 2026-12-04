using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._ReclamationProject.Hallucinations;

/// <summary>Appearance and sound only. A visual copy never receives weapon, damage, or AI components.</summary>
[RegisterComponent]
public sealed partial class HallucinationEnemyComponent : Component
{
    [DataField] public SoundSpecifier? AggroVoice;
    [DataField] public SoundSpecifier? IdleVoice;
    [DataField] public float MinVoiceDelay = 10;
    [DataField] public float MaxVoiceDelay = 60;
    [DataField] public EntProtoId Projectile = "ReclamationPhantomBullet";
    [DataField] public EntProtoId Animation = "WeaponArcPunch";
    [DataField] public SoundSpecifier? Swing;
    [DataField] public SoundSpecifier? Gunshot;
    [DataField] public float AttackRate = 1;
    [DataField] public Angle Angle;
    [DataField] public float Range = 0.85f;
    [DataField] public Dictionary<string, PrototypeLayerData> MovementLayers = new();
    [DataField] public Dictionary<string, PrototypeLayerData> NoMovementLayers = new();
}
