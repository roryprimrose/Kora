using Kora.Application.Configuration;
using Kora.Application.Configuration.RegisteredSettings;
using Kora.Application.Diagnostics;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using SettingSuggestionReadback = Kora.Application.Configuration.RegisteredSettings.RegisteredSettingSuggestions.SettingSuggestionReadback;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Task timingSuggestionWork = Task.CompletedTask;
    private CommandSettingReview? commandSettingReview;

    private sealed record CommandSettingReview(RegisteredSetting Setting, IDisposable Owner, Func<bool> Current,
        Func<string> Describe, Func<SecurityAuditInitiator, CancellationToken, Task<bool>> Confirm);

    private void RetireCommandSettingReview()
    {
        commandSettingReview?.Owner.Dispose();
        commandSettingReview = null;
    }

    private async Task ExecuteSettingSuggestionAsync(RegisteredSetting setting, RegisteredSettingSuggestionOperation operation,
        SecurityAuditInitiator initiator, bool prefixed)
    {
        if (!timingSuggestionWork.IsCompleted || !appearanceSuggestionPersistence.IsCompleted
            || !detailPresentationSuggestionWork.IsCompleted || !quietHoursSuggestionWork.IsCompleted
            || !ordinaryDeadlineSuggestionWork.IsCompleted)
        {
            ShowInformation("Setting review unavailable.", "Wait for the current setting operation to finish. Nothing was applied.");
            return;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        timingSuggestionWork = completion.Task;
        try { await ControlSettingSuggestionAsync(setting, operation, initiator, prefixed); }
        finally { timingSuggestionWork = Task.CompletedTask; completion.SetResult(); }
    }

    private async Task ControlSettingSuggestionAsync(RegisteredSetting setting, RegisteredSettingSuggestionOperation operation,
        SecurityAuditInitiator initiator, bool prefixed)
    {
        var pinned = pinnedSpeechSuggestion;
        var origin = initiator == SecurityAuditInitiator.VoiceCommand ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi;
        if (pinned is null || IsResponseInteractionPending || origin == RequestOrigin.ActivatedVoice && !prefixed)
        {
            RetireCommandSettingReview();
            ShowInformation("Setting review unavailable.", "Use an exact retained Active-session answer and fresh current-name input, with no pending decision.");
            return;
        }
        var call = CallPolicyRevision;
        var privacy = privacyObservation.Current.TopologyRevision;
        var ownership = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var name = AssistantName;
        bool Live() => !disposed && ReferenceEquals(pinned, pinnedSpeechSuggestion) && pinned.Current()
            && IsCallMutationHostEligible && !IsProtectedCall && !IsResponseInteractionPending
            && !applyingAppearance && !timingWriting && !quietHoursActive && !ordinaryDeadlineControlActive
            && !detailPresentationActive && privacyObservation.Current.TopologyRevision == privacy
            && CallPolicyRevision == call && settingsOwnershipRevision() == ownership
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery && string.Equals(AssistantName, name, StringComparison.Ordinal)
            && (origin != RequestOrigin.ActivatedVoice || HasVoiceConsent && IsVoiceEnabled && CallObservation.AllowActivation);
        async Task Validate(CancellationToken token) =>
            _ = await pinned.Binding.Conversation.ReadSettingSuggestionAsync(pinned.Target, pinned.Message, Live, token).ConfigureAwait(false);
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), pinned.Target.Authority.SessionId,
            new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request);
        try
        {
            if (!Live()) { throw new InvalidOperationException("The setting source, host or call policy changed."); }
            if (operation == RegisteredSettingSuggestionOperation.Cancel)
            {
                if (commandSettingReview is { } existing && existing.Setting != setting)
                { throw new InvalidOperationException("Cancel must name the exact setting under review."); }
                RetireCommandSettingReview();
                ShowInformation("Setting review cancelled.", "No setting write was requested.");
            }
            else if (operation == RegisteredSettingSuggestionOperation.Review)
            {
                RetireCommandSettingReview();
                var proposal = RegisteredSettingSuggestionCollection.ParseSelected(pinned.Message.AssistantResponse!.Body, setting);
                commandSettingReview = await CreateCommandSettingReviewAsync(setting, proposal, pinned.Message, Live, Validate,
                    initiator, pinned.Binding.Time);
                PresentResponse(AssistantState.Information, "Review exact setting suggestion.", commandSettingReview.Describe(),
                    refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
            }
            else
            {
                var reviewed = commandSettingReview;
                if (reviewed is null || reviewed.Setting != setting || !reviewed.Current())
                { throw new InvalidOperationException("Review this exact setting first; confirmation is separate and current."); }
                var saved = await reviewed.Confirm(initiator, CancellationToken.None);
                if (!Live()) { throw new InvalidOperationException("Setting authority changed before result presentation."); }
                RetireCommandSettingReview();
                PresentResponse(saved ? AssistantState.Information : AssistantState.Failure,
                    saved ? "Setting saved." : "Setting not confirmed.",
                    saved ? $"Only {RegisteredSettingRegistry.Get(setting).Id} was confirmed through its existing setting owner."
                        : "Inspect saved state and audit. A write may have persisted; no automatic retry or rollback.",
                    refreshOutput: false, sourceAssigned: () => forceVisualResponse = true);
                activity.Complete(saved ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                return;
            }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException
            or ArgumentException or OperationCanceledException)
        {
            RetireCommandSettingReview();
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            ApplicationLog.Error(logger, exception, "Reviewing an exact registered setting suggestion");
            if (!disposed && IsHostInputEligible)
            { ShowFailure("Setting not confirmed.", "The cause is unknown." + " Inspect saved state and audit; no automatic retry or rollback."); }
        }
    }

    private async Task<CommandSettingReview> CreateCommandSettingReviewAsync(RegisteredSetting setting,
        RegisteredSettingProposal proposal, ConversationMessage message, Func<bool> live,
        Func<CancellationToken, Task> validate, SecurityAuditInitiator initiator, TimeProvider time)
    {
        var token = CancellationToken.None;
        SettingSuggestionReadback readback = SpeakExactQuestionAsync;
        if (proposal is RegisteredSettingProposal.Appearance
            || proposal is RegisteredSettingProposal.Reset && RegisteredSettingRegistry.Get(setting).Id.StartsWith("settings.appearance.", StringComparison.Ordinal))
        {
            var review = await AppearanceSuggestionReview.ReviewAsync(appearanceConfiguration, communicationPolicy, time,
                message, live, validate, token, setting, readback);
            return new(setting, review, () => review.Available, () => review.Description,
                async (actor, cancellation) => (await review.ConfirmAsync(cancellation, actor)).Succeeded);
        }
        if (setting == RegisteredSetting.DetailPresentation)
        {
            var service = detailPresentation ?? throw new InvalidOperationException("Detail presentation is unavailable.");
            var review = await DetailPresentationSuggestionReview.ReviewAsync(service, communicationPolicy, time, message,
                live, validate, token, setting, readback);
            return new(setting, review, () => review.Available, () => review.Description, (actor, cancellation) => review.ConfirmAsync(cancellation, actor));
        }
        if (setting == RegisteredSetting.QuietHours)
        {
            var service = quietHours ?? throw new InvalidOperationException("Quiet hours is unavailable.");
            var review = await QuietHoursSuggestionReview.ReviewAsync(service, communicationPolicy, message,
                live, validate, token, setting, readback, initiator);
            return new(setting, review, () => review.Available, () => review.Description, (actor, cancellation) => review.ConfirmAsync(cancellation, actor));
        }
        if (setting == RegisteredSetting.OrdinaryTurnDeadline)
        {
            var service = ordinaryDeadlineConfiguration ?? throw new InvalidOperationException("Ordinary turn check-in configuration is unavailable.");
            var review = await OrdinaryTurnDeadlineSuggestionReview.ReviewAsync(service, communicationPolicy, time, message,
                live, validate, token, setting, readback);
            return new(setting, review, () => review.Available, () => review.Description, (actor, cancellation) => review.ConfirmAsync(cancellation, actor));
        }
        var timing = captureTiming ?? throw new InvalidOperationException("Capture timing is unavailable.");
        var reviewedTiming = await VoiceCaptureTimingSuggestionReview.ReviewAsync(timing, communicationPolicy, time, message,
            live, validate, token, setting, readback);
        return new(setting, reviewedTiming, () => reviewedTiming.Available, () => reviewedTiming.Description,
            (actor, cancellation) => reviewedTiming.ConfirmAsync(cancellation, actor));
    }

    public Task<VoiceCaptureTimingSuggestionReview> ReviewVoiceCaptureTimingSuggestionAsync(
        ConversationMessage message, Func<bool> sourceCurrent, Func<CancellationToken, Task> validateSource,
        CancellationToken token) =>
        ReviewVoiceCaptureTimingSuggestionAsync(message, sourceCurrent, validateSource, null, token);

    public async Task<VoiceCaptureTimingSuggestionReview> ReviewVoiceCaptureTimingSuggestionAsync(
        ConversationMessage message, Func<bool> sourceCurrent, Func<CancellationToken, Task> validateSource,
        RegisteredSetting? selectedSetting, CancellationToken token)
    {
        var service = captureTiming ?? throw new InvalidOperationException("Capture timing is unavailable.");
        if (disposed || timingWriting || !timingSuggestionWork.IsCompleted)
        { throw new InvalidOperationException("Wait for the current capture timing operation before reviewing again."); }
        var privacy = privacyObservation.Current.TopologyRevision;
        var call = CallPolicyRevision;
        var owner = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var consent = HasVoiceConsent;
        var name = assistantNameConfiguration.Get().Revision;
        var microphone = SelectedMicrophone;
        var topology = MicrophoneTopologyRevision;
        bool Eligible() => !disposed && IsCallMutationHostEligible && !IsBusy && !IsResponseInteractionPending
            && privacyObservation.Current.TopologyRevision == privacy && CallPolicyRevision == call
            && settingsOwnershipRevision() == owner && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery && HasVoiceConsent == consent
            && assistantNameConfiguration.Get().Revision == name
            && SelectedMicrophone == microphone && MicrophoneTopologyRevision == topology && sourceCurrent();
        var work = VoiceCaptureTimingSuggestionReview.ReviewAsync(service, communicationPolicy,
            speechSuggestionBinding?.Time ?? TimeProvider.System, message, Eligible, validateSource, token, selectedSetting);
        timingSuggestionWork = work;
        try { return await work.ConfigureAwait(false); }
        finally { timingSuggestionWork = Task.CompletedTask; }
    }

    public async Task<bool> ConfirmVoiceCaptureTimingSuggestionAsync(VoiceCaptureTimingSuggestionReview review,
        CancellationToken token)
    {
        if (disposed || timingWriting || !timingSuggestionWork.IsCompleted || captureTiming is null || !review.BelongsTo(captureTiming))
        { throw new InvalidOperationException("Capture timing confirmation is unavailable while closing or another save is pending."); }
        timingWriting = true;
        var work = review.ConfirmAsync(token);
        timingSuggestionWork = work;
        try { return await work.ConfigureAwait(false); }
        finally
        {
            timingSuggestionWork = Task.CompletedTask;
            timingWriting = false;
            NotifyVoiceTiming();
        }
    }
}
