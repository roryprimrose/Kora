using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ISessionQueueCancellationReviewPresenter? queueCancellationPresenter;
    private long queueCancellationPreparationEpoch;
    private (Guid Id, DateTimeOffset ExpiresUtc)? queueCancellationVoiceReadback;
    private TimeProvider queueCancellationTime = TimeProvider.System;

    public void BindQueueCancellationReview(ISessionQueueCancellationReviewPresenter? presenter, TimeProvider? time = null)
    {
        Interlocked.Increment(ref queueCancellationPreparationEpoch);
        queueCancellationPresenter = presenter;
        queueCancellationVoiceReadback = null;
        queueCancellationTime = time ?? TimeProvider.System;
    }

    internal async Task ExecuteQueueCancellationPreparationAsync(SessionQueueCancellationReviewCommand command,
        SecurityAuditInitiator initiator, bool activationPrefixed)
    {
        if (disposed) { return; }
        var epoch = Interlocked.Increment(ref queueCancellationPreparationEpoch);
        if (command.Error is not null || command.IsHelp)
        {
            ShowInformation(command.IsHelp ? "Queue cancellation preparation help." : "Queue cancellation preparation not accepted.",
                command.Error ?? SessionQueueCancellationReviewCommand.Syntax + ". " + SessionQueueCancellationReviewCommand.Boundary);
            return;
        }
        var origin = initiator switch
        {
            SecurityAuditInitiator.VoiceCommand => RequestOrigin.ActivatedVoice,
            SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand => RequestOrigin.LocalUi,
            _ => RequestOrigin.HostSystem,
        };
        var presenter = queueCancellationPresenter;
        var call = CallPolicyRevision;
        var privacy = privacyObservation.Current.TopologyRevision;
        var recovery = Volatile.Read(ref voiceRecoveryRevision);
        var owner = auditImpactOwnerRevision();
        var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
        var input = Interlocked.Read(ref workspaceSurfaceInputRevision);
        var name = AssistantName;
        bool RetainedAdmission() => !disposed
            && ReferenceEquals(presenter, queueCancellationPresenter) && IsCallMutationHostEligible && !IsProtectedCall
            && CallPolicyRevision == call && privacyObservation.Current.TopologyRevision == privacy
            && auditImpactOwnerRevision() == owner
            && Interlocked.Read(ref settingsOwnershipBindingRevision) == binding
            && (origin == RequestOrigin.LocalUi || origin == RequestOrigin.ActivatedVoice
                && activationPrefixed && IsVoiceEnabled && HasVoiceConsent && CallObservation.AllowActivation
                && recovery == Volatile.Read(ref voiceRecoveryRevision)
                && string.Equals(name, AssistantName, StringComparison.Ordinal));
        bool Eligible() => RetainedAdmission() && epoch == Interlocked.Read(ref queueCancellationPreparationEpoch)
            && Interlocked.Read(ref workspaceSurfaceInputRevision) == input;
        if (!Eligible())
        {
            ShowInformation("Queue cancellation preparation denied.", "Use original typed input or the current activated assistant name with unchanged private host admission.");
            return;
        }
        if (presenter is null)
        {
            ShowInformation("Queue cancellation preparation unavailable.", "The private native Sessions review is not bound. No alternate session or model fallback is used.");
            return;
        }
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Presentation, origin);
        try
        {
            if (command.Confirm is { } confirm)
            {
                var decision = presenter.CaptureQueueCancellationDecision(origin);
                if (decision is null)
                {
                    queueCancellationVoiceReadback = null;
                    activity.Complete(HostOperationOutcome.Cancelled);
                    ShowInformation("Queue cancellation not confirmed.",
                        "No single current queue cancellation review is available. Open Sessions and review the exact conversation and pending subset. No review was replaced or cancellation requested.");
                    return;
                }
                await AnswerQueueCancellationReviewAsync(decision, origin, Eligible, confirm);
                activity.Complete(HostOperationOutcome.Completed);
                return;
            }
            queueCancellationVoiceReadback = null;
            var admitted = (Func<bool>)RetainedAdmission;
            if (!command.SelectedNumbers.IsDefaultOrEmpty)
            {
                var resolved = await ResolveSelectedQueueCancellationAsync(command, origin, Eligible, RetainedAdmission);
                command = resolved.Command;
                admitted = resolved.IsCurrent;
            }
            var displayed = await presenter.PrepareQueueCancellationAsync(command, origin, admitted, CancellationToken.None);
            if (!Eligible()) { activity.Complete(HostOperationOutcome.Cancelled); return; }
            ShowInformation(displayed ? "Queue cancellation review prepared." : "Queue cancellation review not opened.",
                SessionQueueCancellationReviewCommand.Boundary + " If cancelled, unavailable or stale, request a fresh exact review.");
            if (displayed && origin == RequestOrigin.ActivatedVoice)
            {
                var decision = presenter.CaptureQueueCancellationDecision(origin)
                    ?? throw new InvalidOperationException("The prepared native cancellation review changed.");
                await AnswerQueueCancellationReviewAsync(decision, origin, Eligible);
            }
            activity.Complete(displayed ? HostOperationOutcome.Completed : HostOperationOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException
            or UnauthorizedAccessException or OperationCanceledException or ArgumentException)
        {
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            ApplicationLog.QueueCancellationPreparationFailed(logger, exception.GetType().Name);
            if (!Eligible()) { return; }
            ShowFailure("Queue cancellation preparation unavailable.",
                $"{AssistantName} couldn't confirm the cancellation review. Choose the conversation in Sessions, list its queue again and request a fresh review. Check Sessions before retrying; no cancellation or rollback is confirmed.");
        }
    }

    private async Task AnswerQueueCancellationReviewAsync(
        ISessionQueueCancellationReviewPresenter.QueueCancellationDecision decision, RequestOrigin origin,
        Func<bool> admitted, bool? confirm = null)
    {
        bool Current() => admitted() && decision.IsCurrent();
        if (!Current()) { throw new OperationCanceledException("The cancellation review is no longer current."); }
        var readback = queueCancellationVoiceReadback;
        var heard = readback is { } previous && previous.Id == decision.ReviewId && queueCancellationTime.GetUtcNow() < previous.ExpiresUtc;
        bool? reply = null;
        if (origin == RequestOrigin.ActivatedVoice && !heard)
        {
            queueCancellationVoiceReadback = null;
            reply = await SpeakExactQuestionAsync(decision.Readback, Current,
                new("session queue cancellation confirm", "session queue cancellation discard"), CancellationToken.None);
            if (!Current()) { throw new OperationCanceledException("The cancellation review changed during readback."); }
            queueCancellationVoiceReadback = (decision.ReviewId, queueCancellationTime.GetUtcNow().AddMinutes(2));
        }
        if (reply is not null || confirm == false || confirm == true && (origin == RequestOrigin.LocalUi || heard))
        {
            queueCancellationVoiceReadback = null;
            var choice = reply ?? confirm!.Value;
            var answer = DecisionAnswer.Capture(decision.ReviewId, decision.SessionId, decision.Revision, decision.ReviewOrigin, choice);
            using var commit = HostActivity.BeginRoot(
                new(new(Guid.NewGuid()), answer.SessionId, new(Guid.NewGuid()), answer.AnswerChannel),
                HostActivityLayer.Application, HostOperation.Request, answer.Causes);
            try
            {
                var completed = await decision.Execute(answer.Accepted, answer.AnswerChannel, Current, CancellationToken.None);
                commit.Complete(completed ? HostOperationOutcome.Completed : HostOperationOutcome.Unknown);
                ShowInformation(completed ? choice ? "Queue cancellation confirmed." : "Queue cancellation review discarded."
                    : "Queue cancellation unconfirmed.", "Check the reviewed conversation in Sessions for the result. No automatic retry or rollback is claimed.");
            }
            catch (Exception exception)
            {
                commit.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                throw;
            }
        }
        else
        {
            ShowInformation("Queue cancellation awaiting confirmation.", decision.Readback);
        }
    }
}
