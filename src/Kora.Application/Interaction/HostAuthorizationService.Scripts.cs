using System.Collections.Concurrent;

using Kora.Application.Scripts;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;

namespace Kora.Application.Interaction;

public sealed partial class HostAuthorizationService
{
    // Native and spoken answers return through separate calls. Keep content only while this presenter owns the review.
    private readonly ConcurrentDictionary<HostOperationProposal, SavedScriptInspection> liveScripts = new();

    internal async Task<ScriptPermissionPresentation> PresentScriptAsync(ScriptPermissionReview review,
        ScriptPermissionPresenter present, Func<bool> admitted, CancellationToken token)
    {
        if (review.Inspection is not { } script) { return await present(review, admitted, token).ConfigureAwait(false); }
        script.Validate(review.Proposal);
        if (!liveScripts.TryAdd(review.Proposal, script))
        { throw new InvalidOperationException("The script already has a live review."); }
        try { return await present(review, admitted, token).ConfigureAwait(false); }
        finally { liveScripts.TryRemove(review.Proposal, out _); }
    }

    // Only an approval commits a grant in the answer transitions that retain a reviewed script.
    private SavedScriptInspection? ApprovedScript(HostInteractionDecision decision) =>
        decision.Grant is { Scope: not OperationGrantScope.Once } grant
            && liveScripts.TryGetValue(grant.ApprovedProposal, out var script) ? script : null;

    internal async Task<ScriptAccessDecision?> TryUseFreshScriptCoverageAsync(ScriptPermissionReview approved,
        ScriptAccessRequest access, CancellationToken token)
    {
        var decision = await transaction.RunAsync(approved.Proposal.Request, "approval.script-current-scope", snapshot =>
        {
            if (!snapshot.RequiresFreshRetryReview || snapshot.Proposal != approved.Proposal)
            { return (snapshot, new(HostInteractionOutcome.Drafted, "no-current-retry-script-scope")); }
            if (!Eligible(snapshot, approved.Proposal.Request))
            { return InteractionTransaction.Reject(snapshot, "script-scope-retired"); }
            if (FindScriptGrant(snapshot, approved.Proposal.Request, ScriptPermissionReview.Governing(access.Resource),
                OperationGrantScope.Never) is not null)
            { return InteractionTransaction.Reject(snapshot, "script-resource-never"); }
            var valid = snapshot.Grants.Any(grant => grant.ApprovedProposal == approved.Proposal
                && grant.Scope == OperationGrantScope.Once
                && grant.Status == OperationGrantStatus.Consumed)
                && snapshot.Questions.Any(question => question.Proposal == approved.Proposal
                    && question.Status == QuestionStatus.Answered && question.Draft?.Choices is ["once"]);
            return valid ? (snapshot, new(HostInteractionOutcome.Approved, "fresh-script-scope-current"))
                : InteractionTransaction.Reject(snapshot, "fresh-script-scope-missing");
        }, token).ConfigureAwait(false);
        return decision.Outcome == HostInteractionOutcome.Drafted ? null
            : decision.Outcome == HostInteractionOutcome.Approved ? ScriptAccessDecision.Allowed : ScriptAccessDecision.Denied;
    }
    /// <summary>
    /// Decides one script permission from retained grants, or presents the question. Never on the resource
    /// denies without asking; an Always or this-session grant on it admits it.
    /// </summary>
    public ValueTask<HostInteractionDecision> RequestScriptPermissionAsync(ScriptPermissionReview review,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        var request = review.Proposal.Request;
        return transaction.RunAsync(request, "approval.script-permission", snapshot =>
        {
            if (!Eligible(snapshot, request) || snapshot.Proposal != review.Proposal
                || snapshot.Questions.Any(question => question.Proposal == review.Proposal))
            { return InteractionTransaction.Reject(snapshot, "script-permission-not-current"); }
            var observed = ObserveContent(snapshot, request).Item1;
            if (FindScriptGrant(observed, request, review.Candidates, OperationGrantScope.Never) is { } never)
            { return (observed, new(HostInteractionOutcome.Denied, "script-permission-never", Grant: never)); }
            if (observed.RequiresFreshRetryReview)
            { return Present(observed, request, consentSpec: review.CreateSpec(access => State(observed, request, access))); }
            // A model-written script's review is the user's own decision, so Approve all doesn't make it.
            if (observed.EffectivePermission.Level == SessionPermissionLevel.ApproveAll && !review.AlwaysShown)
            { return AutoApprove(observed, request, "script-permission"); }
            var allowed = FindScriptGrant(observed, request, review.Candidates, OperationGrantScope.Perpetual)
                ?? FindScriptGrant(observed, request, review.Candidates, OperationGrantScope.Session);
            if (allowed is not null)
            {
                var used = allowed with
                {
                    Revision = new(checked(allowed.Revision.Value + 1)),
                    UseCount = checked(allowed.UseCount + 1),
                    LastUsedAt = time.GetUtcNow(),
                };
                var next = observed with { Grants = observed.Grants.SetItem(observed.Grants.IndexOf(allowed), used) };
                return Admit(next, SessionPermissionBasis.ExistingGrant, HostInteractionOutcome.Consumed,
                    "script-permission-granted", used);
            }
            return Present(observed, request, consentSpec: review.CreateSpec(access => State(observed, request, access)));
        }, cancellationToken);
    }

    private static ScriptPermissionState State(HostInteractionSnapshot snapshot, HostRequest request, ScriptAccessRequest access)
    {
        var candidates = ScriptPermissionReview.Governing(access.Resource);
        return FindScriptGrant(snapshot, request, candidates, OperationGrantScope.Never) is not null ? ScriptPermissionState.Never
            : FindScriptGrant(snapshot, request, candidates, OperationGrantScope.Perpetual) is not null ? ScriptPermissionState.Always
            : FindScriptGrant(snapshot, request, candidates, OperationGrantScope.Session) is not null ? ScriptPermissionState.Session
            : ScriptPermissionState.Ask;
    }

    private static OperationGrant? FindScriptGrant(HostInteractionSnapshot snapshot, HostRequest request,
        IReadOnlyList<ExactOperationBinding> candidates, OperationGrantScope scope)
    {
        foreach (var candidate in candidates)
        {
            var grant = snapshot.Grants.FirstOrDefault(item => item.Status == OperationGrantStatus.Active && item.Scope == scope
                && item.ApprovedProposal.Binding == candidate && item.ApprovedProposal.Effect == HostOperationEffect.BoundedWrite
                && (scope != OperationGrantScope.Session || item.ApprovedProposal.Request.SessionId == request.SessionId
                    && item.SessionGeneration == snapshot.Session.Generation));
            if (grant is not null) { return grant; }
        }
        return null;
    }
}
