using Kora.Core.Voice;

namespace Kora.Core.Configuration.RegisteredSettings;

/// <summary>The closed subset admitted for inert model suggestions, not a registry of write authority.</summary>
public static class RegisteredSettingRegistry
{
    public static IReadOnlyList<RegisteredSettingDescriptor> Settings { get; } = Array.AsReadOnly(
    [
        Appearance(RegisteredSetting.Theme, AppearanceOption.Theme),
        Appearance(RegisteredSetting.ReaderTextScale, AppearanceOption.ReaderTextScale),
        new(RegisteredSetting.SummaryWords, SpeechOptionRegistry.Get(SpeechOption.SummaryWords).Id,
            "future ordinary spoken summary word cap", "words", 1, SpokenSummaryLimits.MaximumWords, false),
        new(RegisteredSetting.SummarySentences, SpeechOptionRegistry.Get(SpeechOption.SummarySentences).Id,
            "future ordinary spoken summary sentence cap", "sentences", 1, SpokenSummaryLimits.MaximumSentences, false),
        new(RegisteredSetting.PlaybackVolume, "settings.speech-audio.output.playback-volume",
            "future Kora-only speech volume, never system/device/call volume", "percent",
            0, PlaybackVolume.MaximumPercent, false),
        new(RegisteredSetting.ResponseMode, "settings.responses.output.default-mode",
            "future response output preference with mandatory full visual, privacy and call exceptions", "mode",
            null, null, false),
        Appearance(RegisteredSetting.PresenceDisplay, AppearanceOption.PresenceDisplay),
        Appearance(RegisteredSetting.PresenceTimeout, AppearanceOption.PresenceTimeout),
        Appearance(RegisteredSetting.PresenceSize, AppearanceOption.PresenceSize),
        Appearance(RegisteredSetting.DotSize, AppearanceOption.DotSize),
        Appearance(RegisteredSetting.DotDensity, AppearanceOption.DotDensity),
        Appearance(RegisteredSetting.MovementSpeed, AppearanceOption.MovementSpeed),
        Appearance(RegisteredSetting.SpeechScaling, AppearanceOption.SpeechScaling),
        Appearance(RegisteredSetting.SpeechScaleAmount, AppearanceOption.SpeechScaleAmount),
        new(RegisteredSetting.WindowsSpeechRate, "settings.speech-audio.output.windows-rate",
            "future Windows-provider-native speech rate only; Kokoro unchanged", "Windows native units",
            WindowsSpeechRate.Minimum, WindowsSpeechRate.Maximum, false),
        Appearance(RegisteredSetting.ResponseTimeout, AppearanceOption.ResponseTimeout),
        Appearance(RegisteredSetting.ReducedMotion, AppearanceOption.ReducedMotion),
        new(RegisteredSetting.SpeechVoice, SpeechOptionRegistry.Get(SpeechOption.Voice).Id,
            "future speech using one exact already installed provider and voice pair", "qualified installed ID",
            null, null, false),
        new(RegisteredSetting.CommandStartWait, VoiceCaptureTiming.CommandStartId,
            "command speech-start wait for future eligible captures only", "seconds", null, null, false),
        new(RegisteredSetting.ReplyStartWait, VoiceCaptureTiming.ReplyStartId,
            "reply speech-start wait for future eligible captures only", "seconds", null, null, false),
        new(RegisteredSetting.TrailingSilence, VoiceCaptureTiming.TrailingSilenceId,
            "trailing silence for future eligible captures only", "seconds", null, null, false),
        new(RegisteredSetting.QuietHours, "settings.speech-audio.quiet-hours.quiet-hours",
            "future already-consented proactive completion speech only; ordinary requested answers and listening unchanged",
            "weekly schedule", null, null, false),
        new(RegisteredSetting.DetailPresentation, "settings.responses.presentation.detail-presentation",
            "future eligible detail presentation only; no retained answer opening or replay", "mode", null, null, false),
        new(RegisteredSetting.MaximumCapture, VoiceCaptureTiming.MaximumCaptureId,
            "maximum duration for future eligible captures only, never listening or review authority", "seconds", null, null, false),
        new(RegisteredSetting.OrdinaryTurnDeadline, "settings.sessions.execution.active-deadline-minutes",
            "future ordinary turn check-in interval only; running turns and their check-ins unchanged",
            "minutes", OrdinaryTurnDeadline.MinimumMinutes, OrdinaryTurnDeadline.MaximumMinutes, false),
    ]);

    public static RegisteredSettingDescriptor Get(RegisteredSetting setting) =>
        Settings.Single(item => item.Setting == setting);

    private static RegisteredSettingDescriptor Appearance(RegisteredSetting setting, AppearanceOption option)
    {
        var descriptor = AppearanceOptionRegistry.Get(option);
        return new(setting, descriptor.Id, descriptor.Description, descriptor.Units,
            descriptor.Minimum, descriptor.Maximum, false);
    }
}
