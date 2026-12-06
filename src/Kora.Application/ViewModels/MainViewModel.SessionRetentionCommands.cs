using Kora.Application.Hosting;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private RetentionCommandBinding? sessionRetentionCommands;

    private sealed record RetentionCommandBinding(SessionRetentionCommandService Service,
        Func<SessionRetentionReview, Func<bool>, CancellationToken, Task> Open);

    public void BindSessionRetentionCommands(SessionRetentionCommandService service,
        Func<SessionRetentionReview, Func<bool>, CancellationToken, Task> openNativeReview, TimeProvider? time = null)
    {
        RetireSessionRetentionPolicy();
        sessionRetentionPolicyTime = time ?? TimeProvider.System;
        sessionRetentionCommands?.Service.Retire();
        sessionRetentionCommands = new(service, openNativeReview);
    }

    private async Task<SessionCommandResult> ExecuteSessionRetentionCommandAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        if (command.Operation is SessionCommandOperation.RetentionPolicyReview
            or SessionCommandOperation.RetentionPolicyConfirm or SessionCommandOperation.RetentionPolicyCancel)
        { return await ExecuteSessionRetentionPolicyAsync(command, origin, admitted, token); }
        if (command.Operation == SessionCommandOperation.RetentionPreview)
        { return await ExecuteSessionRetentionPreviewAsync(command, origin, admitted, token); }
        var binding = sessionRetentionCommands
            ?? throw new InvalidOperationException("The exact retention command service and native review surface are unavailable.");
        var result = await binding.Service.ExecuteAsync(command, origin, admitted, binding.Open, token,
            (text, current, cancellation) => SpeakExactQuestionAsync(text,
                () => ReferenceEquals(binding, sessionRetentionCommands) && admitted() && current()
                    && IsHostInputEligible && voiceOwnershipEligible() && !IsProtectedCall,
                cancellation));
        if (command.Operation != SessionCommandOperation.RetentionReview || origin != RequestOrigin.ActivatedVoice
            || !AreConversationalRepliesEnabled || result.RetentionReview is not { } review)
        { return result; }
        var target = command.SessionId!.Value.ToString("D") + " " + review.Id.ToString("D");
        return await binding.Service.ExecuteAsync(command with
        {
            Operation = SessionCommandOperation.RetentionConfirm,
            RetentionReviewId = review.Id,
        }, origin, admitted, binding.Open, token, async (text, current, cancellation) =>
        {
            var reply = await SpeakExactQuestionAsync(text,
                () => ReferenceEquals(binding, sessionRetentionCommands) && admitted() && current()
                    && IsHostInputEligible && voiceOwnershipEligible() && !IsProtectedCall,
                new("session retention confirm " + target, "session retention cancel " + target), cancellation);
            if (reply != true)
            { throw new OperationCanceledException("Exact retention reply was cancelled, absent or refused. No hold changed."); }
        });
    }

    private async Task<SessionCommandResult> ExecuteSessionRetentionPreviewAsync(SessionCommand command, RequestOrigin origin,
        Func<bool> admitted, CancellationToken token)
    {
        SessionConversationService.RequireOriginalSource(origin);
        var configuration = sessionRetentionConfiguration
            ?? throw new InvalidOperationException("Session retention settings are unavailable.");
        var planner = sessionRetentionPlanner
            ?? throw new InvalidOperationException("Open Settings > Sessions to inspect retention availability.");
        var proposed = command.RetentionProposal
            ?? throw new InvalidDataException(SessionCommand.RetentionSyntax);
        proposed.Validate();
        bool Current() => admitted() && ReferenceEquals(planner, sessionRetentionPlanner)
            && voiceOwnershipEligible() && !IsProtectedCall;
        if (!Current()) { throw new OperationCanceledException("Retention preview admission changed."); }
        var initiator = origin == RequestOrigin.ActivatedVoice
            ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.TypedCommand;
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        var audit = await StartAuditAsync(SecurityAuditCategory.ApplicationExecution, "session.retention.preview", initiator,
            DeviceLocalPreferencesTarget);
        var outcome = SecurityAuditOutcome.Failed;
        try
        {
            configuration.Observe();
            ProposedSessionArchiveDays = proposed.ArchiveDays;
            ProposedSessionDeleteDays = proposed.DeleteDays;
            await PreviewSessionRetentionProposalAsync(origin, Current, token);
            bool ReadbackCurrent() => Current() && sessionRetentionPlanEligibility?.Invoke() == true
                && planner.Get().Result is not null;
            if (!ReadbackCurrent()) { throw new OperationCanceledException("Retention preview expired or changed."); }
            var preview = planner.Get();
            var current = preview.Preference!.Effective;
            var text = $"Proposed limits: archive after {proposed.ArchiveDays} inactive days; delete after {proposed.DeleteDays}."
                + $" Current limits: archive after {current.ArchiveDays} inactive days; delete after {current.DeleteDays}.";
            text += preview.Result!.Aggregate is { } counts
                ? $" Estimated newly due: archive {counts.NewlyArchiveDue}; delete {counts.NewlyDeleteDue}."
                    + $" Already due: archive {counts.RecordedArchiveDue}; delete {counts.RecordedDeleteDue}."
                    + " Counts are estimates, not a promise that sessions can be archived or deleted."
                : " Counts are unavailable, not zero. Check the preview in Settings > Sessions.";
            text += " Nothing changed. The preview expires after 30 seconds. Saving the policy stays in Settings > Sessions.";
            if (origin == RequestOrigin.ActivatedVoice)
            { await SpeakExactQuestionAsync(text, ReadbackCurrent, token); }
            if (!ReadbackCurrent()) { throw new OperationCanceledException("Retention preview admission changed during readback."); }
            outcome = SecurityAuditOutcome.Succeeded;
            activity.Complete(HostOperationOutcome.Completed);
            return new("observed", origin == RequestOrigin.ActivatedVoice ? text : SessionRetentionPlanStatus);
        }
        catch (OperationCanceledException)
        {
            outcome = SecurityAuditOutcome.Cancelled;
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch (Exception exception)
        {
            ApplicationLog.SessionRetentionPreviewFailed(logger, exception.GetType().Name);
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally { await CompleteAuditAsync(audit, outcome); }
    }

    private void RetireSessionCommandReviews()
    {
        RetireSessionRetentionPolicy();
        RetirePendingClearInput();
        RetireSpeechSummarySuggestions();
        sessionRequests?.Retire();
        sessionPermissionCommands?.Retire();
        SetForegroundRequestReview(null);
        sessionRetentionCommands?.Service.Retire();
        conversationSearchCommands?.Retire();
        remainingWorkCommands?.Retire();
        remainingWorkPresentation = Guid.Empty;
    }
}
