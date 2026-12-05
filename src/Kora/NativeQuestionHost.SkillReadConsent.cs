using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Auditing;

namespace Kora;

internal sealed partial class NativeQuestionHost
{
    private HostTaskCoordinator? skillReadTasks;
    internal void BindSkillReadTasks(HostTaskCoordinator tasks) => skillReadTasks = tasks;

    internal async Task<RequestOrigin?> AskSkillReadConsentAsync(QuestionSpec spec,
        Func<bool> admitted, Func<NativeQuestionViewModel, CancellationToken, Task> present, CancellationToken token)
    {
        var request = HostActivity.RequireCurrent().Request;
        var tasks = skillReadTasks ?? throw new InvalidOperationException("Skill read-consent task ownership is unavailable.");
        if (disposed || !canInteract() || !admitted() || request.Origin != RequestOrigin.LocalUi
            || !string.Equals(spec.Purpose, "skill-read-consent", StringComparison.Ordinal)
            || !string.Equals(spec.SourceId, "host-skill-read", StringComparison.Ordinal)
            || callObservation is null || callObservation().IsProtected
            || Interlocked.CompareExchange(ref waiting, 1, 0) != 0)
        { throw new InvalidOperationException("The original exact skill read-consent owner is unavailable."); }
        var ownership = admissionRevision?.Invoke();
        var privacy = privateRevision?.Invoke();
        var focus = Interlocked.Read(ref focusRevision);
        var expiresAt = time.GetUtcNow().AddMinutes(2);
        var remaining = expiresAt - time.GetUtcNow();
        using var deadline = new CancellationTokenSource(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, time);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        bool Eligible() => !disposed && canInteract() && admitted() && !lifetime.IsCancellationRequested
            && ownership is not null && privacy is not null
            && ownership == admissionRevision?.Invoke() && privacy == privateRevision?.Invoke()
            && Interlocked.Read(ref focusRevision) == focus
            && time.GetUtcNow() < expiresAt && !callObservation().IsProtected;
        currentAdmission = Eligible;
        NativeQuestionViewModel? opened = null;
        HostTaskRecord? recorded = null;
        var outcome = HostTaskState.Failed;
        RequestOrigin? accepted = null;
        Exception? failure = null;
        try
        {
            recorded = await store.RecordControlIntentAsync(request, lifetime.Token);
            var session = await store.CreateSessionAsync(request, new("Skill source read consent"), lifetime.Token);
            await store.PublishTrustedSnapshotAsync(request,
                callObservation().Authorization(Eligible(), mandatoryGatesSatisfied: false), null, 0, lifetime.Token);
            var created = await questions.CreateAsync(request, spec, expiresAt, lifetime.Token);
            if (!Eligible() || created is not { Outcome: HostInteractionOutcome.Presented, Question: { } initial }
                || initial.SessionGeneration != session.Generation)
            { throw new InvalidOperationException("The exact skill read consent was not durably presented."); }
            opened = new(initial, questions, authorization, reviews, Eligible, time, logger);
            current = opened;
            Interlocked.Exchange(ref currentFocusRevision, focus);
            opened.BindVoiceReplies(voiceReplies, () => ReferenceEquals(current, opened) && Eligible());
            await present(opened, lifetime.Token);
            var decision = await opened.Completion.WaitAsync(lifetime.Token);
            accepted = Eligible() && decision is { Outcome: HostInteractionOutcome.Answered, Question: { } answer }
                && answer.Key == initial.Key.Next() && answer.SessionGeneration == initial.SessionGeneration
                && answer.AnswerChannel is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
                && answer.Draft?.Choices is ["read"] ? answer.AnswerChannel : null;
            outcome = accepted is null ? HostTaskState.Cancelled : HostTaskState.Succeeded;
        }
        catch (OperationCanceledException exception) { outcome = HostTaskState.Cancelled; failure = exception; }
        catch (Exception exception) { failure = exception; }
        try
        {
            opened?.Close("Exact source read consent ended. No prior answer authorizes another source read.");
#pragma warning disable VSTHRD003 // Join this exact native question/reply owner before releasing its slot.
            await Task.WhenAll(opened?.OperationQuiescence ?? Task.CompletedTask, voiceReplies?.Quiescence ?? Task.CompletedTask);
#pragma warning restore VSTHRD003
        }
        catch (Exception exception)
        {
            outcome = HostTaskState.Failed;
            failure = failure is null ? exception : new AggregateException(failure, exception);
        }
        try
        {
            if (recorded is not null)
            {
                var audit = new SecurityAuditEvent(request.RequestId.Value, SecurityAuditCategory.SecurityApproval,
                    "skills.read-consent", outcome == HostTaskState.Succeeded ? SecurityAuditOutcome.Succeeded
                        : outcome == HostTaskState.Cancelled ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Failed,
                    accepted == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
                    request.TaskId.Value.ToString("D"));
                using var auditActivity = HostActivity.BeginAudit(request, audit);
                try
                {
                    await store.TransactAsync(request, snapshot =>
                    {
                        if (snapshot.Intent.Request != request || snapshot.Intent.IsTerminal
                            || outcome == HostTaskState.Succeeded && !Eligible())
                        { throw new InvalidOperationException("Exact source-read consent terminal authority changed."); }
                        var retired = snapshot.Questions.Select(question => question.Status == QuestionStatus.Pending
                            ? question with { Key = question.Key.Next(), Status = QuestionStatus.Cancelled } : question).ToImmutableArray();
                        var completed = snapshot with { Questions = retired };
                        var terminal = new HostInteractionDecision(outcome == HostTaskState.Succeeded
                            ? HostInteractionOutcome.Answered : HostInteractionOutcome.Cancelled, "skill-read-consent-ended");
                        return new(completed, terminal, audit);
                    }, CancellationToken.None);
                    await tasks.RecordOutcomeAsync(recorded, outcome, CancellationToken.None);
                    auditActivity.Complete(outcome == HostTaskState.Succeeded ? HostOperationOutcome.Completed
                        : outcome == HostTaskState.Cancelled ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                }
                catch { auditActivity.Complete(HostOperationOutcome.Failed); throw; }
            }
        }
        catch (Exception exception) { failure = failure is null ? exception : new AggregateException(failure, exception); }
        finally
        {
            current = null;
            currentAdmission = null;
            Volatile.Write(ref waiting, 0);
        }
        if (failure is not null) { ExceptionDispatchInfo.Throw(failure); }
        return accepted;
    }
}
