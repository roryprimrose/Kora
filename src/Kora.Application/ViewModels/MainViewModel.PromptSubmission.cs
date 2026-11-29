using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Conversation;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private PromptSubmissionConfigurationService? promptSubmission;
    private Func<bool> promptSubmissionNativeLifetime = static () => false;
    private bool promptSubmissionSettingActive;

    /// <summary>The confirmed device defaults; Queue when no preference owner is composed, null when the saved preference is unavailable.</summary>
    public PromptSubmissionDefaults? PromptSubmissionDefaults => promptSubmission is null
        ? PromptSubmissionDefaults.Default : promptSubmission.Get()?.Defaults;
    public string PromptSubmissionStatus => PromptSubmissionDefaults is { } defaults
        ? "Send button: " + PromptSubmissionDefaults.Describe(defaults.Send) + ". Voice: " + PromptSubmissionDefaults.Describe(defaults.Voice) + "."
        : "Submission defaults unavailable. Inspect saved preference and audit; the Send arrow still offers an explicit choice.";
    public bool CanChangePromptSubmission => promptSubmission?.Get() is not null && !promptSubmissionSettingActive
        && promptSubmissionNativeLifetime() && IsCallMutationHostEligible && !IsResponseInteractionPending;
    public AsyncCommand QueueSendByDefaultCommand { get; private set; } = null!;
    public AsyncCommand StopAndSendByDefaultCommand { get; private set; } = null!;
    public AsyncCommand QueueVoiceByDefaultCommand { get; private set; } = null!;
    public AsyncCommand StopAndSendVoiceByDefaultCommand { get; private set; } = null!;

    public void BindPromptSubmissionConfiguration(PromptSubmissionConfigurationService service)
    {
        promptSubmission = service;
        try { service.Observe(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        { ApplicationLog.Error(logger, exception, "Reading prompt submission defaults"); }
        void Failed(Exception exception)
        {
            ApplicationLog.Error(logger, exception, "Changing prompt submission defaults");
            ShowFailure("Submission default not confirmed.", "Inspect saved state and audit before recovery. Submitted work is unchanged.");
        }
        QueueSendByDefaultCommand = new(() => SetPromptSubmissionAsync(defaults => defaults with { Send = PromptSubmissionMode.Queue }), Failed);
        StopAndSendByDefaultCommand = new(() => SetPromptSubmissionAsync(defaults => defaults with { Send = PromptSubmissionMode.StopAndSend }), Failed);
        QueueVoiceByDefaultCommand = new(() => SetPromptSubmissionAsync(defaults => defaults with { Voice = PromptSubmissionMode.Queue }), Failed);
        StopAndSendVoiceByDefaultCommand = new(() => SetPromptSubmissionAsync(defaults => defaults with { Voice = PromptSubmissionMode.StopAndSend }), Failed);
        NotifyPromptSubmissionChanged();
    }

    public void BindPromptSubmissionNativeLifetime(Func<bool> lifetime)
    {
        promptSubmissionNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanChangePromptSubmission));
    }

    private void NotifyPromptSubmissionChanged()
    {
        OnPropertyChanged(nameof(PromptSubmissionDefaults));
        OnPropertyChanged(nameof(PromptSubmissionStatus));
        OnPropertyChanged(nameof(CanChangePromptSubmission));
    }

    private async Task SetPromptSubmissionAsync(Func<PromptSubmissionDefaults, PromptSubmissionDefaults> change)
    {
        if (promptSubmission!.Get() is not { } state || !CanChangePromptSubmission)
        {
            ShowFailure("Submission default unavailable.", "Use the current unlocked owning Settings view with no pending approval.");
            return;
        }
        var native = promptSubmissionNativeLifetime;
        var origin = OriginalOrigin(SecurityAuditInitiator.LocalUser);
        var admitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => !disposed && admitted() && ReferenceEquals(native, promptSubmissionNativeLifetime) && native();
        promptSubmissionSettingActive = true;
        NotifyPromptSubmissionChanged();
        try
        {
            if (!await promptSubmission.SetAsync(change(state.Defaults), state.Revision, CallPolicyRevision, origin,
                SecurityAuditInitiator.LocalUser, communicationPolicy, Eligible, CancellationToken.None))
            { ShowFailure("Submission default denied.", "Current call/channel policy refused the change. Inspect before retrying."); }
        }
        finally
        {
            promptSubmissionSettingActive = false;
            NotifyPromptSubmissionChanged();
        }
    }
}
