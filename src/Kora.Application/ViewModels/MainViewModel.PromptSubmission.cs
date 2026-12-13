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
    private PromptSubmissionMode? pendingSendSubmission;
    private PromptSubmissionMode? pendingVoiceSubmission;

    public sealed record PromptSubmissionChoice(PromptSubmissionMode Mode, string Label)
    {
        public override string ToString() => Label;
    }

    public static IReadOnlyList<PromptSubmissionChoice> PromptSubmissionChoices { get; } =
    [
        new(PromptSubmissionMode.Queue, "Queue after the running answer"),
        new(PromptSubmissionMode.StopAndSend, "Stop the running answer and send"),
    ];

    // Settings dropdowns hold the user's pick until it is applied, then show the saved default again.
    public PromptSubmissionChoice? SelectedSendSubmission
    {
        get => Choice(pendingSendSubmission ?? PromptSubmissionDefaults?.Send);
        set => pendingSendSubmission = value?.Mode;
    }

    public PromptSubmissionChoice? SelectedVoiceSubmission
    {
        get => Choice(pendingVoiceSubmission ?? PromptSubmissionDefaults?.Voice);
        set => pendingVoiceSubmission = value?.Mode;
    }

    public AsyncCommand ApplySendSubmissionCommand { get; private set; } = null!;
    public AsyncCommand ApplyVoiceSubmissionCommand { get; private set; } = null!;
    public AsyncCommand EnableEnterSubmitsCommand { get; private set; } = null!;
    public AsyncCommand DisableEnterSubmitsCommand { get; private set; } = null!;
    public bool? EnterSubmitsPrompt => PromptSubmissionDefaults?.EnterSubmits;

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
        ApplySendSubmissionCommand = new(() => ApplyPendingSubmissionAsync(ref pendingSendSubmission,
            (defaults, mode) => defaults with { Send = mode }), Failed);
        ApplyVoiceSubmissionCommand = new(() => ApplyPendingSubmissionAsync(ref pendingVoiceSubmission,
            (defaults, mode) => defaults with { Voice = mode }), Failed);
        EnableEnterSubmitsCommand = new(() => SetEnterSubmitsAsync(true), Failed);
        DisableEnterSubmitsCommand = new(() => SetEnterSubmitsAsync(false), Failed);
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
        OnPropertyChanged(nameof(SelectedSendSubmission));
        OnPropertyChanged(nameof(SelectedVoiceSubmission));
        OnPropertyChanged(nameof(EnterSubmitsPrompt));
    }

    private static PromptSubmissionChoice? Choice(PromptSubmissionMode? mode) =>
        PromptSubmissionChoices.FirstOrDefault(choice => choice.Mode == mode);

    private Task SetEnterSubmitsAsync(bool enabled) => EnterSubmitsPrompt == enabled
        ? Task.CompletedTask : SetPromptSubmissionAsync(defaults => defaults with { EnterSubmits = enabled });

    private Task ApplyPendingSubmissionAsync(ref PromptSubmissionMode? pending,
        Func<PromptSubmissionDefaults, PromptSubmissionMode, PromptSubmissionDefaults> change)
    {
        var mode = pending;
        pending = null;
        if (mode is not { } chosen || PromptSubmissionDefaults is not { } current || change(current, chosen) == current)
        {
            NotifyPromptSubmissionChanged();
            return Task.CompletedTask;
        }
        return SetPromptSubmissionAsync(defaults => change(defaults, chosen));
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
            { ShowFailure("Submission default denied.", "The current call or input method doesn't allow this change. Check the setting before making a new request."); }
        }
        finally
        {
            promptSubmissionSettingActive = false;
            NotifyPromptSubmissionChanged();
        }
    }
}
