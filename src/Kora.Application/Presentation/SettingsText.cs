using Kora.Application.Configuration;
using Kora.Core.Communication;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Voice;

namespace Kora.Application.Presentation;

internal static class SettingsText
{
    /// <summary>How to load a setting that this window hasn't read yet; every such setting has Refresh in its actions menu.</summary>
    internal const string RefreshFromActionsMenu = "choose Refresh from this setting's actions menu (the gear icon on the right)";

    public static string ResponseMode(ResponseOutputMode mode) => mode switch
    {
        ResponseOutputMode.VisualOnly => "Text only",
        ResponseOutputMode.VoiceOnly => "Speech only",
        ResponseOutputMode.Hybrid => "Text and speech",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string ProviderMode(ModelProviderMode mode) => mode switch
    {
        ModelProviderMode.Unknown => "Unavailable",
        ModelProviderMode.LocalOnly => "On-device only",
        ModelProviderMode.LocalFirst => "Prefer on-device",
        ModelProviderMode.HostedPreferred => "Prefer online",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string CallFeedback(InCallFeedbackMode mode) => mode switch
    {
        InCallFeedbackMode.UI => "Text only",
        InCallFeedbackMode.Voice => "Speech only",
        InCallFeedbackMode.Both => "Text and speech",
        InCallFeedbackMode.Inherit => "Use normal response settings",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string Service(ProviderService service) => service switch
    {
        ProviderService.Unset => "Not selected",
        ProviderService.Local => "On-device (Ollama)",
        ProviderService.Copilot => "GitHub Copilot",
        ProviderService.Claude => "Claude",
        ProviderService.Codex => "Codex",
        _ => throw new ArgumentOutOfRangeException(nameof(service)),
    };

    public static string CaptionPlacement(SpeechCaptionPlacement placement) => placement switch
    {
        SpeechCaptionPlacement.BottomRight => "Bottom right",
        SpeechCaptionPlacement.BottomLeft => "Bottom left",
        SpeechCaptionPlacement.TopRight => "Top right",
        SpeechCaptionPlacement.TopLeft => "Top left",
        _ => throw new ArgumentOutOfRangeException(nameof(placement)),
    };

    public static string SpeechInputResource(Kora.Core.Voice.SpeechInputResource resource) => resource switch
    {
        Kora.Core.Voice.SpeechInputResource.WindowsManaged => "Let Windows manage resources",
        Kora.Core.Voice.SpeechInputResource.Cpu => "Use the processor (CPU)",
        Kora.Core.Voice.SpeechInputResource.Gpu => "Use the graphics processor (GPU)",
        _ => throw new ArgumentOutOfRangeException(nameof(resource)),
    };

    public static string SpeechInputResidency(Kora.Core.Voice.SpeechInputResidency residency) => residency switch
    {
        Kora.Core.Voice.SpeechInputResidency.CaptureLifetime => "Unload after each capture",
        Kora.Core.Voice.SpeechInputResidency.KeepLoaded => "Keep loaded between captures",
        _ => throw new ArgumentOutOfRangeException(nameof(residency)),
    };

    public static string Describe(DiagnosticRetentionState state) => state.Effective is { } days
        ? $"{days.Days} days for new diagnostic records. {Source(state.Source)}"
        : Unavailable(state.Recovery);

    public static string Describe(AuditRetentionState state) => state.Effective is { } days
        ? $"{days.Days} days for new security records. {Source(state.Source)}"
        : Unavailable(state.Recovery);

    public static string Describe(PlaybackVolumeState state) => state.Effective is { } volume
        ? $"{volume.Percent}%. {Source(state.Source)}" + (volume.AllowsSpeech ? string.Empty : " Speech is off; responses appear on screen.")
        : Unavailable(state.Recovery);

    public static string Describe(WindowsSpeechRateState state) => state.Effective is { } rate
        ? $"Windows voice speed: {rate.Value}. {Source(state.Source)}"
        : Unavailable(state.Recovery);

    public static string Describe(OutputDeviceCommandResult state) =>
        (state.Available ? "Speaker ready. " : state.Muted
            ? "The speaker is muted; responses appear on screen. " : "Speaker unavailable. ")
        + Source(state.Source)
        + (state.Recovery is { } recovery ? " " + recovery : string.Empty);

    public static string Describe(ResponseModeCommandResult state) => state.Available && state.Desired is { } mode
        ? $"{ResponseMode(mode)}. {Source(state.Source)}"
        : Unavailable(state.Recovery);

    public static string Describe(ProviderModeCommandResult state) => state.Available && state.Desired is { } mode
        ? $"{ProviderMode(mode)} for new sessions. {Source(state.Source)}"
        : Unavailable(state.Recovery);

    public static string Describe(InCallFeedbackCommandResult state) => state.Available && state.Desired is { } mode
        ? $"{CallFeedback(mode)}. {Source(state.Source)}"
            + (state.Applied ? " Applies to the current call." : " Not currently applied.")
            + (state.MandatoryVisual ? " The full response must remain on screen." : string.Empty)
        : Unavailable(state.Recovery);

    public static string Describe(SpeechTextState state) => state.Available && state.Effective is { } mode
        ? (mode switch
        {
            SpeechTextMode.Off => "Captions are off. ",
            SpeechTextMode.CurrentSentence => "Current sentence captions are requested. They require verified sentence timing for the selected playback profile; otherwise the complete answer remains on screen. Choose Show spoken words in the Speech captions setting to use whole-utterance captions. ",
            _ => "Show the words I speak. ",
        }) + Source(state.Source)
            + " Word emphasis saved: " + (state.SavedCaptionOptions is { } savedCaption
                ? savedCaption.WordEmphasis ? "on" : "off" : "not saved")
            + "; effective preference: " + (state.EffectiveCaptionOptions?.WordEmphasis == true ? "on" : "off")
            + ". Word emphasis needs verified timing for the selected voice and playback profile. Without it, captions keep ordinary text."
        : Unavailable(state.Recovery);

    public static string Describe(ProviderProfileConfigurationState state, ProviderCapabilityCatalogue? catalogue = null)
    {
        if (!state.ConfigurationAvailable) { return Unavailable(state.Recovery); }
        var service = state.Desired?.Service ?? ProviderService.Unset;
        if (service == ProviderService.Codex)
        { return "Your saved service is no longer supported. Choose a provider and model for new chats."; }
        return $"Provider for new chats: {Service(service)}. "
            + (state.Effective is { } profile
                ? Describe(profile, catalogue)
                : "No model is ready to use with these settings."
                    + (state.Desired?.For(service) is { } retained
                        ? " Your saved choice is kept: " + Describe(retained, catalogue) + " No replacement was selected."
                        : " Choose a provider and an available model for new chats."))
            + " " + Source(state.Saved is null ? "default" : "saved");
    }

    public static string Describe(ProviderProfileTuple profile, ProviderCapabilityCatalogue? catalogue = null,
        bool distinguishChoices = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // Labels describe this observed snapshot, not present-time availability or permission to use a model.
        if (catalogue is null || ProviderProfileRules.Resolve(profile, catalogue, catalogue.ObservedAt) is not { } model)
        {
            return "The model and option names cannot be confirmed for this account. "
                + "Use Refresh selected service in the For new chats actions menu.";
        }
        var reasoning = model.Reasoning.Single(option => option.Id == profile.Reasoning);
        var context = model.Context.Single(option => option.Id == profile.Context);
        var modelLabel = model.Label;
        var reasoningLabel = reasoning.Label;
        var contextLabel = context.Label;
        if (distinguishChoices && catalogue.Models.Count(item =>
            string.Equals(item.Label, model.Label, StringComparison.OrdinalIgnoreCase)) is > 1)
        { modelLabel += $" ({model.Id.Value})"; }
        if (distinguishChoices && model.Reasoning.Count(option =>
            string.Equals(option.Label, reasoning.Label, StringComparison.OrdinalIgnoreCase)) > 1)
        { reasoningLabel += $" ({reasoning.Id.Value})"; }
        if (distinguishChoices && model.Context.Count(option =>
            string.Equals(option.Label, context.Label, StringComparison.OrdinalIgnoreCase)) > 1)
        { contextLabel += $" ({context.Id.Value})"; }
        return $"Model: {modelLabel}; thinking level: {reasoningLabel}; conversation size: {contextLabel}.";
    }

    public static string Describe(SpeechConfigurationState state) =>
        (state.IsAvailable ? $"Voice: {state.EffectiveVoice!.Name}. " + Source(state.IsSaved ? "saved" : "default")
            : Unavailable(state.Recovery))
        + (state.SummaryLimits is { } limits
            ? $" Spoken summary limits: {limits.Sentences} sentences and {limits.Words} words"
                + (state.AreSummaryLimitsSaved ? " (saved limits on this device; next ordinary speech)."
                    : " (unsaved defaults; next ordinary speech).")
            : " Spoken summary limits are unavailable. " + state.SummaryLimitsRecovery);

    public static string Describe(AppearanceOptionState state) => state.IsSaved
        ? "Appearance setting saved on this device."
        : "No saved preference for this appearance setting.";

    private static string Source(string source) => source switch
    {
        "default" => "Using the default.",
        "saved" => "Saved on this device.",
        _ => "Current setting on this device.",
    };

    private static string Unavailable(string? recovery) =>
        "This setting could not be used."
        + (string.IsNullOrWhiteSpace(recovery) ? " The cause and a safe recovery action are not known for this state." : " " + recovery);
}
