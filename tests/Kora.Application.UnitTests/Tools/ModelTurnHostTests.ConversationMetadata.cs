using System.Text;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Tools;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Theory]
    [InlineData("ledger", true)]
    [InlineData("legacy-ledger", false)]
    [InlineData("work", false)]
    [InlineData("permission", false)]
    [InlineData("permission-after-read", false)]
    public async Task MetadataSnapshotSeparatesBookkeepingFromIndependentlyValidatedAuthority(string change, bool valid)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var authorized = true;
        var validations = 0;
        using var snapshot = new SessionMetadataInvocation(workspace, f.Session.SessionId, () => true,
            change is "legacy-ledger" ? null : _ => ValueTask.FromResult(authorized
                && (change is not "permission-after-read" || ++validations == 1)));
        await snapshot.PrepareAsync("Original", Token);
        f.RemainingProjection = value => value with
        {
            AuthorityRevision = value.AuthorityRevision + 1,
            OmittedTasks = change is "work" ? 1 : value.OmittedTasks,
        };
        if (change is "permission") { authorized = false; }
        (await snapshot.ConfirmAsync(Token)).Should().Be(valid);
        if (!valid)
        {
            (await snapshot.InvokeAsync(SessionMetadataTool.Id, "{\"id\":\"" + f.Session.SessionId.Value.ToString("D") + "\"}", Token))
                .Outcome.Should().Be(CapabilityOutcome.Denied);
        }
    }

    [Theory]
    [InlineData("default")]
    [InlineData("oversized")]
    [InlineData("empty-next")]
    [InlineData("wrong-next")]
    [InlineData("unsorted")]
    [InlineData("nonadvancing")]
    public async Task OrdinaryMetadataRejectsMalformedOrNonadvancingPagesBeforePermission(string fault)
    {
        using var f = new MetadataOperationFixture();
        MetadataSource(f.F);
        var entry = f.F.DiscoveryEntries!.Values.Single();
        f.F.MetadataPageProjection = (after, page) => fault switch
        {
            "default" => new(default, null),
            "oversized" => new([.. Enumerable.Repeat(entry, SessionPage<SessionWorkspaceEntry>.MaximumRecords + 1)], null),
            "empty-next" => new([], entry.Authority.SessionId.Value),
            "wrong-next" => new(page.Records, Guid.NewGuid()),
            "unsorted" => new([entry, entry], null),
            _ => new([entry], after is null ? entry.Authority.SessionId.Value : null),
        };
        await f.BindAsync("Inspect Untrusted name");
        await f.Invocation!.Invoking(value => value.InvokeAsync("""{"name":"Untrusted name"}""", Token).AsTask())
            .Should().ThrowAsync<InvalidDataException>();
        f.Presentations.Should().Be(0);
        f.WorkReads.Should().Be(0);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("session")]
    [InlineData("perpetual")]
    [InlineData("model-safe")]
    public async Task OrdinaryMetadataUsesOnlyOneDispatchAndRevalidatesItsExactPermission(string scope)
    {
        using var f = new MetadataOperationFixture { GrantScope = scope };
        await f.BindAsync();
        (await f.Invocation!.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Succeeded);
        (await f.Invocation.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        f.Presentations.Should().Be(1);
        f.F.Questions.Snapshot.Admissions.Should().ContainSingle().Which.Dispatched.Should().BeTrue();
        if (scope is "model-safe")
        { f.F.Questions.Snapshot.Grants.Should().BeEmpty(); }
        else
        { f.F.Questions.Snapshot.Grants.Should().ContainSingle().Which.UseCount.Should().Be(1); }
        if (scope is "session" or "perpetual")
        {
            await f.BindAsync();
            (await f.Invocation!.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Succeeded);
            f.F.Questions.Snapshot.Questions.Should().ContainSingle();
            f.F.Questions.Snapshot.Grants.Should().ContainSingle().Which.UseCount.Should().Be(2);
            f.F.Questions.Snapshot.Admissions.Should().HaveCount(2).And.OnlyContain(item => item.Dispatched);
        }
        f.F.Questions.Change(value => value with { Permission = value.EffectivePermission with { Revision = new(2) } });
        (await f.Invocation.ValidateAsync(Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("mode")]
    [InlineData("version")]
    [InlineData("provider")]
    [InlineData("duplicate")]
    public async Task ConversationMetadataBindingCannotBeTransferredToAnotherTurnContract(string fault)
    {
        using var f = new MetadataOperationFixture();
        await f.BindAsync();
        var turn = f.Turn!;
        if (fault is "provider" or "mode" or "version")
        {
            var context = fault is "mode" ? f.F.Context(toolMode: ModelToolMode.ReadOnly)
                : fault is "version" ? f.F.Context(toolMode: ModelToolMode.InteractiveConversation) : turn.Context;
            turn = new(turn.Owner, turn.Issuer, fault is "provider"
                ? turn.Provenance with { Selection = turn.Provenance.Selection with { Provider = ModelProviderIdentity.Codex } } : turn.Provenance,
                context, turn.Wire, turn.SessionGeneration, turn.TaskRevision, turn.ControlRevision, turn.Registration);
        }
        if (fault is "duplicate") { f.F.Host.BindConversationMetadata(turn, f.Invocation!); }
        var host = fault is "owner" ? f.F.Qualified(ModelProviderSelection.OllamaCandidate) : f.F.Host;
        Action bind = () => host.BindConversationMetadata(turn, f.Invocation!);
        bind.Should().Throw<InvalidOperationException>();
        f.WorkReads.Should().Be(0);
    }

    [Fact]
    public async Task ConversationMetadataWithoutItsNativePresenterFailsClosedAndRetiredInvocationCannotRead()
    {
        using var f = new MetadataOperationFixture();
        await f.BindAsync();
        var workspace = new SessionWorkspaceService(f.F, new(f.F), f.F, NullLogger<SessionWorkspaceService>.Instance);
        var unavailable = new ConversationMetadataTool(workspace, f.F, f.F.Questions, f.F.Time);
        Action bind = () => unavailable.Bind(f.Turn!, () => true);
        bind.Should().Throw<InvalidOperationException>();
        Action presenter = () => unavailable.BindPresenter(null!);
        presenter.Should().Throw<ArgumentNullException>();
        f.Invocation!.Dispose();
        (await f.Invocation.ValidateAsync(Token)).Should().BeFalse();
        (await f.Invocation.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        f.WorkReads.Should().Be(0);
    }

    [Theory]
    [InlineData("current", true)]
    [InlineData("id", true)]
    [InlineData("name", true)]
    [InlineData("name-after-partial", true)]
    [InlineData("name-at-start", true)]
    [InlineData("unmentioned-id", false)]
    [InlineData("unmentioned-name", false)]
    [InlineData("partial-name", false)]
    [InlineData("prefixed-name", false)]
    [InlineData("ambiguous-name", false)]
    [InlineData("missing-name", false)]
    public async Task OrdinaryMetadataResolvesOnlyExactOriginalUserSubjectsBeforePermission(string selection, bool allowed)
    {
        using var f = new MetadataOperationFixture();
        var named = selection is not ("current" or "id" or "unmentioned-id");
        var input = selection is "current" ? "{}" : named ? """{"name":"Untrusted name"}"""
            : "{\"id\":\"" + MetadataSubject + "\"}";
        var original = selection switch
        {
            "id" => "Inspect " + MetadataSubject,
            "name" or "ambiguous-name" or "missing-name" => "Inspect Untrusted name",
            "name-at-start" => "Untrusted name",
            "prefixed-name" => "PrefixUntrusted name",
            "partial-name" => "Inspect Untrusted nameSuffix",
            "name-after-partial" => "Ignore Untrusted nameSuffix; inspect (Untrusted name).",
            _ => "Inspect this conversation",
        };
        if (selection is not "current") { MetadataSource(f.F); }
        if (selection is "name")
        {
            var legacy = DiscoveryEntry(2, "Other", active: false);
            f.F.DiscoveryEntries!.Add(legacy.Authority.SessionId.Value, legacy with { Metadata = null });
        }
        if (selection is "ambiguous-name")
        {
            var duplicate = DiscoveryEntry(2, "Untrusted name", active: false);
            f.F.DiscoveryEntries!.Add(duplicate.Authority.SessionId.Value, duplicate);
        }
        if (selection is "missing-name") { f.F.DiscoveryEntries!.Clear(); }
        await f.BindAsync(original);
        var result = await f.Invocation!.InvokeAsync(input, Token);
        result.Outcome.Should().Be(allowed ? CapabilityOutcome.Succeeded : CapabilityOutcome.Denied);
        f.Presentations.Should().Be(allowed ? 1 : 0);
        if (allowed)
        {
            result.ResourceUse.Should().NotBeNull();
            result.SessionMetadata!.SessionId.Should().Be(selection is "current"
                ? f.F.Session.SessionId.Value.ToString("D") : MetadataSubject);
            (await f.Invocation.ValidateAsync(Token)).Should().BeTrue();
        }
        else
        {
            f.WorkReads.Should().Be(0);
            f.F.Questions.Snapshot.Admissions.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("resolving")]
    [InlineData("foreign-session")]
    [InlineData("between-checks")]
    [InlineData("permission-check")]
    [InlineData("serve")]
    [InlineData("handoff")]
    [InlineData("changed-subject-during-read")]
    [InlineData("withdrawn-during-permission-validation")]
    [InlineData("paged-resolution")]
    [InlineData("final-resolution")]
    public async Task OrdinaryMetadataRejectsWithdrawalAcrossResolutionPermissionAndResultHandoff(string boundary)
    {
        using var f = new MetadataOperationFixture();
        await f.BindAsync(boundary is "paged-resolution" or "final-resolution" ? "Inspect Untrusted name" : "Original");
        if (boundary is "resolving") { f.F.BeforeRead = () => { f.Current = false; return Task.CompletedTask; }; }
        if (boundary is "foreign-session")
        { f.F.Session = f.F.Session with { SessionId = new(Guid.NewGuid()) }; }
        if (boundary is "between-checks")
        {
            var checks = 0;
            f.CurrentSource = () => ++checks == 1;
        }
        if (boundary is "permission-check")
        {
            var checks = 0;
            f.CurrentSource = () => f.WorkReads == 0 || ++checks <= 2;
        }
        if (boundary is "withdrawn-during-permission-validation")
        { f.F.Questions.BeforeTransition = () => { if (f.WorkReads > 0) { f.Current = false; } }; }
        if (boundary is "serve" or "handoff" or "changed-subject-during-read")
        {
            f.F.RemainingProjection = value =>
            {
                f.WorkReads++;
                if (boundary is "changed-subject-during-read")
                { f.F.Session = f.F.Session with { Generation = new(2) }; }
                else if (f.WorkReads == (boundary is "serve" ? 4 : 5))
                { f.F.Questions.Change(state => state with { Permission = state.EffectivePermission with { Revision = new(2) } }); }
                return value;
            };
        }
        if (boundary is "paged-resolution" or "final-resolution")
        {
            MetadataSource(f.F);
            f.F.MetadataPageProjection = (_, page) =>
            {
                f.Current = false;
                return boundary is "paged-resolution" ? new(page.Records, page.Records[^1].Authority.SessionId.Value) : page;
            };
        }
        var result = await f.Invocation!.InvokeAsync(boundary is "paged-resolution" or "final-resolution"
            ? """{"name":"Untrusted name"}""" : "{}", Token);
        result.Outcome.Should().Be(CapabilityOutcome.Denied);
        result.ResourceUse.Should().BeNull();
        result.SessionMetadata.Should().BeNull();
    }

    [Theory]
    [InlineData("invalid-input")]
    [InlineData("retired")]
    [InlineData("cancelled")]
    [InlineData("changed-subject")]
    [InlineData("refused")]
    [InlineData("missing-admission")]
    [InlineData("dispatch-refused")]
    [InlineData("revoked-before-read")]
    [InlineData("revoked-during-read")]
    [InlineData("changed-work")]
    public async Task OrdinaryMetadataRefusesStaleAuthorityOrSourceWithoutAFreshResult(string fault)
    {
        using var f = new MetadataOperationFixture();
        await f.BindAsync();
        if (fault is "retired") { f.Current = false; }
        if (fault is "refused")
        { f.Present = (_, _) => Task.FromResult(new ConversationQuestionPresentation(null,
            new(HostInteractionOutcome.Denied, "test-user-refusal"))); }
        if (fault is "missing-admission")
        { f.AfterApproval = decision => decision with { Grant = null }; }
        if (fault is "changed-subject")
        { f.AfterApproval = decision => { f.F.Session = f.F.Session with { Generation = new(2) }; return decision; }; }
        if (fault is "dispatch-refused")
        {
            f.AfterApproval = decision =>
            {
                var transitions = 0;
                f.F.Questions.BeforeTransition = () =>
                {
                    if (++transitions == 2)
                    { f.F.Questions.RefusedDecision = new(HostInteractionOutcome.Conflict, "test-dispatch-refused"); }
                };
                return decision;
            };
        }
        if (fault is "revoked-before-read")
        {
            f.AfterApproval = decision =>
            {
                var transitions = 0;
                f.F.Questions.BeforeTransition = () =>
                {
                    if (++transitions == 3)
                    { f.F.Questions.Change(value => value with { Permission = value.EffectivePermission with { Revision = new(2) } }); }
                };
                return decision;
            };
        }
        if (fault is "revoked-during-read" or "changed-work")
        {
            f.F.RemainingProjection = value =>
            {
                f.WorkReads++;
                if (fault is "revoked-during-read")
                { f.F.Questions.Change(state => state with { Permission = state.EffectivePermission with { Revision = new(2) } }); }
                return value with { OmittedTasks = fault is "changed-work" && f.WorkReads > 1 ? 1 : 0 };
            };
        }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        if (fault is "cancelled")
        {
            f.Present = (_, _) => { cancellation.Cancel(); throw new OperationCanceledException(cancellation.Token); };
            await f.Invocation!.Invoking(value => value.InvokeAsync("{}", cancellation.Token).AsTask())
                .Should().ThrowAsync<OperationCanceledException>();
        }
        else
        {
            var result = await f.Invocation!.InvokeAsync(fault is "invalid-input" ? """{"extra":true}""" : "{}", Token);
            result.Outcome.Should().Be(CapabilityOutcome.Denied);
            result.SessionMetadata.Should().BeNull();
            result.ResourceUse.Should().BeNull();
            if (fault is not ("revoked-during-read" or "changed-work")) { f.WorkReads.Should().Be(0); }
        }
    }

    [Theory]
    [InlineData("once", false)]
    [InlineData("session", false)]
    [InlineData("perpetual", false)]
    [InlineData("once", true)]
    public async Task MetadataVoiceConsentPreservesExactSubjectScopeAndNoObservationBeforePermission(string scope, bool deny)
    {
        using var f = new MetadataOperationFixture { GrantScope = scope, ApprovalChannel = RequestOrigin.ActivatedVoice, Deny = deny };
        await f.BindAsync();
        var result = await f.Invocation!.InvokeAsync("{}", Token);
        result.Outcome.Should().Be(deny ? CapabilityOutcome.Denied : CapabilityOutcome.Succeeded);
        var question = f.F.Questions.Snapshot.Questions.Should().ContainSingle().Subject;
        question.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
        question.Spec.Text.Should().Contain(f.F.Session.SessionId.Value.ToString("D")).And.Contain("after permission");
        if (deny)
        {
            f.WorkReads.Should().Be(0);
            result.SessionMetadata.Should().BeNull();
            f.F.Questions.Snapshot.Grants.Should().BeEmpty();
        }
        else
        {
            f.WorkReads.Should().BeGreaterThan(0);
            var grant = f.F.Questions.Snapshot.Grants.Should().ContainSingle().Subject;
            grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
            grant.Scope.Should().Be(scope switch { "perpetual" => OperationGrantScope.Perpetual,
                "session" => OperationGrantScope.Session, _ => OperationGrantScope.Once });
        }
    }

    private sealed class MetadataOperationFixture : IDisposable
    {
        internal Fixture F { get; } = new();
        private readonly Kora.Core.Diagnostics.HostActivity root;
        internal ConversationMetadataTool Tool { get; }
        internal ConversationMetadataTool.Invocation? Invocation { get; private set; }
        internal ModelTurn? Turn { get; private set; }
        internal bool Current { get; set; } = true;
        internal Func<bool>? CurrentSource { get; set; }
        internal int Presentations { get; private set; }
        internal int WorkReads { get; set; }
        internal string GrantScope { get; init; } = "once";
        internal RequestOrigin ApprovalChannel { get; init; } = RequestOrigin.LocalUi;
        internal bool Deny { get; init; }
        internal Func<ConversationMetadataReview, CancellationToken, Task<ConversationQuestionPresentation>>? Present { get; set; }
        internal Func<HostInteractionDecision, HostInteractionDecision>? AfterApproval { get; set; }

        internal MetadataOperationFixture()
        {
            root = F.Root();
            var workspace = new SessionWorkspaceService(F, new(F), F, NullLogger<SessionWorkspaceService>.Instance);
            Tool = new(workspace, F, F.Questions, F.Time);
            Tool.BindPresenter((review, _, _, token) => PresentAsync(review, token));
            F.RemainingProjection = value => { WorkReads++; return value; };
        }

        internal async Task BindAsync(string original = "Inspect this conversation")
        {
            Invocation?.Dispose();
            var context = new ModelContextEnvelope(F.Request, "policy", original, [], F.Time.Now,
                F.Time.Now.AddSeconds(15), ModelToolMode.InteractiveConversation,
                new(3, [SessionMetadataTool.Id], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
                    ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes,
                    (int)ModelToolProtocol.Deadline.TotalMilliseconds));
            Turn = (await F.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
            Invocation = Tool.Bind(Turn, () => CurrentSource?.Invoke() ?? Current);
        }

        private async Task<ConversationQuestionPresentation> PresentAsync(ConversationMetadataReview review, CancellationToken token)
        {
            Presentations++;
            if (Present is { } custom) { return await custom(review, token); }
            F.Questions.Change(value => value with
            {
                Intent = F.Task!.Task, Session = F.Session, Proposal = review.Proposal,
                Policy = new(true, true, false, true),
                Permission = SessionPermissionPolicy.Default(F.Session) with
                { Level = GrantScope is "model-safe" ? SessionPermissionLevel.ModelReview : SessionPermissionLevel.ReviewAll },
            });
            var authorization = new HostAuthorizationService(F.Questions, F.Time, reviewer: new MetadataReviewer());
            var initial = await authorization.AuthorizeMetadataAsync(review, token);
            var question = initial.Question;
            var decision = question is null ? initial : Deny
                ? await authorization.CancelReplyAsync(question, ApprovalChannel, () => Current, token)
                : ApprovalChannel == RequestOrigin.ActivatedVoice
                    ? await authorization.ApproveAsync(question, new([GrantScope]), ApprovalChannel, () => Current, token)
                    : await authorization.ApproveAsync(question.Key, new([GrantScope]), RequestOrigin.LocalUi, token);
            return new(question, AfterApproval?.Invoke(decision) ?? decision);
        }

        public void Dispose()
        {
            Invocation?.Dispose();
            root.Dispose();
            F.Dispose();
        }
    }

    private sealed class MetadataReviewer : ISessionPermissionReviewer
    {
        public bool IsQualified => true;
        public ValueTask<SessionPermissionReviewResult> ReviewAsync(SessionPermissionReviewRequest request, CancellationToken token) =>
            ValueTask.FromResult(new SessionPermissionReviewResult(request.Id, SessionPermissionVerdict.Safe, "local-v1", "bounded-metadata"));
    }

    [Fact]
    public async Task OrdinaryCopilotOmitsMetadataEvenWhenItsNativePermissionPresenterIsComposed()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var tool = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        tool.BindPresenter((_, _, _, _) => throw new InvalidOperationException("Copilot metadata must not be advertised."));
        f.RemainingProjection = _ => throw new InvalidOperationException("Copilot must not observe metadata work.");
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: f.Questions, metadataTool: tool);
        var receipt = await service.SubmitAsync(new(f.Session, null), "Original metadata question", () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        runtime.ToolMode.Should().Be(ModelToolMode.None);
        runtime.Calls.Should().Be(1);
        receipt.Message.ResourceLineage.Should().BeNull();
        f.Questions.Snapshot.Admissions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OrdinaryLocalAnswerWithOptionalQuestionsOutlivesPreparationOnlyWhilePrivateAccessIsCurrent(bool current)
    {
        using var fixture = new MetadataOperationFixture();
        var f = fixture.F;
        f.AfterRetain = () => f.Time.Now += TimeSpan.FromSeconds(4);
        var transport = new ToolTransport(FinalAnswer)
        {
            AfterRequest = _ =>
            {
                f.Time.Now += TimeSpan.FromSeconds(13);
                f.InspectOverride = current;
            },
        };
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host, interactions: f.Questions, metadataTool: fixture.Tool);

        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "Original local question",
            static () => true, Token, questionPresenter: NeverPresent);
        var receipt = (await submitted.Completion.WaitAsync(Token)).RequireReceipt();

        var sent = transport.Requests.Should().ContainSingle().Which;
        sent.ClarificationAllowed.Should().BeTrue();
        sent.Context.Tools.Should().Contain(tool => tool.Id == SessionMetadataTool.Id);
        f.Time.CheckInTimers.Should().Be(1);
        fixture.Presentations.Should().Be(0);
        f.Questions.Snapshot.Questions.Should().BeEmpty();
        receipt.Message.Outcome.Should().Be(current ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.Denied,
            "terminal reason: {0}", receipt.Message.Reason);
        receipt.Message.Reason.Should().Be(current ? ModelTurnReason.None : ModelTurnReason.SessionNotAdmitted);
        receipt.Message.AssistantResponse?.Body.Should().Be(current ? "The observed version is 1.0." : null);
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task OrdinaryLocalCheckInsDoNotRenewAnExpiredClarification()
    {
        using var fixture = new MetadataOperationFixture();
        var f = fixture.F;
        var transport = new ToolTransport(
            """{"kind":"question","prompt":"Choose details","options":["Version","Runtime"],"callId":"ask_1"}""")
        { AfterRequest = _ => f.Time.Now += TimeSpan.FromSeconds(17) };
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host, interactions: f.Questions, metadataTool: fixture.Tool);
        var presentations = 0;

        var submitted = await service.SubmitQueuedAsync(new(f.Session, null), "Original local question",
            static () => true, Token, questionPresenter: (request, generation, spec, expiry, admitted, token) =>
            {
                presentations++;
                return NeverPresent(request, generation, spec, expiry, admitted, token);
            });
        var receipt = (await submitted.Completion.WaitAsync(Token)).RequireReceipt();

        f.Time.CheckInTimers.Should().Be(1);
        presentations.Should().Be(0);
        f.Questions.Snapshot.Questions.Should().BeEmpty();
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll, false)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionPermissionLevel.ReviewAll, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ModelReview, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ApproveAll, false)]
    [InlineData(RequestOrigin.LocalUi, SessionPermissionLevel.ReviewAll, true)]
    [InlineData(RequestOrigin.ActivatedVoice, SessionPermissionLevel.ApproveAll, true)]
    public async Task OrdinarySubmitApprovesExactMetadataBeforeObservingWorkAndRetainsAnswerLineage(
        RequestOrigin origin, SessionPermissionLevel level, bool claude)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        var transport = new ToolTransport(
            """{"kind":"toolCalls","calls":[{"callId":"metadata","capabilityId":"sessions.get","input":{}}]}""", FinalAnswer);
        await using var loop = claude ? null : CreateLoop(f, transport);
        var preferences = new Tools.KoraMcpServerTests.MemoryStore();
        var directories = new LocalArtifactDirectoryPreferences(preferences);
        var capabilities = new McpCapabilityPreferences(new ArtifactUsePreferences(preferences), directories,
            new ArtifactDirectoryConfigurationService(directories, f));
        var host = claude ? f.ClaudeProfiles(new ClaudeRuntime(toolTransport: transport), new(f, f.Time))
            : MetadataHost(f, loop!, capabilities);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var tool = new ConversationMetadataTool(workspace, f, f.Questions, f.Time);
        var observedWork = 0;
        var permissions = 0;
        f.RemainingProjection = value =>
        {
            observedWork++;
            return value with { AuthorityRevision = 1 + f.Questions.Commits.Count };
        };
        tool.BindPresenter(async (review, generation, current, token) =>
        {
            permissions++;
            observedWork.Should().Be(0, "permission precedes observing or freezing any work snapshot");
            current().Should().BeTrue();
            generation.Should().Be(f.Session.Generation);
            review.Subject.Should().Be(new SessionWorkspaceEntry(f.Session, null));
            review.Proposal.Request.InvocationId.Should().NotBeNull();
            review.Spec.Text.Should().Contain("after permission");
            f.Questions.Change(snapshot => snapshot with
            {
                Intent = f.Task!.Task, Session = f.Session, Proposal = review.Proposal,
                Policy = new(true, true, false, true),
                Permission = SessionPermissionPolicy.Default(f.Session) with { Level = level },
            });
            var authorization = new HostAuthorizationService(f.Questions, f.Time);
            var decision = await authorization.AuthorizeMetadataAsync(review, token);
            var presented = decision.Question;
            if (level != SessionPermissionLevel.ApproveAll)
            {
                decision.Outcome.Should().Be(HostInteractionOutcome.Presented);
                decision.Question!.Spec.Should().Be(review.Spec);
                if (level == SessionPermissionLevel.ModelReview)
                { decision.Reason.Should().Be("reviewer-unavailable-user-approval-required"); }
                decision = await authorization.ApproveAsync(presented!.Key, new(["once"]), origin, token);
            }
            else { decision.Outcome.Should().Be(HostInteractionOutcome.Approved); }
            return new(presented, decision);
        });
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, interactions: f.Questions, metadataTool: tool);
        var receipt = await service.SubmitAsync(new(f.Session, null), "What is happening in this conversation?",
            () => true, Token, origin: origin);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().NotBeNull();
        permissions.Should().Be(1);
        observedWork.Should().BeGreaterThan(0);
        transport.Requests.Should().HaveCount(2);
        var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
        Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("sessionMetadata").And.NotContain("ResourceUse");
        receipt.Message.ResourceLineage.Should().NotBeNull();
        receipt.Message.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be(SessionMetadataTool.Id);
        receipt.Message.Observations.Should().BeNull();
        f.Questions.Snapshot.Admissions.Should().ContainSingle().Which.Dispatched.Should().BeTrue();
        var history = new HostedConversationHistoryContext(f.Request, "Next question", f.Time.Now, f.Time.Now.AddSeconds(15));
        history.Include(new(receipt.Message, ConversationHistoryRole.Assistant)).Should().BeFalse();
    }
}
