using Content.Shared._NC.Radio;
using Content.Shared.Radio.Components;
using Robust.Server.GameObjects;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class TunableRadioSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private RadioDeviceSystem _devices = default!;

    [SubscribeLocalEvent]
    private void OnOpen(Entity<TunableRadioComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (Equals(args.UiKey, HandheldRadioUiKey.Key))
            UpdateUi(ent);
    }

    [SubscribeLocalEvent]
    private void OnFrequency(Entity<TunableRadioComponent> ent, ref SelectHandheldRadioFrequencyMessage args)
    {
        if (args.Frequency is >= TunableRadioComponent.MinFrequency and <= TunableRadioComponent.MaxFrequency)
        {
            ent.Comp.Frequency = args.Frequency;
            Dirty(ent);
        }
        UpdateUi(ent);
    }

    [SubscribeLocalEvent]
    private void OnMic(Entity<TunableRadioComponent> ent, ref ToggleHandheldRadioMicMessage args)
    {
        _devices.SetMicrophoneEnabled(ent.Owner, args.Actor, args.Enabled, true);
        UpdateUi(ent);
    }

    [SubscribeLocalEvent]
    private void OnSpeaker(Entity<TunableRadioComponent> ent, ref ToggleHandheldRadioSpeakerMessage args)
    {
        if (!HasComp<HeadsetComponent>(ent) && HasComp<RadioSpeakerComponent>(ent))
            _devices.SetSpeakerEnabled(ent.Owner, args.Actor, args.Enabled, true);
        UpdateUi(ent);
    }

    private void UpdateUi(Entity<TunableRadioComponent> ent)
    {
        _ui.SetUiState(ent.Owner, HandheldRadioUiKey.Key, new HandheldRadioBoundUIState(
            TryComp<RadioMicrophoneComponent>(ent, out var mic) && mic.Enabled,
            TryComp<RadioSpeakerComponent>(ent, out var speaker) && speaker.Enabled,
            ent.Comp.Frequency, HasComp<HeadsetComponent>(ent)));
    }
}
