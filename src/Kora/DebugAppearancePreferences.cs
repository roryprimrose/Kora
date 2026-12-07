#if DEBUG
using Kora.Application.Configuration;
using Kora.Core.Configuration;

namespace Kora;

internal sealed class DebugAppearancePreferences(
    IAppearancePreferences saved,
    IReadOnlyDictionary<AppearanceOption, AppearanceValue> overrides,
    bool? alwaysShow,
    ResponseWindowTopmostMode? topmost, EscapeHidesKoraMode? escapeHides = null) : IAppearancePreferences
{
    public ApplicationThemeMode? LoadThemeMode()
    {
        var value = saved.LoadThemeMode();
        return overrides.TryGetValue(AppearanceOption.Theme, out var setting) && setting is AppearanceValue.Theme theme
            ? theme.Value : value;
    }

    public bool? LoadReducedMotionEnabled() => Toggle(AppearanceOption.ReducedMotion, saved.LoadReducedMotionEnabled());
    public bool? LoadConversationOnRight() => Toggle(AppearanceOption.ConversationOnRight, saved.LoadConversationOnRight());
    public bool? LoadNativePresenceRendererEnabled() => Toggle(AppearanceOption.NativePresenceRenderer, saved.LoadNativePresenceRendererEnabled());
    public bool? LoadPresenceDisplayEnabled() => Toggle(AppearanceOption.PresenceDisplay, saved.LoadPresenceDisplayEnabled());
    public bool? LoadPresenceSpeechScalingEnabled() => Toggle(AppearanceOption.SpeechScaling, saved.LoadPresenceSpeechScalingEnabled());
    public int? LoadPresenceTimeoutSeconds() => Number(AppearanceOption.PresenceTimeout, saved.LoadPresenceTimeoutSeconds());
    public int? LoadResponseTimeoutSeconds() => Number(AppearanceOption.ResponseTimeout, saved.LoadResponseTimeoutSeconds());
    public int? LoadPresenceSizePixels() => Number(AppearanceOption.PresenceSize, saved.LoadPresenceSizePixels());
    public int? LoadPresenceDotSizePercent() => Number(AppearanceOption.DotSize, saved.LoadPresenceDotSizePercent());
    public int? LoadPresenceDotDensityPercent() => Number(AppearanceOption.DotDensity, saved.LoadPresenceDotDensityPercent());
    public int? LoadPresenceMovementSpeedPercent() => Number(AppearanceOption.MovementSpeed, saved.LoadPresenceMovementSpeedPercent());
    public int? LoadPresenceSpeechScaleAmountPercent() => Number(AppearanceOption.SpeechScaleAmount, saved.LoadPresenceSpeechScaleAmountPercent());
    public int? LoadReaderTextScalePercent() => Number(AppearanceOption.ReaderTextScale, saved.LoadReaderTextScalePercent());
    public int? ReadBackReaderTextScalePercent() => saved.ReadBackReaderTextScalePercent();
    public PresencePosition? LoadPresencePosition() => saved.LoadPresencePosition();

    public ResponseWindowSettings? LoadResponseWindowSettings()
    {
        // Validate saved state even when an override replaces a field.
        var settings = saved.LoadResponseWindowSettings();
        if (alwaysShow is null && topmost is null && escapeHides is null) { return settings; }
        settings ??= ResponseWindowSettings.Default;
        return settings with { AlwaysShow = alwaysShow ?? settings.AlwaysShow, TopmostMode = topmost ?? settings.TopmostMode,
            EscapeHides = escapeHides ?? settings.EscapeHides };
    }

    public void SaveResponseWindowSettings(ResponseWindowSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (alwaysShow is { } visibility && settings.AlwaysShow != visibility) { Refuse(ResponseWindowCommand.AlwaysShowId); }
        if (topmost is { } mode && settings.TopmostMode != mode) { Refuse(ResponseWindowCommand.TopmostId); }
        if (escapeHides is { } escape && settings.EscapeHides != escape) { Refuse(ResponseWindowCommand.EscapeHidesId); }
        var original = saved.LoadResponseWindowSettings() ?? ResponseWindowSettings.Default;
        // Position and non-overridden fields may persist, never the effective CLI values.
        saved.SaveResponseWindowSettings(settings with
        {
            AlwaysShow = alwaysShow is null ? settings.AlwaysShow : original.AlwaysShow,
            TopmostMode = topmost is null ? settings.TopmostMode : original.TopmostMode,
            EscapeHides = escapeHides is null ? settings.EscapeHides : original.EscapeHides,
        });
    }

    public void SaveThemeMode(ApplicationThemeMode mode) => Write(AppearanceOption.Theme, () => saved.SaveThemeMode(mode));
    public void SaveReducedMotionEnabled(bool enabled) => Write(AppearanceOption.ReducedMotion, () => saved.SaveReducedMotionEnabled(enabled));
    public void SaveConversationOnRight(bool value) => Write(AppearanceOption.ConversationOnRight, () => saved.SaveConversationOnRight(value));
    public void SaveNativePresenceRendererEnabled(bool value) => Write(AppearanceOption.NativePresenceRenderer, () => saved.SaveNativePresenceRendererEnabled(value));
    public void SavePresenceDisplayEnabled(bool value) => Write(AppearanceOption.PresenceDisplay, () => saved.SavePresenceDisplayEnabled(value));
    public void SavePresenceTimeoutSeconds(int seconds) => Write(AppearanceOption.PresenceTimeout, () => saved.SavePresenceTimeoutSeconds(seconds));
    public void SaveResponseTimeoutSeconds(int seconds) => Write(AppearanceOption.ResponseTimeout, () => saved.SaveResponseTimeoutSeconds(seconds));
    public void SavePresenceSizePixels(int value) => Write(AppearanceOption.PresenceSize, () => saved.SavePresenceSizePixels(value));
    public void SavePresenceDotSizePercent(int value) => Write(AppearanceOption.DotSize, () => saved.SavePresenceDotSizePercent(value));
    public void SavePresenceDotDensityPercent(int value) => Write(AppearanceOption.DotDensity, () => saved.SavePresenceDotDensityPercent(value));
    public void SavePresenceMovementSpeedPercent(int value) => Write(AppearanceOption.MovementSpeed, () => saved.SavePresenceMovementSpeedPercent(value));
    public void SavePresenceSpeechScalingEnabled(bool value) => Write(AppearanceOption.SpeechScaling, () => saved.SavePresenceSpeechScalingEnabled(value));
    public void SavePresenceSpeechScaleAmountPercent(int value) => Write(AppearanceOption.SpeechScaleAmount, () => saved.SavePresenceSpeechScaleAmountPercent(value));
    public void SaveReaderTextScalePercent(int percent) => Write(AppearanceOption.ReaderTextScale, () => saved.SaveReaderTextScalePercent(percent));
    public void BeginReaderTextScaleWrite() => Write(AppearanceOption.ReaderTextScale, saved.BeginReaderTextScaleWrite);
    public void ConfirmReaderTextScaleWrite() => saved.ConfirmReaderTextScaleWrite();
    public void SavePresencePosition(PresencePosition position) => saved.SavePresencePosition(position);
    public void ResetRegisteredOption(AppearanceOption setting) => Write(setting, () => saved.ResetRegisteredOption(setting));

    private bool? Toggle(AppearanceOption option, bool? value) =>
        overrides.TryGetValue(option, out var setting) && setting is AppearanceValue.Toggle toggle ? toggle.Value : value;

    private int? Number(AppearanceOption option, int? value) =>
        overrides.TryGetValue(option, out var setting) && setting is AppearanceValue.Number number ? number.Value : value;

    private void Write(AppearanceOption option, Action write)
    {
        if (overrides.ContainsKey(option)) { Refuse(AppearanceOptionRegistry.Get(option).Id); }
        write();
    }

    private static void Refuse(string id) =>
        throw new InvalidOperationException($"The Debug CLI override for {id} is active. Restart without that argument before saving or resetting this setting.");
}
#endif
