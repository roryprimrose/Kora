using System.Text.Json;
using System.Collections.Immutable;

using AwesomeAssertions;
using Kora.Application.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Network;

namespace Kora.Application.UnitTests.Interaction;

[Collection("Host tracing")]
public sealed class HostAuthorizationServiceTests
{
    [Fact]
    public async Task FreshRetryRequiresANewOnceReviewEvenUnderApproveAll()
    {
        using var f = new InteractionFixture();
        f.Store.Change(snapshot => snapshot with
        {
            RequiresFreshRetryReview = true,
            Permission = Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(snapshot.Session)
                with { Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll },
        });
        var presented = await f.RunAsync(() => f.Authorization.AuthorizeAsync(f.Request, false, CancellationToken.None));
        presented.Outcome.Should().Be(HostInteractionOutcome.Presented);
        presented.Question!.Spec.Options.Select(option => option.Id).Should().Equal("once");
        presented.Question.Spec.Text.Should().Contain("previous actions are not undone");
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        var grant = (await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question, new(["once"]),
            RequestOrigin.LocalUi, static () => true, CancellationToken.None))).Grant!;
        grant.Scope.Should().Be(OperationGrantScope.Once);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Consumed);
        f.Store.Snapshot.Admissions.Should().ContainSingle();
    }

    [Fact]
    public async Task FreshRetryMcpProcessConsentOverridesApproveAllWithoutReusingAnAdmission()
    {
        using var f = new InteractionFixture();
        f.Store.Change(snapshot => snapshot with
        {
            RequiresFreshRetryReview = true,
            Permission = Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(snapshot.Session)
                with { Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll },
        });
        var question = await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.ProcessReview());
        question.Spec.Options.Select(option => option.Id).Should().Equal("once");
        question.Spec.Text.Should().Contain("new retry attempt");
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("current")]
    [InlineData("basis")]
    [InlineData("missing-grant")]
    [InlineData("wide-grant")]
    [InlineData("other-proposal")]
    [InlineData("missing-question")]
    [InlineData("pending-question")]
    [InlineData("missing-answer")]
    [InlineData("wide-answer")]
    public async Task FreshRetryDispatchRevalidatesItsExactOnceGrantAndAnsweredQuestion(string boundary)
    {
        using var f = new InteractionFixture();
        f.Store.Change(snapshot => snapshot with { RequiresFreshRetryReview = true });
        var grant = await f.GrantAsync();
        var consumed = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        var receipt = consumed.Admission!;
        if (boundary is "basis") { receipt = receipt with { Basis = Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ApproveAll }; }
        f.Store.Change(snapshot => snapshot with
        {
            Admissions = [receipt],
            Grants = boundary is "missing-grant" ? [] : snapshot.Grants.Select(item => item with
            {
                Scope = boundary is "wide-grant" ? OperationGrantScope.Session : item.Scope,
                ApprovedProposal = boundary is "other-proposal"
                    ? new(item.ApprovedProposal.Request, item.ApprovedProposal.ProposalId, new(2),
                        item.ApprovedProposal.Binding, item.ApprovedProposal.Effect, item.ApprovedProposal.ExpiresAt)
                    : item.ApprovedProposal,
            }).ToImmutableArray(),
            Questions = boundary is "missing-question" ? [] : snapshot.Questions.Select(question => question with
            {
                Status = boundary is "pending-question" ? QuestionStatus.Pending : question.Status,
                Draft = boundary is "missing-answer" ? null
                    : boundary is "wide-answer" ? new(["session"]) : question.Draft,
            }).ToImmutableArray(),
        });
        var validation = await f.RunAsync(() => f.Authorization.ValidateAdmissionAsync(f.Request, receipt, CancellationToken.None));
        var dispatch = await f.RunAsync(() => f.Authorization.DispatchAsync(f.Request, receipt, CancellationToken.None));
        validation.Outcome.Should().Be(boundary is "current" ? HostInteractionOutcome.Approved : HostInteractionOutcome.Denied);
        dispatch.Outcome.Should().Be(boundary is "current" ? HostInteractionOutcome.Consumed : HostInteractionOutcome.Conflict);
        f.Store.Snapshot.Admissions.Single().Dispatched.Should().Be(boundary is "current");
        f.Store.Snapshot.Grants.Should().OnlyContain(item => item.UseCount == 1);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("perpetual")]
    public async Task AnOlderWideScopeQuestionCannotApproveAFreshRetry(string scope)
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.Store.Change(snapshot => snapshot with { RequiresFreshRetryReview = true });
        var decision = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new([scope]),
            RequestOrigin.LocalUi, CancellationToken.None));
        decision.Reason.Should().Be("fresh-retry-once-approval-required");
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("session")]
    [InlineData("perpetual")]
    [InlineData("old-proposal")]
    [InlineData("missing-question")]
    [InlineData("open-question")]
    [InlineData("missing-answer")]
    [InlineData("wide-answer")]
    public async Task FreshRetryCannotConsumeOldOrUnconfirmedAuthority(string boundary)
    {
        using var f = new InteractionFixture();
        var old = await f.GrantAsync(boundary is "session" or "perpetual" ? boundary : "once");
        f.Rebind();
        var grant = boundary is "session" or "perpetual" or "old-proposal" ? old
            : old with { ApprovedProposal = f.Store.Snapshot.Proposal! };
        var question = f.Store.Snapshot.Questions.Single() with
        {
            Proposal = f.Store.Snapshot.Proposal,
            Status = boundary is "open-question" ? QuestionStatus.Pending : QuestionStatus.Answered,
            Draft = boundary is "missing-answer" ? null : new([boundary is "wide-answer" ? "session" : "once"]),
        };
        f.Store.Change(snapshot => snapshot with
        {
            RequiresFreshRetryReview = true,
            Grants = [grant],
            Questions = boundary is "missing-question" ? [] : [question],
            Permission = Kora.Core.Authorization.SessionPermission.SessionPermissionPolicy.Default(snapshot.Session)
                with { Level = Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll },
        });
        var decision = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        decision.Reason.Should().Be("fresh-retry-approval-required");
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        f.Store.Snapshot.Grants.Single().UseCount.Should().Be(0);
    }

    [Fact]
    public async Task ProcessVoiceGrantCannotBeConsumedWithoutTheExactCommittedVoiceAnswer()
    {
        using var f = new InteractionFixture();
        await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.ProcessReview());
        var grant = new OperationGrant(new(Guid.NewGuid()), new(1), f.Store.Snapshot.Proposal!,
            OperationGrantScope.Once, f.Store.Snapshot.Session.Generation, RequestOrigin.ActivatedVoice, f.Time.GetUtcNow());
        f.Store.Change(snapshot => snapshot with { Grants = [grant] });
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        f.Store.Snapshot.Grants.Single().Status.Should().Be(OperationGrantStatus.Active);
    }

    [Fact]
    public async Task ProcessSourceLabelCannotPromoteAnUnrelatedOperationToSpokenConsent()
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        question = question with { Spec = new("Forged process label", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: "mcp-process-launch") };
        HostAuthorizationService.SupportsSpokenReply(question).Should().BeFalse();
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("launch", "once", false, false, false)]
    [InlineData("cleanup", "once", false, false, false)]
    [InlineData("launch", "deny", false, false, false)]
    [InlineData("cleanup", "deny", false, false, false)]
    [InlineData("launch", "once", true, false, false)]
    [InlineData("cleanup", "deny", true, false, false)]
    [InlineData("cleanup", "once", true, true, false)]
    [InlineData("launch", "once", false, false, true)]
    [InlineData("cleanup", "deny", false, false, true)]
    [InlineData("launch", "session", false, false, false)]
    [InlineData("cleanup", "perpetual", false, false, false)]
    public async Task SpokenProcessCardsPreserveOnceOnlyConsentCurrentnessCallPolicyAndActualChannel(
        string action, string choice, bool call, bool allow, bool stale)
    {
        using var f = new InteractionFixture();
        var question = await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.ProcessReview(action));
        question.Spec.Options.Select(option => option.Id).Should().Equal("once");
        f.Store.Change(s => s with { Policy = s.Policy with
        { IsProtectedCall = call, AllowSpokenApprovalsDuringCalls = allow } });
        if (stale) { f.ChangeProposal(revision: new(2)); }
        var result = await f.RunAsync(() => choice is "deny"
            ? f.Authorization.CancelReplyAsync(question, RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None)
            : f.Authorization.ApproveAsync(question, new([choice]), RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        if (stale || call && !allow || choice is "session" or "perpetual")
        {
            result.Outcome.Should().Be(HostInteractionOutcome.Denied);
            f.Store.Snapshot.Grants.Should().BeEmpty();
            f.Store.Snapshot.Questions.Single().Should().Be(question);
        }
        else
        {
            result.Outcome.Should().Be(choice is "deny" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            if (choice is "deny") { f.Store.Snapshot.Grants.Should().BeEmpty(); }
            else
            {
                var grant = result.Grant!;
                grant.Scope.Should().Be(OperationGrantScope.Once);
                grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
                (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))
                    .Outcome.Should().Be(HostInteractionOutcome.Consumed);
            }
        }
    }

    [Theory]
    [InlineData("once", false, false, false, false)]
    [InlineData("session", false, false, false, false)]
    [InlineData("perpetual", false, false, false, false)]
    [InlineData("deny", false, false, false, false)]
    [InlineData("once", true, false, false, false)]
    [InlineData("deny", true, false, false, false)]
    [InlineData("session", true, true, false, false)]
    [InlineData("perpetual", true, true, false, false)]
    [InlineData("perpetual", true, true, true, false)]
    [InlineData("once", false, false, false, true)]
    public async Task BundledRepliesPreserveExactScopesCurrentnessAndProtectedCallPolicy(
        string choice, bool call, bool allow, bool allowAlways, bool stale)
    {
        using var f = new InteractionFixture();
        var question = await SpokenApprovalReadbackTests.PresentBundled(f);
        f.Store.Change(s => s with { Policy = s.Policy with
        { IsProtectedCall = call, AllowSpokenApprovalsDuringCalls = allow, AllowSpokenAlwaysApprovalsDuringCalls = allowAlways } });
        if (stale) { f.ChangeProposal(revision: new(2)); }
        var result = await f.RunAsync(() => choice is "deny"
            ? f.Authorization.CancelReplyAsync(question, RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None)
            : f.Authorization.ApproveAsync(question, new([choice]), RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        if (stale || call && (!allow || choice is "perpetual" && !allowAlways))
        {
            result.Outcome.Should().Be(HostInteractionOutcome.Denied);
            f.Store.Snapshot.Grants.Should().BeEmpty();
            f.Store.Snapshot.Questions.Single().Should().Be(question);
        }
        else
        {
            result.Outcome.Should().Be(choice is "deny" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            if (choice is "deny") { f.Store.Snapshot.Grants.Should().BeEmpty(); }
            else
            {
                result.Grant!.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
                result.Grant.Scope.Should().Be(choice switch
                { "once" => OperationGrantScope.Once, "session" => OperationGrantScope.Session, _ => OperationGrantScope.Perpetual });
            }
        }
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("once", OperationGrantScope.Once)]
    [InlineData("session", OperationGrantScope.Session)]
    [InlineData("perpetual", OperationGrantScope.Perpetual)]
    public async Task SpokenExactReplyCommitsTheActualChannelWithoutDispatch(string choice, OperationGrantScope scope)
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        var reviewed = await f.RunAsync(() =>
            f.Authorization.ReviewReplyAsync(question, RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        reviewed.Question.Should().BeSameAs(question);
        var result = await f.RunAsync(() =>
            f.Authorization.ApproveAsync(question, new([choice]), RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Approved);
        result.Grant!.Scope.Should().Be(scope);
        result.Grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
        result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        result.Question.Key.Should().Be(question.Key.Next());
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        f.Request.Origin.Should().Be(RequestOrigin.LocalUi);
        f.Store.Commits.Last().Audit.Initiator.Should().Be(Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand);
    }

    [Fact]
    public async Task VoiceCannotInterpretAnUnknownApprovalChoiceAsPerpetualAuthority()
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
            new("Unknown duration", QuestionKind.SingleChoice, [new("other", "Other")],
                purpose: "authorization", sourceId: "host-operation"), CancellationToken.None))).Question!;
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question.Key, new(["other"]),
            RequestOrigin.ActivatedVoice, CancellationToken.None));
        result.Reason.Should().Be("native-approval-required");
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Questions.Single().Should().Be(question);
    }

    [Fact]
    public async Task SpokenDenialCancelsOnlyTheExactApprovalWithoutCreatingAuthority()
    {
        using var f = new InteractionFixture();
        var other = await f.QuestionAsync();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        var result = await f.RunAsync(() =>
            f.Authorization.CancelReplyAsync(question, RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Cancelled);
        result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        f.Store.Snapshot.Questions.Single(q => q.Key == other.Key).Status.Should().Be(QuestionStatus.Pending);
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("changed")]
    [InlineData("closed")]
    [InlineData("generation")]
    [InlineData("expired")]
    [InlineData("proposal")]
    [InlineData("unlocked")]
    [InlineData("admission")]
    [InlineData("call")]
    [InlineData("approve-all")]
    public async Task ReplyRefusalRetainsPendingCardsAndNeverCreatesAGrant(string boundary)
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        f.Store.Change(s => boundary switch
        {
            "absent" => s with { Questions = [] },
            "changed" => s with { Questions = s.Questions.SetItem(0, question with
                { Spec = new("Changed operation", QuestionKind.SingleChoice, [new("once", "Once")],
                    purpose: "authorization", sourceId: "host-operation") }) },
            "closed" => s with { Questions = s.Questions.SetItem(0, question with { Status = QuestionStatus.Cancelled }) },
            "generation" => s with { Session = s.Session with { Generation = new(2) } },
            "proposal" => s with { Proposal = null },
            "unlocked" => s with { Policy = s.Policy with { IsUnlocked = false } },
            "call" => s with { Policy = s.Policy with { IsProtectedCall = true, AllowSpokenApprovalsDuringCalls = false } },
            "approve-all" => s with { Permission = new(s.Session.SessionId, s.Session.Generation, new(1),
                Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll) },
            _ => s,
        });
        if (boundary is "expired") { f.Time.Now = question.ExpiresAt; }
        var before = f.Store.Snapshot.Questions;
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["once"]),
            RequestOrigin.ActivatedVoice, () => boundary is not "admission", CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Questions.Should().Equal(before);
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("mcp-local-result-continuation")]
    [InlineData("mcp-process-start")]
    [InlineData("bundled-fixed-script")]
    public async Task NativeOnlyCardsRefuseRepliesEvenOutsideCalls(string source)
    {
        using var f = new InteractionFixture();
        var spec = new QuestionSpec("Exact native-only consent", QuestionKind.SingleChoice,
            [new("once", "Once")], purpose: "authorization", sourceId: source);
        var question = (await f.RunAsync(() =>
            f.Authorization.RequestGrantAsync(f.Request, spec, CancellationToken.None))).Question!;
        var result = await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Reason.Should().Be("native-approval-required");
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question.Key, new(["once"]),
            RequestOrigin.ActivatedVoice, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Questions.Single().Status.Should().Be(QuestionStatus.Pending);
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("web", false, false, "once")]
    [InlineData("web", true, false, "once")]
    [InlineData("web", true, true, "session")]
    [InlineData("https", false, false, "session")]
    [InlineData("https", true, false, "once")]
    [InlineData("https", true, true, "once")]
    [InlineData("stdio", false, false, "once")]
    [InlineData("stdio", true, false, "session")]
    [InlineData("stdio", true, true, "session")]
    public async Task ExactWebAndMcpCardsRespectCallPolicyAndCommitOnlyBoundedSpokenGrants(
        string source, bool call, bool allow, string choice)
    {
        using var f = new InteractionFixture();
        var question = source is "web" ? await SpokenApprovalReadbackTests.PresentPage(f)
            : await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.Mcp(source is "stdio"));
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = call, AllowSpokenApprovalsDuringCalls = allow } });
        var review = await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        review.Outcome.Should().Be(call && !allow ? HostInteractionOutcome.Denied : HostInteractionOutcome.Presented);
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new([choice]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(call && !allow ? HostInteractionOutcome.Denied : HostInteractionOutcome.Approved);
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        if (call && !allow)
        {
            f.Store.Snapshot.Questions.Single().Should().Be(question);
            f.Store.Snapshot.Grants.Should().BeEmpty();
        }
        else { result.Grant!.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Theory]
    [InlineData("web")]
    [InlineData("https")]
    [InlineData("stdio")]
    public async Task DirectVoiceApprovalSavesAlwaysForWebOrMcp(string source)
    {
        using var f = new InteractionFixture();
        var question = source is "web" ? await SpokenApprovalReadbackTests.PresentPage(f)
            : await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.Mcp(source is "stdio"));
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question.Key, new(["perpetual"]),
            RequestOrigin.ActivatedVoice, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
        var grant = f.Store.Snapshot.Grants.Should().ContainSingle().Subject;
        grant.Scope.Should().Be(OperationGrantScope.Perpetual);
        grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
    }

    [Theory]
    [InlineData("local-web-page", HostOperationEffect.BoundedWrite, "network.get-web-page", "builtin")]
    [InlineData("local-web-page", HostOperationEffect.BoundedRead, "bounded.read", "builtin")]
    [InlineData("mcp-https-read-only", HostOperationEffect.BoundedWrite, "mcp.read-only", "mcp")]
    [InlineData("mcp-stdio-read-only", HostOperationEffect.BoundedRead, "mcp.read-only", "builtin")]
    [InlineData("mcp-stdio-read-only", HostOperationEffect.BoundedRead, "mcp.process.launch", "mcp")]
    [InlineData("bundled-fixed-script", HostOperationEffect.BoundedRead, "session.lock", "bundled")]
    [InlineData("bundled-fixed-script", HostOperationEffect.BoundedWrite, "session.lock", "builtin")]
    [InlineData("bundled-fixed-script", HostOperationEffect.BoundedWrite, "mcp.process.launch", "bundled")]
    public async Task DisclosureLabelsCannotPromoteOtherOperationsToSpokenApproval(
        string source, HostOperationEffect effect, string action, string partition)
    {
        using var f = new InteractionFixture();
        var b = f.Store.Snapshot.Proposal!.Binding;
        f.ChangeProposal(binding: new(action, partition, b.SkillId, b.DefinitionDigest, b.DeclaredResourceDigest,
            b.TrackedContentDigest, b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest,
            b.IdentityDigest, b.DestinationDigest, b.TransformationDigest, b.PolicyRevision), effect: effect);
        var spec = new QuestionSpec("Relabeled operation", QuestionKind.SingleChoice, [new("once", "Once")],
            purpose: "authorization", sourceId: source);
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request, spec, CancellationToken.None))).Question!;
        HostAuthorizationService.SupportsSpokenReply(question).Should().BeFalse();
    }

    [Theory]
    [InlineData(QuestionKind.Text, "authorization")]
    [InlineData(QuestionKind.SingleChoice, "ordinary-question")]
    public async Task NonAuthorizationShapesNeverAcquireSpokenApproval(QuestionKind kind, string purpose)
    {
        using var f = new InteractionFixture();
        var spec = new QuestionSpec("Not an approval card", kind,
            kind == QuestionKind.SingleChoice ? [new("once", "Once")] : [],
            maximumTextLength: kind == QuestionKind.Text ? 100 : 0, purpose: purpose, sourceId: "host-operation");
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request, spec, CancellationToken.None))).Question!;
        (await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question, RequestOrigin.ActivatedVoice,
            static () => true, CancellationToken.None))).Reason.Should().Be("native-approval-required");
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, "once")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, "session")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, "perpetual")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "once")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "session")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "perpetual")]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, "once", true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "session", true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, "once", true, true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "perpetual", true, true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, "perpetual", true, true, true)]
    public async Task McpPreparationCardsAcceptExactSpokenApproval(Kora.Application.Mcp.McpReviewStage stage,
        string choice, bool call = false, bool allow = false, bool always = false)
    {
        using var f = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.Mcp(false) with { Stage = stage };
        var question = await SpokenApprovalReadbackTests.PresentMcp(f, review);
        f.Store.Change(s => s with { Policy = s.Policy with
        { IsProtectedCall = call, AllowSpokenApprovalsDuringCalls = allow, AllowSpokenAlwaysApprovalsDuringCalls = always } });
        (await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question, RequestOrigin.ActivatedVoice,
            static () => true, CancellationToken.None))).Outcome.Should().Be(
                call && !allow ? HostInteractionOutcome.Denied : HostInteractionOutcome.Presented);
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new([choice]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        if (call && (!allow || choice is "perpetual" && !always))
        {
            result.Outcome.Should().Be(HostInteractionOutcome.Denied);
            f.Store.Snapshot.Grants.Should().BeEmpty();
            f.Store.Snapshot.Questions.Single().Should().Be(question);
            return;
        }
        result.Outcome.Should().Be(HostInteractionOutcome.Approved);
        result.Grant!.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
        result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, false)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, false)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.Connection, true)]
    [InlineData(Kora.Application.Mcp.McpReviewStage.ToolSelection, true)]
    public async Task McpPreparationDenialAndStalenessNeverCreateAuthority(Kora.Application.Mcp.McpReviewStage stage, bool stale)
    {
        using var f = new InteractionFixture();
        var question = await SpokenApprovalReadbackTests.PresentMcp(f, SpokenApprovalReadbackTests.Mcp(false) with { Stage = stage });
        if (stale) { f.ChangeProposal(revision: new(2)); }
        var result = await f.RunAsync(() => f.Authorization.CancelReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(stale ? HostInteractionOutcome.Denied : HostInteractionOutcome.Cancelled);
        if (!stale) { result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice); }
        else { f.Store.Snapshot.Questions.Single().Should().Be(question); }
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, "once", false, false, false)]
    [InlineData(false, "session", false, false, false)]
    [InlineData(false, "perpetual", false, false, false)]
    [InlineData(false, "deny", false, false, false)]
    [InlineData(false, "once", true, false, false)]
    [InlineData(false, "session", true, true, false)]
    [InlineData(false, "perpetual", true, true, false)]
    [InlineData(false, "perpetual", true, true, true)]
    [InlineData(true, "once", false, false, false)]
    [InlineData(true, "deny", false, false, false)]
    [InlineData(true, "session", false, false, false)]
    [InlineData(true, "perpetual", false, false, false)]
    [InlineData(true, "once", true, false, false)]
    [InlineData(true, "once", true, true, false)]
    public async Task CapabilityAndContentCardsPreserveOfferedScopesCallPolicyAndTypedVoiceAudit(
        bool content, string choice, bool call, bool allow, bool always)
    {
        using var f = new InteractionFixture();
        var review = SpokenApprovalReadbackTests.CapabilityReview(stage: content
            ? Kora.Application.Mcp.McpReviewStage.ResultContinuation : Kora.Application.Mcp.McpReviewStage.Invocation);
        var question = await SpokenApprovalReadbackTests.PresentMcp(f, review);
        f.Store.Change(s => s with { Policy = s.Policy with
        { IsProtectedCall = call, AllowSpokenApprovalsDuringCalls = allow, AllowSpokenAlwaysApprovalsDuringCalls = always } });
        var result = await f.RunAsync(() => choice is "deny"
            ? f.Authorization.CancelReplyAsync(question, RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None)
            : f.Authorization.ApproveAsync(question, new([choice]), RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        if (call && (!allow || choice is "perpetual" && !always) || content && choice is "session" or "perpetual")
        {
            result.Outcome.Should().Be(HostInteractionOutcome.Denied);
            f.Store.Snapshot.Questions.Single().Should().Be(question);
            f.Store.Snapshot.Grants.Should().BeEmpty();
        }
        else
        {
            result.Outcome.Should().Be(choice is "deny" ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            if (choice is "deny") { result.Grant.Should().BeNull(); }
            else { result.Grant!.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice); }
        }
        f.Store.Snapshot.Admissions.Should().BeEmpty();
        JsonSerializer.Serialize(f.Store.Commits.Select(commit => commit.Audit)).Should()
            .NotContain("private-native-argument").And.NotContain("first complete private block");
    }

    [Fact]
    public async Task AlwaysDuringCallsNeedsItsSeparateSettingAndLeavesOnceAndSessionAvailable()
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = true, AllowSpokenApprovalsDuringCalls = true } });
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["perpetual"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None))).Reason.Should().Be("approval-channel-unavailable-use-native-ui");
        f.Store.Snapshot.Grants.Should().BeEmpty();
        (await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["session"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Approved);
    }

    [Fact]
    public async Task SpokenAlwaysCommitsDuringCallsOnlyWhenBothSettingsAreEnabled()
    {
        using var f = new InteractionFixture();
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        f.Store.Change(s => s with { Policy = s.Policy with
        { IsProtectedCall = true, AllowSpokenApprovalsDuringCalls = true, AllowSpokenAlwaysApprovalsDuringCalls = true } });
        var result = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["perpetual"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Grant!.Scope.Should().Be(OperationGrantScope.Perpetual);
        result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("ordinary")]
    [InlineData("stale-proposal")]
    public async Task ClosedOrdinaryAndSupersededRecordsCannotBecomeApprovalAnswers(string boundary)
    {
        using var f = new InteractionFixture();
        var question = boundary is "ordinary" ? await f.QuestionAsync()
            : (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        if (boundary is "closed")
        {
            question = question with { Status = QuestionStatus.Cancelled };
            f.Store.Change(s => s with { Questions = s.Questions.SetItem(0, question) });
        }
        if (boundary is "stale-proposal") { f.ChangeProposal(revision: new(2)); }
        var before = f.Store.Snapshot.Questions;
        var result = await f.RunAsync(() => f.Authorization.CancelReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Questions.Should().Equal(before);
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("mcp.inspect")]
    [InlineData("network.get-web-page")]
    public async Task NativeBindingCannotBeRelabeledAsAGenericHostApproval(string action)
    {
        using var f = new InteractionFixture();
        var digest = new string('a', 64);
        f.ChangeProposal(binding: new(action, "builtin", "inspect", digest, digest, digest, digest,
            digest, digest, digest, digest, digest, new(1)));
        var question = (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Question!;
        var result = await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        result.Reason.Should().Be("native-approval-required");
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("clipboard-read")]
    [InlineData("clipboard-local-explanation")]
    public async Task ClipboardApprovalSourcesUseTheSameExactSpokenGrantReview(string source)
    {
        using var f = new InteractionFixture();
        var spec = new QuestionSpec("Approve this exact local clipboard operation?", QuestionKind.SingleChoice,
            [new("once", "Once")], purpose: "authorization", sourceId: source);
        var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(
            f.Request, spec, CancellationToken.None))).Question!;
        var review = await f.RunAsync(() => f.Authorization.ReviewReplyAsync(question,
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        review.Outcome.Should().Be(HostInteractionOutcome.Presented);
        var answer = await f.RunAsync(() => f.Authorization.ApproveAsync(question, new(["once"]),
            RequestOrigin.ActivatedVoice, static () => true, CancellationToken.None));
        answer.Outcome.Should().Be(HostInteractionOutcome.Approved);
        f.Store.Snapshot.Grants.Single().CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ToolGrantSkipsReviewOnlyForAdmittedApproveAll(bool eligible)
    {
        using var fixture = new InteractionFixture();
        fixture.Store.Change(snapshot => snapshot with
        {
            Policy = snapshot.Policy with { OtherMandatoryGatesSatisfied = eligible },
            Permission = new(snapshot.Session.SessionId, snapshot.Session.Generation, new(1),
                Kora.Core.Authorization.SessionPermission.SessionPermissionLevel.ApproveAll),
        });
        var spec = new QuestionSpec("Allow the tool?", QuestionKind.SingleChoice,
            [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")]);
        var decision = await fixture.RunAsync(() =>
            fixture.Authorization.RequestGrantAsync(fixture.Request, spec, TestContext.Current.CancellationToken));
        decision.Outcome.Should().Be(eligible ? HostInteractionOutcome.Consumed : HostInteractionOutcome.Denied);
        fixture.Store.Snapshot.Grants.Should().BeEmpty();
        if (eligible)
        { decision.Admission!.Basis.Should().Be(Kora.Core.Authorization.SessionPermission.SessionPermissionBasis.ApproveAll); }
        else { fixture.Store.Snapshot.Admissions.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebRequestsFailClosedWithoutAnExactProposalOrPreapprovalPolicy(bool missingProposal)
    {
        var address = new Uri("https://example.com/page");
        using var f = new InteractionFixture();
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));
        if (missingProposal) { f.Store.Change(snapshot => snapshot with { Proposal = null }); }
        var decision = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));
        decision.Reason.Should().Be(missingProposal
            ? "web-destination-not-admitted" : "preapproved-uri-policy-unavailable");
        decision.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Questions.Should().BeEmpty();
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task MissingPreapprovalPolicyRejectsWebAccessAndNullAddressIsInvalid()
    {
        var address = new Uri("https://example.com/page");
        using var f = new InteractionFixture();
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));

        var decision = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));

        decision.Outcome.Should().Be(HostInteractionOutcome.Denied);
        decision.Reason.Should().Be("preapproved-uri-policy-unavailable");
        var proposal = f.Store.Snapshot.Proposal!;
        WebPageAccessBinding.Matches(
                new(
                    proposal.Request,
                    proposal.ProposalId,
                    proposal.Revision,
                    proposal.Binding,
                    HostOperationEffect.BoundedWrite,
                    proposal.ExpiresAt),
                address)
            .Should().BeFalse();
        var otherAction = new ExactOperationBinding(
            "other",
            proposal.Binding.SourcePartition,
            proposal.Binding.SkillId,
            proposal.Binding.DefinitionDigest,
            proposal.Binding.DeclaredResourceDigest,
            proposal.Binding.TrackedContentDigest,
            proposal.Binding.ImplementationDigest,
            proposal.Binding.InvocationDigest,
            proposal.Binding.ResourceDigest,
            proposal.Binding.IdentityDigest,
            proposal.Binding.DestinationDigest,
            proposal.Binding.TransformationDigest,
            proposal.Binding.PolicyRevision);
        WebPageAccessBinding.Matches(
                new(
                    proposal.Request,
                    proposal.ProposalId,
                    proposal.Revision,
                    otherAction,
                    proposal.Effect,
                    proposal.ExpiresAt),
                address)
            .Should().BeFalse();
        FluentActions.Invoking(() => WebPageAccessBinding.Matches(null!, address))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() =>
                f.Authorization.RequestWebPageAccessAsync(f.Request, null!, CancellationToken.None))
            .Should().Throw<ArgumentNullException>();

        using var missing = new InteractionFixture();
        missing.Store.Change(snapshot => snapshot with { Proposal = null });
        var missingProposal = await missing.RunAsync(() =>
            missing.Authorization.RequestWebPageAccessAsync(
                missing.Request,
                address,
                CancellationToken.None));
        missingProposal.Reason.Should().Be("web-destination-not-admitted");
    }

    [Fact]
    public async Task Preapproved_web_destination_satisfies_only_the_address_grant()
    {
        var address = new Uri("https://api.example.com/page");
        using var f = new InteractionFixture(
            preapprovedUris: new UriConfiguration(["https://*.example.com/*"]));
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));

        var decision = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));

        decision.Outcome.Should().Be(HostInteractionOutcome.Approved);
        decision.Reason.Should().Be("preapproved-address");
        f.Store.Snapshot.Questions.Should().BeEmpty();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Change(snapshot => snapshot with
        {
            Policy = snapshot.Policy with { OtherMandatoryGatesSatisfied = false },
        });
        (await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Denied);
    }

    [Fact]
    public async Task Unmatched_web_destination_uses_the_normal_exact_grant_question()
    {
        var address = new Uri("https://other.example/page");
        using var f = new InteractionFixture(
            preapprovedUris: new UriConfiguration(["https://approved.example/*"]));
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));

        var presented = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));

        presented.Outcome.Should().Be(HostInteractionOutcome.Presented);
        presented.Question!.Proposal.Should().Be(f.Store.Snapshot.Proposal);
        var grant = await f.RunAsync(() => f.Authorization.ApproveAsync(
            presented.Question.Key,
            new(["once"]),
            RequestOrigin.LocalUi,
            CancellationToken.None));
        grant.Outcome.Should().Be(HostInteractionOutcome.Approved);
    }

    [Fact]
    public async Task Protected_call_policy_preserves_exact_preapproval_without_creating_grants()
    {
        var address = new Uri("https://approved.example/page");
        using var f = new InteractionFixture(
            RequestOrigin.ActivatedVoice,
            new UriConfiguration(["https://approved.example/*"]));
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));
        f.Store.Change(snapshot => snapshot with
        {
            Policy = snapshot.Policy with
            {
                IsProtectedCall = true,
                IgnoreReusableGrants = true,
            },
        });

        var presented = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));

        presented.Outcome.Should().Be(HostInteractionOutcome.Approved);
        presented.Reason.Should().Be("preapproved-address");
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task Redirect_or_hostile_raw_address_requires_a_fresh_destination_bound_proposal()
    {
        var original = new Uri("https://approved.example/start");
        var redirect = new Uri("https://redirect.example/final");
        using var f = new InteractionFixture(
            preapprovedUris: new UriConfiguration(["https://approved.example/*"]));
        var prior = f.Store.Snapshot.Proposal!.Binding;
        f.ChangeProposal(binding: WebBinding(prior, original));
        (await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, original, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Approved);

        var denied = await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, redirect, CancellationToken.None));
        denied.Outcome.Should().Be(HostInteractionOutcome.Denied);
        denied.Reason.Should().Be("web-destination-not-admitted");

        f.ChangeProposal(binding: WebBinding(prior, redirect), revision: new(2));
        (await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, redirect, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Presented);
    }

    [Fact]
    public async Task Corrupt_preapproval_state_fails_without_creating_authority()
    {
        var address = new Uri("https://example.com/page");
        using var f = new InteractionFixture(preapprovedUris: new UriConfiguration([], corrupt: true));
        f.ChangeProposal(binding: WebBinding(f.Store.Snapshot.Proposal!.Binding, address));

        var request = async () => await f.RunAsync(() =>
            f.Authorization.RequestWebPageAccessAsync(f.Request, address, CancellationToken.None));

        await request.Should().ThrowAsync<InvalidDataException>();
        f.Store.Snapshot.Questions.Should().BeEmpty();
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData("once", OperationGrantScope.Once)]
    [InlineData("session", OperationGrantScope.Session)]
    [InlineData("perpetual", OperationGrantScope.Perpetual)]
    public async Task Approval_binds_exact_host_operation_and_does_not_dispatch(string scope, OperationGrantScope expected)
    {
        using var f = new InteractionFixture(RequestOrigin.ActivatedVoice);
        var grant = await f.GrantAsync(scope);
        grant.Scope.Should().Be(expected);
        grant.ApprovedProposal.Should().Be(f.Store.Snapshot.Proposal);
        grant.ApprovedProposal.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
        grant.CreatorChannel.Should().Be(RequestOrigin.LocalUi);
        grant.CreatedAt.Should().Be(f.Time.Now);
        grant.UseCount.Should().Be(0);
        grant.LastUsedAt.Should().BeNull();
        grant.SessionGeneration.Value.Should().Be(1);
        grant.Status.Should().Be(OperationGrantStatus.Active);
        grant.RevocationReason.Should().BeNull();
        f.Store.Snapshot.Intent.State.Should().Be(HostTaskState.IntentRecorded);
        var consumed = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        consumed.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        consumed.Grant!.UseCount.Should().Be(1);
        consumed.Grant.LastUsedAt.Should().Be(f.Time.Now);
        consumed.Grant.Status.Should().Be(expected == OperationGrantScope.Once ? OperationGrantStatus.Consumed : OperationGrantStatus.Active);
    }

    [Fact]
    public async Task Concurrent_duplicate_approval_and_single_use_consumption_commit_once()
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        var approvals = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => Task.Run(async () =>
            await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None)))));
        approvals.Count(r => r.Outcome == HostInteractionOutcome.Approved).Should().Be(1);
        approvals.Count(r => r.Outcome == HostInteractionOutcome.Conflict).Should().Be(23);
        var grant = f.Store.Snapshot.Grants.Single();
        var uses = await Task.WhenAll(Enumerable.Range(0, 24).Select(_ => Task.Run(async () =>
            await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))));
        uses.Count(r => r.Outcome == HostInteractionOutcome.Consumed).Should().Be(1);
        uses.Count(r => r.Outcome == HostInteractionOutcome.Conflict).Should().Be(23);
        f.Store.Snapshot.Grants.Single().UseCount.Should().Be(1);
        f.Store.Commits.Count(c => c.Decision.Outcome == HostInteractionOutcome.Consumed).Should().Be(1);
    }

    [Fact]
    public async Task Expired_cancelled_closed_or_wrong_revision_approval_is_not_authority()
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        var key = presented.Question!.Key;
        var wrong = new HostQuestionKey(f.Request, key.QuestionId, new(2));
        (await f.RunAsync(() => f.Authorization.ApproveAsync(wrong, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        var duplicate = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        duplicate.Reason.Should().Be("duplicate-proposal");
        f.Time.Now = presented.Question.ExpiresAt;
        var expired = await f.RunAsync(() => f.Authorization.ApproveAsync(key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None));
        expired.Outcome.Should().Be(HostInteractionOutcome.Expired);
        (await f.RunAsync(() => f.Authorization.ApproveAsync(expired.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        f.Time.Now = f.Time.Now.AddMinutes(-1);
        f.ChangeProposal(revision: new(2));
        var next = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        var cancelled = await f.RunAsync(() => f.Questions.CancelAsync(next.Question!.Key, CancellationToken.None));
        (await f.RunAsync(() => f.Authorization.ApproveAsync(cancelled.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Theory]
    [InlineData(HostOperationEffect.Unknown)]
    [InlineData(HostOperationEffect.Prohibited)]
    public async Task Unknown_or_prohibited_effects_remain_denied_even_with_a_matching_grant(HostOperationEffect effect)
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        f.ChangeProposal(effect: effect);
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants[0].UseCount.Should().Be(0);
    }

    [Fact]
    public async Task Protected_call_voice_origin_cannot_be_laundered_by_ui_confirmation_or_grant()
    {
        using var f = new InteractionFixture(RequestOrigin.ActivatedVoice);
        f.ChangeProposal(effect: HostOperationEffect.VoiceOrCallSettings);
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = true } });
        var uiReply = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None));
        uiReply.Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = false } });
        var grant = await f.GrantAfterPresentationAsync(presented.Question!);
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = true } });
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Rebind(origin: RequestOrigin.LocalUi);
        var fresh = await f.GrantAsync();
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, fresh.Id, fresh.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Consumed);
    }

    [Theory]
    [InlineData("once", HostInteractionOutcome.Consumed)]
    [InlineData("session", HostInteractionOutcome.Consumed)]
    [InlineData("perpetual", HostInteractionOutcome.Consumed)]
    public async Task In_call_policy_preserves_current_exact_grant_authority(string scope, HostInteractionOutcome outcome)
    {
        using var f = new InteractionFixture(RequestOrigin.ActivatedVoice);
        var grant = await f.GrantAsync(scope, scope is "perpetual" ? RequestOrigin.LocalUi : RequestOrigin.ActivatedVoice);
        f.Store.Change(s => s with { Policy = s.Policy with { IsProtectedCall = true } });
        var result = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        result.Outcome.Should().Be(outcome);
        f.Store.Snapshot.Grants[0].Id.Should().Be(grant.Id);
        f.Store.Snapshot.Grants[0].UseCount.Should().Be(1);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    public async Task Done_delete_and_resume_generation_end_nonperpetual_authority(string scope)
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync(scope);
        f.Store.Change(s => s with { Session = s.Session with { IsActive = false } });
        var ended = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        ended.Outcome.Should().Be(HostInteractionOutcome.Revoked);
        ended.Grant!.RevocationReason.Should().Be("work-session-ended");
        f.Store.Change(s => s with { Session = s.Session with { IsActive = true, Generation = new(2) } });
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, ended.Grant.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
    }

    [Fact]
    public async Task Resume_before_use_does_not_restore_session_grants_or_pending_approvals()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("session");
        f.ChangeProposal(revision: new(2));
        var pending = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.Store.Change(s => s with { Session = s.Session with { Generation = new(2) } });
        (await f.RunAsync(() => f.Authorization.ApproveAsync(pending.Question!.Key, new(["session"]), RequestOrigin.LocalUi, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Revoked);
    }

    [Theory]
    [InlineData("once", false)]
    [InlineData("session", false)]
    [InlineData("perpetual", true)]
    public async Task Cross_session_scope_is_explicit_and_perpetual_survives_history_removal(string scope, bool allowed)
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync(scope);
        f.Rebind(newSession: true);
        f.Store.Change(s => s with { Questions = [] });
        f.Time.Now = f.Time.Now.AddYears(100);
        f.Rebind();
        var result = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        result.Outcome.Should().Be(allowed ? HostInteractionOutcome.Consumed : HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants.Should().ContainSingle();
        if (allowed)
        {
            var restartedService = new Kora.Application.Interaction.HostAuthorizationService(f.Store, f.Time);
            f.Rebind();
            var reused = await f.RunAsync(() => restartedService.ConsumeAsync(f.Request, grant.Id, result.Grant!.Revision, CancellationToken.None));
            reused.Outcome.Should().Be(HostInteractionOutcome.Consumed);
            reused.Grant!.CreatedAt.Should().Be(grant.CreatedAt);
        }
    }

    [Theory]
    [InlineData(0, HostInteractionOutcome.Revoked)]
    [InlineData(1, HostInteractionOutcome.Revoked)]
    [InlineData(2, HostInteractionOutcome.Revoked)]
    [InlineData(3, HostInteractionOutcome.Revoked)]
    [InlineData(4, HostInteractionOutcome.Denied)]
    [InlineData(5, HostInteractionOutcome.Denied)]
    [InlineData(6, HostInteractionOutcome.Denied)]
    [InlineData(7, HostInteractionOutcome.Denied)]
    [InlineData(8, HostInteractionOutcome.Denied)]
    public async Task Every_exact_binding_dimension_is_revalidated(int field, HostInteractionOutcome expected)
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        f.ChangeProposal(binding: InteractionFixture.Binding(field));
        var result = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        result.Outcome.Should().Be(expected);
        f.ChangeProposal(binding: InteractionFixture.Binding());
        var restored = f.Store.Snapshot.Grants[0];
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, restored.Revision, CancellationToken.None)))
            .Outcome.Should().Be(expected == HostInteractionOutcome.Revoked ? HostInteractionOutcome.Conflict : HostInteractionOutcome.Consumed);
    }

    [Fact]
    public async Task Proposal_revision_and_implementation_changes_invalidate_presented_review()
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.ChangeProposal(revision: new(2));
        var stale = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None));
        stale.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.ChangeProposal(binding: InteractionFixture.Binding(1));
        var changed = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["once"]), RequestOrigin.LocalUi, CancellationToken.None));
        changed.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants.Should().BeEmpty();
    }

    [Fact]
    public async Task Content_change_winning_approval_race_is_revalidated_inside_the_atomic_transition()
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.Store.BeforeTransition = () => f.ChangeProposal(binding: InteractionFixture.Binding(1));
        var changed = await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["perpetual"]), RequestOrigin.LocalUi, CancellationToken.None));
        changed.Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Snapshot.Questions[0].Status.Should().Be(QuestionStatus.Pending);
    }

    [Fact]
    public async Task Changed_known_effect_cannot_reuse_a_read_grant_for_a_write()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        f.ChangeProposal(effect: HostOperationEffect.BoundedWrite);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Snapshot.Grants[0].UseCount.Should().Be(0);
        f.ChangeProposal(revision: new(2));
        var fresh = await f.GrantAsync();
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, fresh.Id, fresh.Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Consumed);
    }

    [Fact]
    public async Task Observed_changes_revoke_every_affected_grant_permanently_without_evicting_records()
    {
        using var f = new InteractionFixture();
        var first = await f.GrantAsync("perpetual");
        f.ChangeProposal(revision: new(2));
        var second = await f.GrantAsync("session");
        await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, second.Id, second.Revision, CancellationToken.None));
        f.ChangeProposal(binding: InteractionFixture.Binding(0));
        var observed = await f.RunAsync(() => f.Authorization.ObserveContentAsync(f.Request, CancellationToken.None));
        observed.Outcome.Should().Be(HostInteractionOutcome.Revoked);
        f.Store.Snapshot.Grants.Should().HaveCount(2).And.OnlyContain(g => g.Status == OperationGrantStatus.Revoked);
        f.ChangeProposal(binding: InteractionFixture.Binding());
        await f.RunAsync(() => f.Authorization.ObserveContentAsync(f.Request, CancellationToken.None));
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, first.Id, f.Store.Snapshot.Grants[0].Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
        f.Store.Change(s => s with { Proposal = null });
        (await f.RunAsync(() => f.Authorization.ObserveContentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
    }

    [Fact]
    public async Task Explicit_remove_or_edit_is_revision_checked_and_never_widens_existing_authority()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        (await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, new(Guid.NewGuid()), new(1), CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, new(Guid.NewGuid()), new(1), CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, grant.Id, new(2), CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        var revoked = await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        revoked.Grant!.RevocationReason.Should().Be("explicit-remove-or-edit");
        (await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, grant.Id, revoked.Grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, revoked.Grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        f.ChangeProposal(revision: new(2));
        var fresh = await f.GrantAsync("perpetual");
        fresh.Id.Should().NotBe(grant.Id);
        f.Store.Snapshot.Grants.Should().HaveCount(2);
    }

    [Fact]
    public async Task Revoke_before_consume_and_policy_change_before_commit_are_serialized()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        f.Store.BeforeTransition = () => f.Store.Change(s => s with { Policy = s.Policy with { OtherMandatoryGatesSatisfied = false } });
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.BeforeTransition = null;
        f.Store.Change(s => s with { Policy = s.Policy with { OtherMandatoryGatesSatisfied = true } });
        var results = await Task.WhenAll(
            Task.Run(async () => await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))),
            Task.Run(async () => await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))));
        results.Count(r => r.Outcome == HostInteractionOutcome.Conflict).Should().Be(1);
        var current = f.Store.Snapshot.Grants[0];
        if (current.Status == OperationGrantStatus.Active)
        {
            await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, current.Id, current.Revision, CancellationToken.None));
        }
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, f.Store.Snapshot.Grants[0].Revision, CancellationToken.None)))
            .Outcome.Should().Be(HostInteractionOutcome.Conflict);
    }

    [Fact]
    public async Task Untrusted_answers_clarifications_and_missing_current_operation_do_not_authorize()
    {
        using var f = new InteractionFixture();
        var clarify = await f.QuestionAsync();
        (await f.RunAsync(() => f.Authorization.ApproveAsync(clarify.Key, new(["a"]), RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        foreach (var channel in new[] { RequestOrigin.HostSystem, (RequestOrigin)99 })
        {
            (await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["once"]), channel, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        }
        (await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["model-says-always"]), RequestOrigin.LocalUi, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        var grant = await f.GrantAfterPresentationAsync(presented.Question!);
        f.Store.Change(s => s with { Proposal = null });
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
    }

    [Fact]
    public async Task Expired_dispatch_locked_session_missing_gate_and_wrong_operation_owner_are_denied()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        f.Store.Change(s => s with { Policy = s.Policy with { IsUnlocked = false } });
        (await f.RunAsync(() => f.Authorization.RevokeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Change(s => s with { Policy = s.Policy with { IsUnlocked = true, OtherMandatoryGatesSatisfied = false } });
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Store.Change(s => s with { Policy = s.Policy with { OtherMandatoryGatesSatisfied = true } });
        f.Time.Now = f.Store.Snapshot.Proposal!.ExpiresAt;
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        f.Time.Now = f.Time.Now.AddMinutes(-1);
        var other = new HostRequest(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()));
        f.Store.Change(s => s with { Proposal = new(other, s.Proposal!.ProposalId, s.Proposal.Revision,
            s.Proposal.Binding, s.Proposal.Effect, s.Proposal.ExpiresAt) });
        (await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
        (await f.RunAsync(() => f.Authorization.ObserveContentAsync(f.Request, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
    }

    [Fact]
    public async Task Invalid_persisted_approval_schema_and_grant_scope_fail_explicitly()
    {
        using var f = new InteractionFixture();
        var presented = await f.RunAsync(() => f.Authorization.PresentAsync(f.Request, CancellationToken.None));
        f.Store.Change(s => s with { Questions = s.Questions.SetItem(0, s.Questions[0] with
        {
            Spec = new("Corrupt schema", QuestionKind.SingleChoice, [new("invented", "Invented")]),
        }) });
        var corrupt = async () => await f.RunAsync(() => f.Authorization.ApproveAsync(presented.Question!.Key, new(["invented"]), RequestOrigin.LocalUi, CancellationToken.None));
        await corrupt.Should().ThrowAsync<InvalidDataException>();
        f.Store.Snapshot.Grants.Should().BeEmpty();
        f.Store.Change(s => s with { Questions = [] });
        var grant = await f.GrantAsync();
        f.Store.Change(s => s with { Grants = s.Grants.SetItem(0, grant with { Scope = (OperationGrantScope)99 }) });
        var invalidScope = async () => await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        await invalidScope.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Session_reuse_requires_current_revision_but_allows_new_exact_tasks_within_same_active_session()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("session");
        f.Rebind();
        var used = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None));
        used.Outcome.Should().Be(HostInteractionOutcome.Consumed);
        (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Conflict);
        f.Rebind();
        var twice = await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, used.Grant!.Revision, CancellationToken.None));
        twice.Grant!.UseCount.Should().Be(2);
    }

    [Fact]
    public async Task Current_source_and_policy_revision_never_inherit_an_old_exact_grant()
    {
        using var f = new InteractionFixture();
        var grant = await f.GrantAsync("perpetual");
        var prior = grant.ApprovedProposal.Binding;
        foreach (var changed in new[]
        {
            new ExactOperationBinding("another-action", prior.SourcePartition, prior.SkillId, prior.DefinitionDigest,
                prior.DeclaredResourceDigest, prior.TrackedContentDigest, prior.ImplementationDigest, prior.InvocationDigest,
                prior.ResourceDigest, prior.IdentityDigest, prior.DestinationDigest, prior.TransformationDigest, prior.PolicyRevision),
            new ExactOperationBinding(prior.ActionId, "other-source", prior.SkillId, prior.DefinitionDigest,
                prior.DeclaredResourceDigest, prior.TrackedContentDigest, prior.ImplementationDigest, prior.InvocationDigest,
                prior.ResourceDigest, prior.IdentityDigest, prior.DestinationDigest, prior.TransformationDigest, prior.PolicyRevision),
            new ExactOperationBinding(prior.ActionId, prior.SourcePartition, "other-skill", prior.DefinitionDigest,
                prior.DeclaredResourceDigest, prior.TrackedContentDigest, prior.ImplementationDigest, prior.InvocationDigest,
                prior.ResourceDigest, prior.IdentityDigest, prior.DestinationDigest, prior.TransformationDigest, prior.PolicyRevision),
            new ExactOperationBinding(prior.ActionId, prior.SourcePartition, prior.SkillId, prior.DefinitionDigest,
                prior.DeclaredResourceDigest, prior.TrackedContentDigest, prior.ImplementationDigest, prior.InvocationDigest,
                prior.ResourceDigest, prior.IdentityDigest, prior.DestinationDigest, prior.TransformationDigest, new(2)),
        })
        {
            f.ChangeProposal(binding: changed);
            (await f.RunAsync(() => f.Authorization.ConsumeAsync(f.Request, grant.Id, grant.Revision, CancellationToken.None))).Outcome.Should().Be(HostInteractionOutcome.Denied);
            await f.RunAsync(() => f.Authorization.ObserveContentAsync(f.Request, CancellationToken.None));
            f.Store.Snapshot.Grants[0].Status.Should().Be(OperationGrantStatus.Active);
        }
    }

    private static ExactOperationBinding WebBinding(ExactOperationBinding binding, Uri address) =>
        new(
            WebPageAccessBinding.ActionId,
            binding.SourcePartition,
            binding.SkillId,
            binding.DefinitionDigest,
            binding.DeclaredResourceDigest,
            binding.TrackedContentDigest,
            binding.ImplementationDigest,
            binding.InvocationDigest,
            binding.ResourceDigest,
            binding.IdentityDigest,
            WebPageAccessBinding.DestinationDigest(address),
            binding.TransformationDigest,
            binding.PolicyRevision);

    private sealed class UriConfiguration(
        IEnumerable<string> patterns,
        bool corrupt = false) : IPreapprovedUriConfiguration
    {
        private readonly PreapprovedUriSettings settings = PreapprovedUriSettings.Create(patterns);

        public PreapprovedUriSettings GetSettings() =>
            corrupt ? throw new InvalidDataException("Corrupt preapproval state.") : settings;

        public PreapprovedUriSettings Add(string pattern, Kora.Core.Auditing.SecurityAuditInitiator initiator) =>
            throw new NotSupportedException();

        public PreapprovedUriSettings Remove(string pattern, Kora.Core.Auditing.SecurityAuditInitiator initiator) =>
            throw new NotSupportedException();

        public PreapprovedUriSettings Clear(Kora.Core.Auditing.SecurityAuditInitiator initiator) =>
            throw new NotSupportedException();

        public bool IsPreapproved(Uri uri) => GetSettings().IsPreapproved(uri);
    }
}
