using Kora.Core.Authorization;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Network;
using Kora.Core.Storage;

namespace Kora.Application.Interaction;

public sealed partial class HostAuthorizationService(
    IHostInteractionStore store,
    TimeProvider time,
    IPreapprovedUriConfiguration? preapprovedUris = null,
    Kora.Core.Authorization.SessionPermission.ISessionPermissionReviewer? reviewer = null)
{
    private readonly InteractionTransaction transaction = new(store);
    private static readonly QuestionSpec ApprovalSpec = new("Approve this exact host-resolved operation?",
        QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
        purpose: "authorization", sourceId: "host-operation");

    public async ValueTask<ExactGrantBatchDecision> RevokeExactBatchAsync(HostRequest request, HostRevision controlGeneration,
        ExactGrantBatch preview, Func<bool> admitted, CancellationToken cancellationToken)
    {
        preview.Validate();
        if (store is not IExactGrantStore exact || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || request.InvocationId is not null
            || !ReferenceEquals(HostActivity.RequireCurrent().Request, request))
        {
            throw new InvalidOperationException("Exact batch revocation requires fresh original user intent.");
        }
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            "approval.revoke-exact-batch", SecurityAuditOutcome.Requested,
            request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            request.TaskId.Value.ToString("D"));
        using var activity = HostActivity.BeginAudit(request, requested);
        try
        {
            var result = await exact.RevokeExactGrantBatchAsync(request, controlGeneration, preview, requested,
                admitted, cancellationToken).ConfigureAwait(false);
            activity.Complete(result.Outcome == HostInteractionOutcome.Revoked
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return result;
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

    public async ValueTask<HostInteractionDecision> RevokeExactAsync(HostRequest request, HostRevision controlGeneration,
        ExactGrantInspection preview, Func<bool> admitted, CancellationToken cancellationToken)
    {
        if (store is not IExactGrantStore exact || request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || request.Origin == RequestOrigin.ActivatedVoice && request.InvocationId is not null
            || !ReferenceEquals(HostActivity.RequireCurrent().Request, request))
        {
            throw new InvalidOperationException("Exact revocation requires fresh host-resolved original user intent.");
        }
        var requested = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
            "approval.revoke-exact", SecurityAuditOutcome.Requested,
            request.Origin == RequestOrigin.ActivatedVoice ? SecurityAuditInitiator.VoiceCommand : SecurityAuditInitiator.LocalUser,
            request.TaskId.Value.ToString("D"), preview.Grant.Id.Value);
        using var activity = HostActivity.BeginAudit(request, requested);
        try
        {
            var result = await exact.RevokeExactGrantAsync(request, controlGeneration, preview, requested,
                admitted, cancellationToken).ConfigureAwait(false);
            activity.Complete(result.Outcome == HostInteractionOutcome.Revoked
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            return result;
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

    public ValueTask<HostInteractionDecision> PresentAsync(HostRequest request, CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.present", snapshot => Present(snapshot, request), cancellationToken);

    /// <summary>Approve all bypasses grants; other levels retain exact grant-or-review behavior.</summary>
    public ValueTask<HostInteractionDecision> RequestGrantAsync(
        HostRequest request, QuestionSpec spec, CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.tool-grant", snapshot =>
        {
            if (!Eligible(snapshot, request))
            { return InteractionTransaction.Reject(snapshot, "operation-not-admitted"); }
            if (snapshot.RequiresFreshRetryReview) { return Present(snapshot, request, consentSpec: spec); }
            if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll)
            { return AutoApprove(snapshot, request, spec.SourceId ?? "host-operation"); }
            var observed = ObserveContent(snapshot, request).Item1;
            var grant = FindApplicableGrant(observed, request);
            return grant is null ? Present(observed, request, consentSpec: spec)
                : Consume(observed, request, grant.Id, grant.Revision);
        }, cancellationToken);

    public ValueTask<HostInteractionDecision> PresentMcpOnceAsync(HostRequest request, Mcp.McpReview review,
        CancellationToken cancellationToken) => transaction.RunAsync(request, "approval.mcp-once", snapshot =>
    {
        if (!Eligible(snapshot, request) || !review.IsBoundTo(snapshot.Proposal!)
            || snapshot.Questions.Any(question => question.Proposal == snapshot.Proposal))
        { return InteractionTransaction.Reject(snapshot, "exact-mcp-proposal-not-current"); }
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll)
        {
            return AutoApprove(snapshot, request, review.ProcessAction is not null ? "mcp-local-process"
                : review.Stage == Mcp.McpReviewStage.ResultContinuation ? "mcp-result-continuation"
                : review.Identity.Stdio is null ? "mcp-remote-disclosure" : "mcp-stdio-read");
        }
        if (review.ProcessAction is { } processAction)
        {
            var processSpec = new QuestionSpec(
                "Review the complete held local process identity and separate " + processAction
                + " authority. Approval permits this exact process operation once only.",
                QuestionKind.SingleChoice, [new("once", "Approve this process operation once")],
                purpose: "authorization", sourceId: "mcp-process-" + processAction);
            return Present(ObserveContent(snapshot, request).Item1, request, consentSpec: processSpec);
        }
        if (review.Stage == Mcp.McpReviewStage.ResultContinuation)
        {
            var destination = review.Conversation is null ? "local" : "Settings-selected " + review.Conversation.Execution.Selection.Provider;
            var continuationSpec = new QuestionSpec(
                "Review the complete actual MCP result and original task. Separately consent to ONE continuation"
                + " of this exact " + destination + " model task. Invocation approval is not result-use consent."
                + " Declining does not roll back the external read.",
                QuestionKind.SingleChoice, [new("once", "Consent to one " + destination + " continuation")],
                purpose: "authorization", sourceId: review.IsSpokenResultContinuation
                    ? review.Conversation is null ? "mcp-local-result-continuation" : "mcp-selected-provider-result-continuation"
                    : "mcp-native-result-continuation");
            return Present(ObserveContent(snapshot, request).Item1, request, consentSpec: continuationSpec);
        }
        var spec = new QuestionSpec("Review the complete exact " + (review.Identity.Stdio is null ? "HTTPS" : "local stdio") + " MCP " + review.Stage
            + " record, including destination, transport identity, schema and any outgoing arguments. "
            + "Choose a duration for this exact mapping, " + (review.Identity.Stdio is null ? "account" : "local profile")
            + ", schema and arguments only.",
            QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
            purpose: "authorization", sourceId: review.IsSpokenToolCall || review.IsSpokenPreparationReview || review.IsSpokenCapabilityReview
                ? review.Identity.Stdio is null ? "mcp-https-read-only" : "mcp-stdio-read-only"
                : "mcp-native-review");
        return RequestExternalGrant(snapshot, request, spec);
    }, cancellationToken);

    public ValueTask<HostInteractionDecision> PresentWebPageOnceAsync(
        HostRequest request, Uri address, CancellationToken cancellationToken) =>
        PresentWebPageOnceCoreAsync(request, address, null, null, cancellationToken);

    public ValueTask<HostInteractionDecision> PresentConversationWebPageAsync(
        Kora.Application.Network.ConversationWebPageReview review, CancellationToken cancellationToken) =>
        PresentWebPageOnceCoreAsync(review.Proposal.Request, review.Address, review.Spec, review.Proposal, cancellationToken);

    private ValueTask<HostInteractionDecision> PresentWebPageOnceCoreAsync(
        HostRequest request, Uri address, QuestionSpec? consentSpec, HostOperationProposal? expected,
        CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.web-page-once", snapshot =>
        {
            if (!Eligible(snapshot, request) || !WebPageAccessBinding.Matches(snapshot.Proposal!, address)
                || expected is not null && snapshot.Proposal != expected
                || snapshot.Questions.Any(question => question.Proposal == snapshot.Proposal))
            { return InteractionTransaction.Reject(snapshot, "exact-page-proposal-not-current"); }
            if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll)
            {
                return AutoApprove(snapshot, request, "web-address-disclosure",
                    automaticApproval: WebDisclosureAudit(snapshot));
            }
            var spec = consentSpec ?? new QuestionSpec(
                "Approve retrieval of this exact public page for the original local model request? "
                + "Other destinations and redirects are not approved. Page text stays local.\n" + address.AbsoluteUri,
                QuestionKind.SingleChoice, [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
                purpose: "authorization", sourceId: "local-web-page");
            return RequestExternalGrant(snapshot, request, spec);
        }, cancellationToken);

    private (HostInteractionSnapshot, HostInteractionDecision) RequestExternalGrant(
        HostInteractionSnapshot snapshot, HostRequest request, QuestionSpec spec)
    {
        var observed = ObserveContent(snapshot, request).Item1;
        var grant = FindApplicableGrant(observed, request);
        return grant is null ? Present(observed, request, consentSpec: spec)
            : Consume(observed, request, grant.Id, grant.Revision);
    }

    public ValueTask<HostInteractionDecision> RequestWebPageAccessAsync(
        HostRequest request,
        Uri address,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        return transaction.RunAsync(
            request,
            "approval.web-page-access",
            snapshot => RequestWebPageAccess(snapshot, request, address),
            cancellationToken);
    }

    private (HostInteractionSnapshot, HostInteractionDecision) RequestWebPageAccess(
        HostInteractionSnapshot snapshot,
        HostRequest request,
        Uri address)
    {
        if (!Eligible(snapshot, request))
        {
            return InteractionTransaction.Reject(snapshot, "web-destination-not-admitted");
        }
        var proposal = snapshot.Proposal!;
        if (!WebPageAccessBinding.Matches(proposal, address))
        {
            return InteractionTransaction.Reject(snapshot, "web-destination-not-admitted");
        }
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll)
        { return AutoApprove(snapshot, request, "web-address-disclosure", automaticApproval: WebDisclosureAudit(snapshot)); }
        if (preapprovedUris is null)
        {
            return InteractionTransaction.Reject(snapshot, "preapproved-uri-policy-unavailable");
        }
        if (preapprovedUris.IsPreapproved(address))
        {
            return (snapshot, new(HostInteractionOutcome.Approved, "preapproved-address"));
        }
        return Present(snapshot, request, eligibilityConfirmed: true);
    }

    private static AutomaticApprovalAudit WebDisclosureAudit(HostInteractionSnapshot snapshot)
    {
        var proposal = snapshot.Proposal!;
        var binding = proposal.Binding;
        return new(proposal.Request, snapshot.EffectivePermission, binding.ActionId, proposal.Effect,
            "web-address-disclosure", binding.TrackedContentDigest, proposal.ProposalId, proposal.Revision, binding,
            binding.DestinationDigest, binding.IdentityDigest, binding.DefinitionDigest,
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Array.Empty<byte>())));
    }

    private (HostInteractionSnapshot, HostInteractionDecision) Present(
        HostInteractionSnapshot snapshot,
        HostRequest request,
        bool eligibilityConfirmed = false, QuestionSpec? consentSpec = null)
    {
        if (!eligibilityConfirmed && !Eligible(snapshot, request))
        {
            return InteractionTransaction.Reject(snapshot, "operation-not-admitted");
        }
        var proposal = snapshot.Proposal!;
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll
            && !Scripts.ScriptPermissionReview.IsAlwaysShown(proposal) && !snapshot.RequiresFreshRetryReview)
        { return AutoApprove(snapshot, request, "host-operation"); }
        if (snapshot.Questions.Any(q => q.Proposal == proposal))
        {
            return InteractionTransaction.Reject(snapshot, "duplicate-proposal", HostInteractionOutcome.Conflict);
        }
        var spec = consentSpec ?? (proposal.Effect == HostOperationEffect.VoiceOrCallSettings
            ? new QuestionSpec("Confirm this exact protected control operation. Session action policy cannot supply this confirmation.",
                QuestionKind.SingleChoice, [new("once", "Once")], purpose: "authorization", sourceId: "host-operation")
            : ApprovalSpec);
        if (snapshot.RequiresFreshRetryReview)
        {
            spec = new(spec.Text + " This is a new retry attempt; previous actions are not undone. Approve this exact action once or cancel.",
                QuestionKind.SingleChoice, [new("once", "Allow once")], purpose: spec.Purpose, sourceId: spec.SourceId);
        }
        var question = new HostQuestionRecord(new(request, new(Guid.NewGuid()), new(1)),
            spec, snapshot.Session.Generation, proposal.ExpiresAt, Proposal: proposal);
        return (snapshot with { Questions = snapshot.Questions.Add(question) },
            new(HostInteractionOutcome.Presented, "approval-presented", question));
    }

    public ValueTask<HostInteractionDecision> ApproveAsync(HostQuestionKey key, QuestionAnswer answer,
        RequestOrigin channel, CancellationToken cancellationToken) =>
        transaction.RunAsync(key.Request, "approval.confirm", snapshot => Approve(snapshot, key, answer, channel),
            cancellationToken, savedScript: ApprovedScript);

    public static bool SupportsSpokenReply(HostQuestionRecord question)
    {
        if (question.Proposal is not { } proposal || question.Spec.Kind != QuestionKind.SingleChoice
            || !string.Equals(question.Spec.Purpose, "authorization", StringComparison.Ordinal))
        { return false; }
        return question.Spec.SourceId switch
        {
            "local-web-page" => proposal.Effect == HostOperationEffect.BoundedRead
                && string.Equals(proposal.Binding.ActionId, WebPageAccessBinding.ActionId, StringComparison.Ordinal),
            "mcp-https-read-only" or "mcp-stdio-read-only" or "mcp-local-result-continuation"
                or "mcp-selected-provider-result-continuation" => proposal.Effect == HostOperationEffect.BoundedRead
                && proposal.Binding.SourcePartition is "mcp" && proposal.Binding.ActionId is "mcp.read-only",
            "bundled-fixed-script" => proposal.Effect == HostOperationEffect.BoundedWrite
                && proposal.Binding.SourcePartition is "bundled"
                && proposal.Binding.ActionId is "session.lock" or "computer.shutdown" or "computer.restart",
            "script-review" => proposal.Effect == HostOperationEffect.BoundedWrite
                && proposal.Binding.SourcePartition is "script-host" && proposal.Binding.ActionId is "script.run",
            "script-access" => proposal.Effect == HostOperationEffect.BoundedWrite
                && proposal.Binding.SourcePartition is "script-host" && proposal.Binding.ActionId is "script.program" or "script.web",
            "mcp-process-launch" or "mcp-process-cleanup" => IsMcpProcessProposal(proposal)
                && string.Equals(question.Spec.SourceId,
                    proposal.Binding.ActionId.Replace("mcp.process.", "mcp-process-", StringComparison.Ordinal), StringComparison.Ordinal),
            "host-operation" or "clipboard-read" or "clipboard-local-explanation" =>
                !proposal.Binding.ActionId.StartsWith("mcp.", StringComparison.Ordinal)
                && !string.Equals(proposal.Binding.ActionId, WebPageAccessBinding.ActionId, StringComparison.Ordinal),
            var source when Screen.ScreenToolPermissionPolicy.IsQuestionSource(source, proposal) =>
                proposal.Effect == HostOperationEffect.BoundedRead,
            _ => false,
        };
    }

    public static bool MatchesReplyTarget(HostQuestionRecord expected, HostQuestionRecord? actual) =>
        actual is not null && expected.Key == actual.Key && expected.Spec.Matches(actual.Spec)
        && expected.SessionGeneration == actual.SessionGeneration && expected.ExpiresAt == actual.ExpiresAt
        && expected.Status == actual.Status && expected.Proposal == actual.Proposal;

    public ValueTask<HostInteractionDecision> ReviewReplyAsync(HostQuestionRecord expected,
        RequestOrigin channel, Func<bool> admitted, CancellationToken cancellationToken) =>
        transaction.RunAsync(expected.Key.Request, "approval.reply-review", snapshot =>
            Reply(snapshot, expected, channel, admitted, () =>
                (snapshot, new(HostInteractionOutcome.Presented, "exact-approval-reviewed", expected))),
            cancellationToken);

    public ValueTask<HostInteractionDecision> ApproveAsync(HostQuestionRecord expected, QuestionAnswer answer,
        RequestOrigin channel, Func<bool> admitted, CancellationToken cancellationToken, DecisionAnswer? backgroundAnswer = null) =>
        transaction.RunAsync(expected.Key.Request, "approval.confirm", snapshot =>
            !MatchesBackgroundAnswer(expected, channel, backgroundAnswer)
                ? InteractionTransaction.Reject(snapshot, "exact-background-answer-unavailable")
                : channel == RequestOrigin.ActivatedVoice && answer.Choices is not (["once"] or ["session"] or ["perpetual"])
                ? InteractionTransaction.Reject(snapshot, "native-approval-required")
                : Reply(snapshot, expected, channel, admitted, () => Approve(snapshot, expected.Key, answer, channel)),
            cancellationToken, answerChannel: backgroundAnswer?.AnswerChannel, savedScript: ApprovedScript);

    public ValueTask<HostInteractionDecision> CancelReplyAsync(HostQuestionRecord expected,
        RequestOrigin channel, Func<bool> admitted, CancellationToken cancellationToken, DecisionAnswer? backgroundAnswer = null) =>
        transaction.RunAsync(expected.Key.Request, "approval.cancel-reply", snapshot =>
            !MatchesBackgroundAnswer(expected, channel, backgroundAnswer)
                ? InteractionTransaction.Reject(snapshot, "exact-background-answer-unavailable")
                : Reply(snapshot, expected, channel, admitted, () =>
                HostQuestionService.Replace(snapshot, expected with
                {
                    Key = expected.Key.Next(), Status = QuestionStatus.Cancelled, AnswerChannel = channel,
                }, HostInteractionOutcome.Cancelled, "exact-approval-denied")), cancellationToken, answerChannel: backgroundAnswer?.AnswerChannel);

    private static bool MatchesBackgroundAnswer(HostQuestionRecord expected, RequestOrigin channel, DecisionAnswer? answer) =>
        answer is null || answer.DecisionId == expected.Key.QuestionId.Value
            && answer.SessionScope == expected.Key.Request.SessionId && answer.DecisionRevision == expected.Key.Revision.Value
            && answer.AnswerChannel == channel;

    private (HostInteractionSnapshot, HostInteractionDecision) Reply(HostInteractionSnapshot snapshot,
        HostQuestionRecord expected, RequestOrigin channel, Func<bool> admitted,
        Func<(HostInteractionSnapshot, HostInteractionDecision)> accept)
    {
        var index = InteractionTransaction.FindQuestion(snapshot, expected.Key);
        if (index < 0 || !MatchesReplyTarget(expected, snapshot.Questions[index])
            || expected.Status != QuestionStatus.Pending || expected.SessionGeneration != snapshot.Session.Generation
            || HostInteractionLifetime.Remaining(expected.ExpiresAt, time.GetUtcNow()) == TimeSpan.Zero
            || !Eligible(snapshot, expected.Key.Request)
            || expected.Proposal is null || expected.Proposal != snapshot.Proposal
            || snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll
                && !Scripts.ScriptPermissionReview.IsAlwaysShown(expected.Proposal) && !snapshot.RequiresFreshRetryReview
            || !admitted())
        { return InteractionTransaction.Reject(snapshot, "exact-approval-reply-unavailable"); }
        if (!snapshot.Policy.AllowsApprovalChannel(channel))
        { return InteractionTransaction.Reject(snapshot, "approval-channel-unavailable-use-native-ui"); }
        if (!SupportsSpokenReply(expected))
        { return InteractionTransaction.Reject(snapshot, "native-approval-required"); }
        return accept();
    }

    private (HostInteractionSnapshot, HostInteractionDecision) Approve(HostInteractionSnapshot snapshot,
        HostQuestionKey key, QuestionAnswer answer, RequestOrigin channel)
    {
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll
            && !Scripts.ScriptPermissionReview.IsAlwaysShown(snapshot.Proposal) && !snapshot.RequiresFreshRetryReview)
        { return InteractionTransaction.Reject(snapshot, "pending-review-retired-by-session-policy"); }
        var index = InteractionTransaction.FindQuestion(snapshot, key);
        if (index < 0)
        {
            return InteractionTransaction.Reject(snapshot, "question-conflict", HostInteractionOutcome.Conflict);
        }
        var question = snapshot.Questions[index];
        if (question.Status != QuestionStatus.Pending || question.SessionGeneration != snapshot.Session.Generation)
        {
            return InteractionTransaction.Reject(snapshot, "question-closed", HostInteractionOutcome.Conflict);
        }
        if (HostInteractionLifetime.Remaining(question.ExpiresAt, time.GetUtcNow()) == TimeSpan.Zero)
        {
            return HostQuestionService.Replace(snapshot, question with { Key = key.Next(), Status = QuestionStatus.Expired },
                HostInteractionOutcome.Expired, "question-expired");
        }
        if (!snapshot.Policy.AllowsApprovalChannel(channel,
            answer.Choices is ["perpetual"] ? OperationGrantScope.Perpetual : OperationGrantScope.Once))
        { return InteractionTransaction.Reject(snapshot, "approval-channel-unavailable-use-native-ui"); }
        if (channel == RequestOrigin.ActivatedVoice && answer.Choices is ["perpetual"]
            && question.Spec.SourceId is "script-review" or "script-access"
            && !snapshot.Policy.AllowSpokenAlwaysApprovalsDuringCalls)
        { return InteractionTransaction.Reject(snapshot, "approval-channel-unavailable-use-native-ui"); }
        if (!Eligible(snapshot, key.Request) || question.Proposal is null || question.Proposal != snapshot.Proposal
            || !question.Spec.Accepts(answer, submitting: true))
        {
            return InteractionTransaction.Reject(snapshot, "approval-not-applicable");
        }
        if (IsMcpProcessProposal(question.Proposal)
            && (answer.Choices is not ["once"]
                || !string.Equals(question.Spec.SourceId, question.Proposal.Binding.ActionId.Replace("mcp.process.", "mcp-process-", StringComparison.Ordinal), StringComparison.Ordinal)))
        { return InteractionTransaction.Reject(snapshot, "exact-once-process-consent-required"); }
        if (channel == RequestOrigin.ActivatedVoice
            && (!SupportsSpokenReply(question) || answer.Choices[0] is not ("once" or "session" or "perpetual")))
        { return InteractionTransaction.Reject(snapshot, "native-approval-required"); }
        var scope = answer.Choices[0] switch
        {
            "once" => OperationGrantScope.Once,
            "session" => OperationGrantScope.Session,
            "perpetual" => OperationGrantScope.Perpetual,
            "never" => OperationGrantScope.Never,
            _ => throw new InvalidDataException("The host approval schema is invalid."),
        };
        if (snapshot.RequiresFreshRetryReview && scope != OperationGrantScope.Once)
        { return InteractionTransaction.Reject(snapshot, "fresh-retry-once-approval-required"); }
        var grant = new OperationGrant(new(Guid.NewGuid()), new(1), question.Proposal, scope,
            snapshot.Session.Generation, channel, time.GetUtcNow());
        var answered = question with { Key = key.Next(), Status = QuestionStatus.Answered, Draft = answer, AnswerChannel = channel };
        return (snapshot with { Questions = snapshot.Questions.SetItem(index, answered), Grants = snapshot.Grants.Add(grant) },
            new(HostInteractionOutcome.Approved, "exact-approval-committed", answered, grant));
    }

    public ValueTask<HostInteractionDecision> ConsumeAsync(HostRequest request, HostId<ApprovalIdentity> grantId,
        HostRevision expectedRevision, CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.consume", snapshot => Consume(snapshot, request, grantId, expectedRevision), cancellationToken);

    private (HostInteractionSnapshot, HostInteractionDecision) Consume(HostInteractionSnapshot snapshot,
        HostRequest request, HostId<ApprovalIdentity> grantId, HostRevision expectedRevision)
    {
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll
            && !Scripts.ScriptPermissionReview.IsAlwaysShown(snapshot.Proposal) && !snapshot.RequiresFreshRetryReview)
        { return AutoApprove(snapshot, request, "host-operation"); }
        var index = snapshot.Grants.FindIndex(grant => grant.Id == grantId);
        if (index < 0)
        {
            return InteractionTransaction.Reject(snapshot, "grant-not-found");
        }
        var grant = snapshot.Grants[index];
        if (grant.Scope == OperationGrantScope.Never) { return InteractionTransaction.Reject(snapshot, "grant-not-applicable"); }
        if (grant.Status != OperationGrantStatus.Active || grant.Revision != expectedRevision)
        {
            return InteractionTransaction.Reject(snapshot, "grant-conflict", HostInteractionOutcome.Conflict);
        }
        var proposal = snapshot.Proposal;
        if (snapshot.RequiresFreshRetryReview && (grant.Scope != OperationGrantScope.Once
            || grant.ApprovedProposal != proposal || !snapshot.Questions.Any(question =>
                question.Proposal == proposal && question.Status == QuestionStatus.Answered && question.Draft?.Choices is ["once"])))
        { return InteractionTransaction.Reject(snapshot, "fresh-retry-approval-required"); }
        if (proposal is not null && grant.ApprovedProposal.Binding.HasObservedContentChange(proposal.Binding))
        {
            return Revoke(snapshot, index, grant, "observed-content-change");
        }
        if (grant.Scope is OperationGrantScope.Once or OperationGrantScope.Session
            && grant.ApprovedProposal.Request.SessionId == snapshot.Session.SessionId
            && (!snapshot.Session.IsActive || grant.SessionGeneration != snapshot.Session.Generation))
        {
            return Revoke(snapshot, index, grant, "work-session-ended");
        }
        if (!Eligible(snapshot, request) || grant.ApprovedProposal.Binding != proposal!.Binding
            || grant.ApprovedProposal.Effect != proposal.Effect
            || (grant.Scope == OperationGrantScope.Once && grant.ApprovedProposal != proposal)
            || (grant.Scope == OperationGrantScope.Session && grant.ApprovedProposal.Request.SessionId != request.SessionId)
            || (proposal.Effect == HostOperationEffect.VoiceOrCallSettings && grant.Scope != OperationGrantScope.Once))
        {
            return InteractionTransaction.Reject(snapshot, "grant-not-applicable");
        }
        if (IsMcpProcessProposal(proposal)
            && (grant.Scope != OperationGrantScope.Once
                || grant.CreatorChannel == RequestOrigin.ActivatedVoice
                    && !snapshot.Questions.Any(question => question.Proposal == proposal
                        && question.Status == QuestionStatus.Answered && question.AnswerChannel == grant.CreatorChannel
                        && question.Draft?.Choices is ["once"] && SupportsSpokenReply(question))))
        { return InteractionTransaction.Reject(snapshot, "exact-once-process-consent-required"); }
        if (snapshot.Admissions.Any(item => item.Proposal == snapshot.Proposal))
        { return InteractionTransaction.Reject(snapshot, "invocation-already-admitted", HostInteractionOutcome.Conflict); }
        var consumed = grant with
        {
            Revision = new(checked(grant.Revision.Value + 1)),
            UseCount = checked(grant.UseCount + 1),
            Status = grant.Scope == OperationGrantScope.Once ? OperationGrantStatus.Consumed : OperationGrantStatus.Active,
            LastUsedAt = time.GetUtcNow(),
        };
        var next = snapshot with { Grants = snapshot.Grants.SetItem(index, consumed) };
        return Admit(next, Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ExistingGrant,
            HostInteractionOutcome.Consumed, "grant-use-committed", consumed);
    }

    private static bool IsMcpProcessProposal(HostOperationProposal proposal) =>
        proposal.Effect == HostOperationEffect.BoundedWrite
        && proposal.Binding.SourcePartition is "mcp"
        && proposal.Binding.ActionId is "mcp.process.launch" or "mcp.process.cleanup";

    public ValueTask<HostInteractionDecision> ObserveContentAsync(HostRequest request, CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.content-change", snapshot => ObserveContent(snapshot, request), cancellationToken);

    private static (HostInteractionSnapshot, HostInteractionDecision) ObserveContent(HostInteractionSnapshot snapshot, HostRequest request)
    {
        if (snapshot.Proposal is not { } proposal || proposal.Request != request)
        {
            return InteractionTransaction.Reject(snapshot, "operation-not-admitted");
        }
        if (snapshot.EffectivePermission.Level == Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll)
        { return (snapshot, new(HostInteractionOutcome.Approved, "grants-not-evaluated")); }
        var grants = snapshot.Grants;
        for (var index = 0; index < grants.Length; index++)
        {
            var grant = grants[index];
            if (grant.Status == OperationGrantStatus.Active
                && grant.ApprovedProposal.Binding.HasObservedContentChange(proposal.Binding))
            {
                grants = grants.SetItem(index, grant with
                {
                    Revision = new(checked(grant.Revision.Value + 1)),
                    Status = OperationGrantStatus.Revoked,
                    RevocationReason = "observed-content-change"
                });
            }
        }
        return (snapshot with { Grants = grants }, new(HostInteractionOutcome.Revoked, "content-observation-committed"));
    }

    // Editing removes old authority; replacement needs a fresh reviewed proposal/confirmation, never an in-place widening.
    public ValueTask<HostInteractionDecision> RevokeAsync(HostRequest request, HostId<ApprovalIdentity> grantId,
        HostRevision expectedRevision, CancellationToken cancellationToken) =>
        transaction.RunAsync(request, "approval.revoke", snapshot => Remove(snapshot, grantId, expectedRevision), cancellationToken);

    private static (HostInteractionSnapshot, HostInteractionDecision) Remove(HostInteractionSnapshot snapshot,
        HostId<ApprovalIdentity> grantId, HostRevision expectedRevision)
    {
        var index = snapshot.Grants.FindIndex(grant => grant.Id == grantId);
        if (!InteractionTransaction.CanInteract(snapshot) || index < 0)
        {
            return InteractionTransaction.Reject(snapshot, "grant-not-found");
        }
        var grant = snapshot.Grants[index];
        if (grant.Revision != expectedRevision || grant.Status == OperationGrantStatus.Revoked)
        {
            return InteractionTransaction.Reject(snapshot, "grant-conflict", HostInteractionOutcome.Conflict);
        }
        return Revoke(snapshot, index, grant, "explicit-remove-or-edit");
    }

    private bool Eligible(HostInteractionSnapshot snapshot, HostRequest request) =>
        InteractionTransaction.CanInteract(snapshot) && snapshot.Policy.OtherMandatoryGatesSatisfied
        && snapshot.Proposal is { } proposal && proposal.Request == request
        && HostInteractionLifetime.Remaining(proposal.ExpiresAt, time.GetUtcNow()) != TimeSpan.Zero
        && proposal.Effect is not (HostOperationEffect.Unknown or HostOperationEffect.Prohibited)
        && (proposal.Effect != HostOperationEffect.VoiceOrCallSettings
            || snapshot.Policy.AllowsVoiceOrCallSettings(request.Origin));

    private static (HostInteractionSnapshot, HostInteractionDecision) Revoke(
        HostInteractionSnapshot snapshot, int index, OperationGrant grant, string reason)
    {
        var revoked = grant with
        {
            Revision = new(checked(grant.Revision.Value + 1)),
            Status = OperationGrantStatus.Revoked,
            RevocationReason = reason
        };
        return (snapshot with { Grants = snapshot.Grants.SetItem(index, revoked) },
            new(HostInteractionOutcome.Revoked, reason, Grant: revoked));
    }
}