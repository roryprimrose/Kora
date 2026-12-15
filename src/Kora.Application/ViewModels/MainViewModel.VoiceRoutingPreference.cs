using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Conversation.SessionRouting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public sealed record OneOffDestinationChoice(OneOffDestination Value, string Label, string Phrase)
    {
        public override string ToString() => Label;
    }

    private VoiceRoutingConfigurationService? voiceRouting;
    private Func<bool> voiceRoutingNativeLifetime = static () => false;
    private bool voiceRoutingSettingActive;
    private int selectedVoiceContinuationMinutes = VoiceRoutingPreferences.DefaultContinuationMinutes;
    private int selectedVoiceFreshStartMinutes = VoiceRoutingPreferences.DefaultFreshStartMinutes;
    private OneOffDestinationChoice selectedOneOffDestination = OneOffDestinationChoices[0];

    public static IReadOnlyList<OneOffDestinationChoice> OneOffDestinationChoices { get; } =
    [
        new(OneOffDestination.NewChat, "A new session", "a new session"),
        new(OneOffDestination.QuickQuestions, "My \"Quick questions\" session", "your \"Quick questions\" session"),
        new(OneOffDestination.LastChat, "The last selected session", "the last selected session"),
    ];

    public int SelectedVoiceContinuationMinutes
    {
        get => selectedVoiceContinuationMinutes;
        set { if (SetProperty(ref selectedVoiceContinuationMinutes, value)) { OnPropertyChanged(nameof(IsVoiceRoutingDraftChanged)); } }
    }

    public int SelectedVoiceFreshStartMinutes
    {
        get => selectedVoiceFreshStartMinutes;
        set { if (SetProperty(ref selectedVoiceFreshStartMinutes, value)) { OnPropertyChanged(nameof(IsVoiceRoutingDraftChanged)); } }
    }

    public OneOffDestinationChoice SelectedOneOffDestination
    {
        get => selectedOneOffDestination;
        set { if (SetProperty(ref selectedOneOffDestination, value)) { OnPropertyChanged(nameof(IsVoiceRoutingDraftChanged)); } }
    }

    public int? SavedVoiceContinuationMinutes => voiceRouting?.Get()?.Effective.ContinuationMinutes;
    public int? SavedVoiceFreshStartMinutes => voiceRouting?.Get()?.Effective.FreshStartMinutes;
    public bool IsVoiceRoutingDraftChanged => voiceRouting?.Get()?.Effective is { } saved
        && (saved.ContinuationMinutes != SelectedVoiceContinuationMinutes || saved.FreshStartMinutes != SelectedVoiceFreshStartMinutes
            || saved.OneOff != SelectedOneOffDestination.Value);
    public string VoiceRoutingStatus => voiceRouting?.Get() is { } state
        ? $"Continue the last session for {state.Effective.ContinuationMinutes} minutes; suggest a new session after "
            + $"{state.Effective.FreshStartMinutes} minutes; one-off questions go to "
            + OneOffDestinationChoices.Single(choice => choice.Value == state.Effective.OneOff).Phrase
            + (state.Saved ? " (saved)." : " (default).")
        : "Voice routing settings unavailable. Inspect saved preference and audit; voice requests keep the last selected session without idle-time rules.";
    public bool CanChangeVoiceRouting => voiceRouting?.Get() is not null && !voiceRoutingSettingActive
        && voiceRoutingNativeLifetime() && IsCallMutationHostEligible && !IsResponseInteractionPending;
    public AsyncCommand SaveVoiceRoutingCommand { get; private set; } = null!;
    public AsyncCommand ResetVoiceRoutingCommand { get; private set; } = null!;
    public AsyncCommand SaveVoiceRoutingTimesCommand { get; private set; } = null!;
    public AsyncCommand ResetVoiceRoutingTimesCommand { get; private set; } = null!;
    public AsyncCommand SaveOneOffDestinationCommand { get; private set; } = null!;
    public AsyncCommand ResetOneOffDestinationCommand { get; private set; } = null!;

    public void BindVoiceRoutingConfiguration(VoiceRoutingConfigurationService service)
    {
        voiceRouting = service;
        try { service.Observe(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        { ApplicationLog.Error(logger, exception, "Reading voice routing preference"); }
        void Failed(Exception exception)
        {
            ApplicationLog.Error(logger, exception, "Changing voice routing preference");
            ShowFailure("Voice routing setting not confirmed.", "Inspect saved state and audit before recovery.");
        }
        SaveVoiceRoutingCommand = new(SaveVoiceRoutingAsync, Failed);
        ResetVoiceRoutingCommand = new(() => SetVoiceRoutingAsync(VoiceRoutingPreferences.Default), Failed);
        SaveVoiceRoutingTimesCommand = new(() => SetVoiceRoutingRowAsync(times: true, reset: false), Failed);
        ResetVoiceRoutingTimesCommand = new(() => SetVoiceRoutingRowAsync(times: true, reset: true), Failed);
        SaveOneOffDestinationCommand = new(() => SetVoiceRoutingRowAsync(times: false, reset: false), Failed);
        ResetOneOffDestinationCommand = new(() => SetVoiceRoutingRowAsync(times: false, reset: true), Failed);
        LoadVoiceRoutingDraft();
    }

    public void BindVoiceRoutingNativeLifetime(Func<bool> lifetime)
    {
        voiceRoutingNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangeVoiceRouting));
    }

    /// <summary>Captures the current routing preferences for one voice request, or null when they are unavailable.</summary>
    public VoiceRoutingPreferences? CaptureVoiceRoutingPreferences() => voiceRouting?.Get()?.Effective;

    private void LoadVoiceRoutingDraft()
    {
        if (voiceRouting!.Get()?.Effective is { } effective)
        {
            SelectedVoiceContinuationMinutes = effective.ContinuationMinutes;
            SelectedVoiceFreshStartMinutes = effective.FreshStartMinutes;
            SelectedOneOffDestination = OneOffDestinationChoices.Single(choice => choice.Value == effective.OneOff);
        }
        OnPropertyChanged(nameof(SavedVoiceContinuationMinutes));
        OnPropertyChanged(nameof(SavedVoiceFreshStartMinutes));
        OnPropertyChanged(nameof(IsVoiceRoutingDraftChanged));
        OnPropertyChanged(nameof(VoiceRoutingStatus));
        OnPropertyChanged(nameof(CanChangeVoiceRouting));
    }

    private Task SaveVoiceRoutingAsync()
    {
        VoiceRoutingPreferences value;
        try
        {
            value = new(SelectedVoiceContinuationMinutes, SelectedVoiceFreshStartMinutes, SelectedOneOffDestination.Value);
        }
        catch (ArgumentOutOfRangeException)
        {
            ShowFailure("Voice routing setting not saved.", "The cause is unknown. No safe recovery is currently available from this message.");
            return Task.CompletedTask;
        }
        return SetVoiceRoutingAsync(value);
    }

    private async Task SetVoiceRoutingRowAsync(bool times, bool reset)
    {
        if (voiceRouting?.Get() is not { } current || !CanChangeVoiceRouting)
        {
            ShowFailure("Voice routing setting unavailable.", "Use the current unlocked owning Settings view with no pending approval.");
            return;
        }
        VoiceRoutingPreferences value;
        try
        {
            var defaults = VoiceRoutingPreferences.Default;
            value = times
                ? new(reset ? defaults.ContinuationMinutes : SelectedVoiceContinuationMinutes,
                    reset ? defaults.FreshStartMinutes : SelectedVoiceFreshStartMinutes, current.Effective.OneOff)
                : new(current.Effective.ContinuationMinutes, current.Effective.FreshStartMinutes,
                    reset ? defaults.OneOff : SelectedOneOffDestination.Value);
        }
        catch (ArgumentOutOfRangeException)
        {
            ShowFailure("Voice routing setting not saved.", "Use 1 minute to 7 days for each time. Continuing the last session cannot last longer than the new-session time.");
            return;
        }
        var continuationDraft = SelectedVoiceContinuationMinutes;
        var freshStartDraft = SelectedVoiceFreshStartMinutes;
        var destinationDraft = SelectedOneOffDestination;
        await SetVoiceRoutingAsync(value, current);
        if (times) { SelectedOneOffDestination = destinationDraft; }
        else
        {
            SelectedVoiceContinuationMinutes = continuationDraft;
            SelectedVoiceFreshStartMinutes = freshStartDraft;
        }
    }

    private async Task SetVoiceRoutingAsync(VoiceRoutingPreferences value, VoiceRoutingConfigurationService.State? expected = null)
    {
        if (voiceRouting!.Get() is not { } state || !CanChangeVoiceRouting || expected is not null && state != expected)
        {
            ShowFailure("Voice routing setting unavailable.", "Use the current unlocked owning Settings view with no pending approval.");
            return;
        }
        var native = voiceRoutingNativeLifetime;
        var origin = OriginalOrigin(SecurityAuditInitiator.LocalUser);
        var admitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => !disposed && admitted() && ReferenceEquals(native, voiceRoutingNativeLifetime) && native();
        voiceRoutingSettingActive = true;
        OnPropertyChanged(nameof(CanChangeVoiceRouting));
        try
        {
            if (!await voiceRouting.SetAsync(value, state.Revision, CallPolicyRevision, origin,
                SecurityAuditInitiator.LocalUser, communicationPolicy, Eligible, CancellationToken.None))
            { ShowFailure("Voice routing setting denied.", "The current call or input method doesn't allow this change. Check the setting before making a new request."); }
        }
        finally
        {
            voiceRoutingSettingActive = false;
            LoadVoiceRoutingDraft();
        }
    }
}
