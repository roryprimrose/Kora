using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private VoiceCaptureTimingConfigurationService? captureTiming;
    private sealed record TimingReview(VoiceCaptureTiming Proposed, long Revision, long CallRevision,
        RequestOrigin Origin, SecurityAuditInitiator Initiator, Func<bool> Eligible, string? InlineOption);
    private TimingReview? timingReview;
    private bool timingWriting;
    private string selectedVoiceTimingOption = VoiceCaptureTiming.CommandStartId;
    private string voiceTimingSeconds = "5";
    public IReadOnlyList<string> VoiceTimingOptions => VoiceCaptureTimingCommand.OptionIds;
    public string SelectedVoiceTimingOption
    {
        get => selectedVoiceTimingOption;
        set { if (SetProperty(ref selectedVoiceTimingOption, value)) { timingReview = null; NotifyVoiceTiming(); } }
    }
    public string VoiceTimingSeconds
    {
        get => voiceTimingSeconds;
        set { if (SetProperty(ref voiceTimingSeconds, value)) { timingReview = null; NotifyVoiceTiming(); } }
    }
    private const string UnreadableTiming = "The saved capture timings couldn't be read, so voice capture is off. Check the timing settings under Speech & audio before changing them.";
    private string SpeechInputIssue => speechInputConfiguration?.Get().Effective is not null ? string.Empty
        : "Speech input isn't ready yet. Check the speech input profile and components in Settings > Speech & audio.";
    public string VoiceTimingStatus
    {
        get
        {
            var snapshot = captureTiming?.Get();
            if (snapshot?.Timing is null) { return UnreadableTiming; }
            var status = snapshot.Value.IsSaved ? "Changes apply the next time you speak." : "Using the default timings.";
            var issue = SpeechInputIssue;
            return issue.Length > 0 ? status + " " + issue : status;
        }
    }
    public string VoiceTimingReviewStatus => timingReview is { } review
        ? $"Proposed for next eligible capture: {review.Proposed.Describe()}. Confirm or cancel; the current capture is unchanged."
        : "No capture timing change awaiting confirmation.";
    public bool CanReviewVoiceTiming => captureTiming?.Get().Timing is not null && !timingWriting && timingSuggestionWork.IsCompleted
        && speechInputNativeLifetime() && IsCallMutationHostEligible && !IsResponseInteractionPending;
    public bool CanConfirmVoiceTiming => timingReview is { } review && !timingWriting && review.Eligible();
    public bool HasVoiceTimingReview => timingReview is not null;
    public AsyncCommand ReviewVoiceTimingCommand { get; private set; } = null!;
    public AsyncCommand ResetVoiceTimingCommand { get; private set; } = null!;
    public AsyncCommand ConfirmVoiceTimingCommand { get; private set; } = null!;
    public AsyncCommand CancelVoiceTimingCommand { get; private set; } = null!;

    private void InitializeVoiceCaptureTiming(VoiceCaptureTimingConfigurationService? service, Func<Func<Task>, AsyncCommand> createCommand)
    {
        captureTiming = service;
        ReviewVoiceTimingCommand = createCommand(() => ExecuteVoiceCaptureTimingAsync(
            new(AppearanceCommandOperation.Set, SelectedVoiceTimingOption, VoiceTimingSeconds), SecurityAuditInitiator.LocalUser));
        ResetVoiceTimingCommand = createCommand(() => ExecuteVoiceCaptureTimingAsync(
            new(AppearanceCommandOperation.Reset, SelectedVoiceTimingOption), SecurityAuditInitiator.LocalUser));
        ConfirmVoiceTimingCommand = createCommand(() => ExecuteVoiceCaptureTimingAsync(
            new(AppearanceCommandOperation.Set, ReviewDecision: true), SecurityAuditInitiator.LocalUser));
        CancelVoiceTimingCommand = createCommand(() => ExecuteVoiceCaptureTimingAsync(
            new(AppearanceCommandOperation.Set, ReviewDecision: false), SecurityAuditInitiator.LocalUser));
    }

    internal Task ExecuteVoiceCaptureTimingAsync(VoiceCaptureTimingCommand command, SecurityAuditInitiator initiator,
        CancellationToken cancellationToken = default) =>
        ExecuteVoiceCaptureTimingAsync(command, initiator, inlineEdit: false, cancellationToken);

    private async Task ExecuteVoiceCaptureTimingAsync(VoiceCaptureTimingCommand command, SecurityAuditInitiator initiator,
        bool inlineEdit, CancellationToken cancellationToken = default)
    {
        if (command.ReviewDecision == false) { timingReview = null; NotifyVoiceTiming(); return; }
        if (disposed || timingWriting || !timingSuggestionWork.IsCompleted || !IsCallMutationHostEligible || IsResponseInteractionPending
            || initiator == SecurityAuditInitiator.LocalUser && !speechInputNativeLifetime())
        { Transcript = "To change capture timings, finish the pending question or approval and use the unlocked window that owns Settings."; return; }
        var service = captureTiming;
        var origin = OriginalOrigin(initiator);
        var inlineOption = command.ReviewDecision == true ? timingReview?.InlineOption : inlineEdit ? command.Option : null;
        if (service?.Get() is not { Timing: { } current } snapshot)
        { TimingFailure("Capture timing unavailable.", VoiceTimingStatus); return; }
        try
        {
            if (command.Operation == AppearanceCommandOperation.Clarify)
            { ShowInformation("Clarify capture timing.", VoiceCaptureTimingCommand.Syntax); return; }
            if (command.ReviewDecision == true)
            {
                var review = timingReview;
                timingReview = null;
                if (review is null || !review.Eligible() || origin != review.Origin)
                { TimingFailure("Capture timing review expired.", "Use the original channel and review again; no preference changed."); return; }
                timingWriting = true;
                NotifyVoiceTiming();
                var accepted = await service.SetAsync(review.Proposed, review.Revision, review.CallRevision,
                    review.Origin, review.Initiator, communicationPolicy, review.Eligible, cancellationToken);
                if (!accepted) { TimingFailure("Capture timing denied.", "Current call/channel policy refused the change; no timing preference changed."); return; }
                if (inlineOption is not null && CompleteSettingsEdit(initiator, inlineOption)) { return; }
                ShowInformation("Capture timing saved.", DescribeVoiceTiming(true, review.Proposed));
            }
            else if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                timingReview = null;
                var proposed = current.With(command.Option ?? throw new ArgumentException("Choose one exact capture timing option.", nameof(command)),
                    command.Operation == AppearanceCommandOperation.Reset ? null : command.Value ?? throw new ArgumentException("Specify seconds.", nameof(command)));
                var admitted = CaptureAudioControlEligibility(origin);
                var native = speechInputNativeLifetime;
                var nameRevision = assistantNameConfiguration.Get().Revision;
                var consent = HasVoiceConsent;
                var recovery = Interlocked.Read(ref voiceRecoveryRevision);
                var owner = auditImpactOwnerRevision();
                var ownerBinding = Interlocked.Read(ref voiceOwnershipBindingRevision);
                var microphone = SelectedMicrophone;
                var topology = MicrophoneTopologyRevision;
                bool Eligible() => !disposed && admitted() && assistantNameConfiguration.Get().Revision == nameRevision
                    && HasVoiceConsent == consent && Interlocked.Read(ref voiceRecoveryRevision) == recovery
                    && auditImpactOwnerRevision() == owner && Interlocked.Read(ref voiceOwnershipBindingRevision) == ownerBinding
                    && SelectedMicrophone == microphone && MicrophoneTopologyRevision == topology
                    && (initiator != SecurityAuditInitiator.LocalUser || ReferenceEquals(native, speechInputNativeLifetime) && native());
                if (communicationPolicy.CheckMutation(origin, CallPolicyRevision, Eligible) is not null)
                { TimingFailure("Capture timing denied.", "Current call/channel policy refused the proposal; no preference changed."); return; }
                timingReview = new(proposed, snapshot.Revision, CallPolicyRevision, origin, initiator, Eligible, inlineEdit ? command.Option : null);
                if (inlineEdit) { return; }
                ShowInformation("Review capture timing.", DescribeVoiceTiming(snapshot.IsSaved, current) + Environment.NewLine + VoiceTimingReviewStatus
                    + Environment.NewLine + VoiceCaptureTimingCommand.Syntax);
            }
            else { ShowInformation("Capture timing.", DescribeVoiceTiming(snapshot.IsSaved, current) + Environment.NewLine + VoiceCaptureTimingCommand.Syntax); }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Changing capture timing");
            TimingFailure("Capture timing not confirmed.", "The cause is unknown. No safe recovery is currently available from this message." + Environment.NewLine + VoiceTimingStatus);
        }
        finally { timingWriting = false; NotifyVoiceTiming(); }

        void TimingFailure(string title, string body)
        {
            if (inlineOption is null) { ShowFailure(title, body); }
            else { ShowSettingFailure(initiator, inlineOption, title, body); }
        }
    }

    // Typed and spoken replies report the exact timings; the Settings status stays short because the fields show them.
    private string DescribeVoiceTiming(bool isSaved, VoiceCaptureTiming timing) =>
        (isSaved ? "Saved: " : "Default (not saved): ") + timing.Describe() + ". " + VoiceTimingStatus;

    private void NotifyVoiceTiming()
    {
        OnPropertyChanged(nameof(VoiceTimingStatus));
        OnPropertyChanged(nameof(VoiceTimingReviewStatus));
        OnPropertyChanged(nameof(CanReviewVoiceTiming));
        OnPropertyChanged(nameof(CanConfirmVoiceTiming));
        OnPropertyChanged(nameof(HasVoiceTimingReview));
        NotifyVoiceTimingInputs();
    }
}
