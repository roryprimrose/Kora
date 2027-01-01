using System.Diagnostics;

using Kora.Application.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;

namespace Kora.Application.Scripts;

/// <summary>
/// Owns one script run: the pre-run review, every permission asked while it runs, the run's audit and trace,
/// and the readable result.
/// </summary>
public sealed partial class ScriptRunWorkflow(IScriptHost host, HostAuthorizationService authorization, ISecurityAuditLog audit,
    ScriptFileAccessService? fileAccess = null)
{
    private readonly ScriptFileAccessService? fileAccessService = fileAccess;
    private HostAuthorizationService Authorization => authorization;
    public async Task<ScriptRunReport> RunAsync(ScriptRunRequest run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var request = run.Request;
        if (request.InvocationId is null || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                && !(request.Origin == RequestOrigin.Scheduled && HostActivity.Current is { } parent
                    && request.IsWithinIntent(parent.Request))
            || cancellationToken.IsCancellationRequested || !run.Admitted()
            || !string.Equals(ScriptIdentity.ForReviewedText(run.Script.Name, run.Script.Text).ContentDigest,
                run.Identity.ContentDigest, StringComparison.Ordinal))
        { throw new InvalidOperationException("A script run needs the original user's current request."); }
        var cause = HostActivity.Current;
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Tool,
            cause is null ? [] : [new ActivityLink(cause.Activity!.Context)]);
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ScriptExecution, "script.run",
            SecurityAuditOutcome.Requested, request.Origin == RequestOrigin.Scheduled ? SecurityAuditInitiator.System
                : request.Origin == RequestOrigin.ActivatedVoice
                ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            request.TaskId.Value.ToString("D"));
        audit.Write(requested);
        var handler = new Handler(this, run, activity);
        ScriptRunResult result;
        try { result = await host.RunAsync(run.Script, handler, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Cancelled, "script-cancelled"));
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            audit.Write(requested.WithOutcome(SecurityAuditOutcome.Failed, "script-host-failed"));
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
        finally
        {
            // The host retains its ownership slot on a failed physical join; do not release that run's handles.
            if (host.IsQuiescent) { await handler.ReleaseFilesAsync().ConfigureAwait(false); }
        }
        var (outcome, reason) = result.Outcome switch
        {
            ScriptRunOutcome.Completed => (SecurityAuditOutcome.Succeeded, "script-completed"),
            ScriptRunOutcome.CompletedWithErrors => (SecurityAuditOutcome.Failed, "script-completed-with-errors"),
            ScriptRunOutcome.Declined => (SecurityAuditOutcome.Denied, "script-declined"),
            ScriptRunOutcome.Invalid => (SecurityAuditOutcome.Failed, "script-invalid"),
            ScriptRunOutcome.Cancelled => (SecurityAuditOutcome.Cancelled, "script-cancelled"),
            ScriptRunOutcome.TimedOut => (SecurityAuditOutcome.Failed, "script-timed-out"),
            ScriptRunOutcome.Unavailable => (SecurityAuditOutcome.Failed, "script-host-unavailable"),
            _ => (SecurityAuditOutcome.Failed, "script-host-failed"),
        };
        audit.Write(requested.WithOutcome(outcome, reason));
        activity.Complete(result.Outcome switch
        {
            ScriptRunOutcome.Completed => HostOperationOutcome.Completed,
            ScriptRunOutcome.Cancelled => HostOperationOutcome.Cancelled,
            _ => HostOperationOutcome.Failed,
        });
        return new(run.Script.Name, result);
    }

    private async Task<ScriptAccessDecision> AskAsync(ScriptRunRequest run, HostActivity runActivity,
        Func<HostRequest, ScriptPermissionReview> create, CancellationToken cancellationToken)
        => await AskCoreAsync(run, runActivity, create, null, cancellationToken).ConfigureAwait(false);

    private async Task<ScriptAccessDecision> AskCoreAsync(ScriptRunRequest run, HostActivity runActivity,
        Func<HostRequest, ScriptPermissionReview> create, Action<ScriptPermissionReview>? completed,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!run.Admitted()) { return ScriptAccessDecision.Denied; }
        var original = run.Request;
        // Each question is its own invocation of the run's task, so it publishes and is audited separately.
        var request = new HostRequest(original.RequestId, original.SessionId, original.TaskId, original.Origin, new(Guid.NewGuid()));
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Policy,
            [new ActivityLink(runActivity.Activity!.Context)]);
        try
        {
            var review = create(request);
            bool Admitted() => run.Admitted() && !cancellationToken.IsCancellationRequested;
            var presented = await run.Present(review, Admitted, cancellationToken).ConfigureAwait(false);
            var decision = await CompleteAsync(review, presented, cancellationToken).ConfigureAwait(false);
            if (decision == ScriptAccessDecision.Allowed && !Admitted()) { decision = ScriptAccessDecision.Denied; }
            if (decision == ScriptAccessDecision.Allowed) { completed?.Invoke(review); }
            activity.Complete(decision switch
            {
                ScriptAccessDecision.Allowed => HostOperationOutcome.Completed,
                ScriptAccessDecision.CancelRun => HostOperationOutcome.Cancelled,
                _ => HostOperationOutcome.Failed,
            });
            return decision;
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    private async Task<ScriptAccessDecision> CompleteAsync(ScriptPermissionReview review,
        ScriptPermissionPresentation presentation, CancellationToken cancellationToken)
    {
        var proposal = review.Proposal;
        var decision = presentation.Decision;
        if (presentation.Presented is not { } presented)
        {
            return decision is { Outcome: HostInteractionOutcome.Consumed, Admission: { } admitted }
                && admitted.Proposal == proposal ? ScriptAccessDecision.Allowed : ScriptAccessDecision.Denied;
        }
        if (decision.Outcome == HostInteractionOutcome.Cancelled) { return ScriptAccessDecision.CancelRun; }
        if (decision is not { Outcome: HostInteractionOutcome.Approved, Grant: { } grant, Question: { Status: QuestionStatus.Answered } answer }
            || grant.ApprovedProposal != proposal || presented.Proposal != proposal
            || answer.Key != presented.Key.Next() || answer.Proposal != proposal
            || answer.SessionGeneration != presented.SessionGeneration || !answer.Spec.Matches(presented.Spec)
            || answer.AnswerChannel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || answer.AnswerChannel == RequestOrigin.ActivatedVoice
                && (grant.CreatorChannel != RequestOrigin.ActivatedVoice
                    || presentation.Readback is not { } readback || !readback.MatchesScript(presented, review))
            || grant.Scope == Kora.Core.Authorization.OperationGrantScope.Never)
        { return ScriptAccessDecision.Denied; }
        var consumed = await authorization.ConsumeAsync(proposal.Request, grant.Id, grant.Revision, cancellationToken)
            .ConfigureAwait(false);
        return consumed is { Outcome: HostInteractionOutcome.Consumed, Admission: { } admission } && admission.Proposal == proposal
            ? ScriptAccessDecision.Allowed : ScriptAccessDecision.Denied;
    }

    private sealed partial class Handler(ScriptRunWorkflow owner, ScriptRunRequest run, HostActivity activity) : IScriptRunHandler
    {
        private sealed record ApprovedResourceReview(ScriptPermissionReview Approval, ScriptStaticReview Resources);
        private int reviewed;
        private ApprovedResourceReview? approvedResources;

        public async Task<bool> ReviewAsync(ScriptStaticReview review, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(review);
            if (Interlocked.Exchange(ref reviewed, 1) != 0) { return false; }
            var decision = await owner.AskCoreAsync(run, activity,
                request => ScriptPermissionReview.ForScript(request, run.Identity, run.Script, review),
                accepted => Volatile.Write(ref approvedResources, new(accepted, review)), cancellationToken)
                .ConfigureAwait(false);
            if (decision != ScriptAccessDecision.Allowed) { Volatile.Write(ref reviewed, 2); }
            else if (run.ExecutionAdmitted is { } admit) { await admit(cancellationToken).ConfigureAwait(false); }
            return decision == ScriptAccessDecision.Allowed;
        }

        public async Task<ScriptAccessDecision> RequestAccessAsync(ScriptAccessRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (Volatile.Read(ref reviewed) != 1 || !run.Admitted()) { return ScriptAccessDecision.Denied; }
            if (Volatile.Read(ref approvedResources) is { } approved && approved.Resources.Resources.Contains(request))
            {
                using var coverage = HostActivity.BeginRoot(approved.Approval.Proposal.Request, HostActivityLayer.Application,
                    HostOperation.Policy, [new ActivityLink(activity.Activity!.Context)]);
                var covered = await owner.Authorization.TryUseFreshScriptCoverageAsync(approved.Approval, request, cancellationToken).ConfigureAwait(false);
                coverage.Complete(covered == ScriptAccessDecision.Allowed ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
                if (covered is { } decision) { return run.Admitted() ? decision : ScriptAccessDecision.Denied; }
            }
            return await owner.AskAsync(run, activity,
                invocation => ScriptPermissionReview.ForAccess(invocation, run.Script.Name, request, run.Identity),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
