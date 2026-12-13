using System.Text;
using System.Text.Json;
using System.Collections.Immutable;
using System.Security.Cryptography;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Mcp;
using Kora.Application.Interaction;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Authorization;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Kora.Core.Tools;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

using McpTool = Kora.Core.Mcp.ConversationMcpTool;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private static string ConversationMcpCall(string kind, string identity, string arguments) =>
        JsonSerializer.Serialize(new
        {
            kind = "toolCalls", calls = new[] { new { callId = "mcp", capabilityId = McpTool.Id,
                input = new { kind, identity, arguments } } }
        });

    [Theory]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false)]
    [InlineData("resource", SessionPermissionLevel.ReviewAll, false)]
    [InlineData("template", SessionPermissionLevel.ModelReview, false)]
    [InlineData("prompt", SessionPermissionLevel.ApproveAll, false)]
    [InlineData("tool", SessionPermissionLevel.ApproveAll, true)]
    [InlineData("prompt", SessionPermissionLevel.ReviewAll, true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "session")]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "perpetual")]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "once", true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, true, "perpetual", true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "once", true, true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, true, "once", true, true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "once", false, false, true)]
    [InlineData("resource", SessionPermissionLevel.ReviewAll, false, "once", false, false, true)]
    [InlineData("template", SessionPermissionLevel.ModelReview, false, "once", false, false, true)]
    [InlineData("prompt", SessionPermissionLevel.ApproveAll, false, "once", false, false, true)]
    [InlineData("tool", SessionPermissionLevel.ApproveAll, false, "once", true, false, true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "perpetual", true, false, true)]
    [InlineData("tool", SessionPermissionLevel.ReviewAll, false, "once", true, true, true)]
    public async Task OrdinarySubmitApprovesExactFreshMcpBeforeServerCallsAndRetainsOnlyDerivedAnswer(
        string kind, SessionPermissionLevel level, bool claude, string scope = "once", bool spoken = false,
        bool denyContinuation = false, bool copilot = false)
    {
        using var f = new Fixture(claude || copilot && spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        if (kind is "resource") { f.Metadata = new(f.Session.SessionId, new(1), new("Exact MCP conversation")); }
        using var root = f.Root();
        using var source = new McpSource();
        var identity = kind switch { "tool" => "search", "resource" => "data://item",
            "template" => "data://item/{value}", _ => "review" };
        var arguments = kind is "tool" ? """{"query":"reference"}"""
            : kind is "resource" ? "{}" : """{"value":"reference"}""";
        var transport = new FreshMcpTransport(ConversationMcpCall(kind, identity, arguments));
        var copilotTransport = new CopilotToolTransport("mcp")
        { Replies = [ConversationMcpCall(kind, identity, arguments),
            """{"kind":"answer","answer":"The observed MCP reference is available."}"""] };
        var requests = copilot ? copilotTransport.Requests : transport.Requests;
        var copilotRuntime = new RoutingCopilotRuntime(copilotTransport);
        var permissions = new AutomaticPermissionStore(SessionPermissionPolicy.Default(f.Session) with { Level = level });
        await using var loop = claude || copilot ? null : CreateLoop(f, transport);
        var preferences = new Tools.KoraMcpServerTests.MemoryStore();
        var directories = new LocalArtifactDirectoryPreferences(preferences);
        var capabilities = new McpCapabilityPreferences(new ArtifactUsePreferences(preferences), directories,
            new ArtifactDirectoryConfigurationService(directories, f));
        var host = copilot ? f.CopilotProfiles(copilotRuntime, new(f, f.Time, permissions))
            : claude ? f.ClaudeProfiles(new ClaudeRuntime(toolTransport: transport), new(f, f.Time))
            : MetadataHost(f, loop!, capabilities);
        var broker = new CapabilityBroker(source.Account)
        {
            ReplyResult = (method, _) => method is "tools/call"
                ? """{"content":[{"type":"text","text":"observed reference"}],"structuredContent":{"value":42}}""" : null
        };
        var approvals = new McpApprovals(f) { Level = level, Choice = scope,
            ApprovalChannel = spoken ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi,
            ContinuationDeclineChannel = denyContinuation ? RequestOrigin.ActivatedVoice : null };
        using var policy = await source.Policy();
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((review, _, _, _) =>
        {
            broker.Methods.Count(method => method is "tools/call" or "resources/read" or "prompts/get")
                .Should().Be((requests.Count - 1) / 2);
            review.Operation.Identity.Should().Be(identity);
            review.Operation.Arguments.Should().Be(arguments);
            review.ToString().Should().Be(nameof(ConversationMcpReview));
            review.Execution.Selection.Provider.Should().Be(copilot ? ModelProviderIdentity.Copilot
                : claude ? ModelProviderIdentity.Claude : ModelProviderIdentity.Ollama);
            var selection = new ConversationMcpSourceSelection(source.ServerId, source.Account, () => true);
            selection.ToString().Should().Be(nameof(ConversationMcpSourceSelection));
            return Task.FromResult<ConversationMcpSourceSelection?>(selection);
        }, async (proposal, generation, review, current, token) =>
        {
            if (review.Stage is McpReviewStage.Connection or McpReviewStage.Invocation)
            {
                broker.Methods.Count(method => method is "tools/call" or "resources/read" or "prompts/get")
                    .Should().Be((requests.Count - 1) / 2);
            }
            review.Conversation.Should().NotBeNull();
            review.NativeText.Should().Contain("original Settings-selected");
            (review with { Conversation = review.Conversation! with
                { Execution = review.Conversation.Execution with
                    { Selection = review.Conversation.Execution.Selection with { Provider = ModelProviderIdentity.Codex } } } })
                .IsBoundTo(proposal).Should().BeFalse();
            (review with { Conversation = review.Conversation! with
                { Execution = review.Conversation.Execution with { Request = HostRequest.Create(RequestOrigin.LocalUi) } } })
                .IsBoundTo(proposal).Should().BeFalse();
            var legacyDigest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { invocation = proposal.Request, stage = review.Stage, arguments = review.Arguments })));
            var binding = proposal.Binding;
            var legacyBinding = new ExactOperationBinding(binding.ActionId, binding.SourcePartition, binding.SkillId,
                binding.DefinitionDigest, binding.DeclaredResourceDigest, binding.TrackedContentDigest, binding.ImplementationDigest,
                legacyDigest, binding.ResourceDigest, binding.IdentityDigest, binding.DestinationDigest,
                binding.TransformationDigest, binding.PolicyRevision, binding.Target);
            review.IsBoundTo(new(proposal.Request, proposal.ProposalId, proposal.Revision,
                legacyBinding, proposal.Effect, proposal.ExpiresAt)).Should().BeFalse();
            var installed = new McpReview(McpReviewStage.Connection,
                new McpConnectionIdentity(new McpStdioEndpoint(@"C:\Installed\server.exe", [], @"C:\Workspace",
                    new Dictionary<string, string>(StringComparer.Ordinal))), "Explicit local stdio profile", null, null, null)
                { Conversation = review.Conversation };
            installed.NativeText.Should().Contain("not contained").And.Contain("original Settings-selected");
            var presented = await approvals.Present(proposal, generation, review, current, token);
            if (spoken && presented.Presented is { } question && (review.IsSpokenToolCall || review.IsSpokenResultContinuation))
            {
                var readback = review.IsSpokenResultContinuation
                    ? SpokenApprovalReadback.ForResultContinuation(question, review)!
                    : SpokenApprovalReadback.ForMcpToolCall(question, review)!;
                readback.Text.Should().Contain("Result-use provider: " + review.Conversation!.Execution.Selection.Provider)
                    .And.Contain("Server: reference").And.Contain("Tool: search").And.NotContain(review.Arguments!);
                if (review.Continuation is { } continuation)
                {
                    readback.Text.Should().NotContain(continuation.Result.Text).And.NotContain(continuation.Result.StructuredJson!)
                        .And.Contain("Result size:").And.Contain("Structured data:")
                        .And.Contain("Once only. The complete result is shown on screen and will not be spoken.");
                    review.NativeText.Should().Contain(continuation.Result.Text).And.Contain(continuation.Result.StructuredJson!);
                }
            }
            return presented;
        });
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool,
            copilotToolAdmission: copilot
                ? new CopilotConversationAdmission((_, _) => Profile(Kora.Core.Providers.ProviderService.Copilot)) : null);

        var uses = scope is "once" ? 1 : 2;
        ConversationSubmissionReceipt? receipt = null;
        for (var index = 0; index < uses; index++)
        {
            receipt = await service.SubmitAsync(new(f.Session, f.Metadata), "Use the exact MCP reference for my original task.",
                () => true, Token, origin: f.Request.Origin);
            receipt.Message.Outcome.Should().Be(denyContinuation ? ModelTurnOutcome.Denied : ModelTurnOutcome.Succeeded);
        }

        if (denyContinuation)
        {
            receipt!.Message.AssistantResponse.Should().BeNull();
            receipt.Message.ResourceLineage.Should().BeNull();
            requests.Should().ContainSingle();
            broker.Methods.Count(method => method is "tools/call").Should().Be(1, "declining result use cannot roll back the completed read");
            approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Questions)
                .Should().Contain(question => question.Spec.SourceId == "mcp-selected-provider-result-continuation"
                    && question.Status == Kora.Core.Interaction.QuestionStatus.Cancelled
                    && question.AnswerChannel == RequestOrigin.ActivatedVoice);
            broker.Disposed.Should().BeTrue();
            return;
        }
        receipt!.Message.AssistantResponse!.Body.Should().Be("The observed MCP reference is available.");
        receipt.Message.Observations.Should().BeNull();
        receipt.Message.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be(McpTool.Id);
        requests.Should().HaveCount(uses * 2);
        Encoding.UTF8.GetString(requests[1].Messages.OfType<ModelToolResultMessage>().Single().Result.AsSpan())
            .Should().Contain("observed reference").And.NotContain("ResourceUse");
        approvals.Stages.Should().Equal(Enumerable.Range(0, uses).SelectMany(_ =>
            new[] { McpReviewStage.Connection, McpReviewStage.ToolSelection, McpReviewStage.Invocation, McpReviewStage.ResultContinuation }));
        approvals.Questions.Should().Be(level == SessionPermissionLevel.ApproveAll ? 0 : uses + 3);
        if (uses == 2)
        {
            approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Grants).GroupBy(grant => grant.Id)
                .Select(group => group.MaxBy(grant => grant.Revision.Value)!)
                .Count(grant => grant.UseCount == 2).Should().Be(3);
        }
        if (level == SessionPermissionLevel.ApproveAll)
        {
            approvals.AutomaticAudits.Should().NotBeEmpty().And.OnlyContain(audit => !audit.GrantsEvaluated);
            approvals.AutomaticAudits.Should().Contain(audit => audit.PromptCategory == "mcp-result-continuation");
        }
        broker.Disposed.Should().BeTrue();
        if (spoken && level != SessionPermissionLevel.ApproveAll)
        {
            var expectedScope = scope is "perpetual" ? OperationGrantScope.Perpetual : OperationGrantScope.Once;
            approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Grants)
                .Should().Contain(grant => grant.CreatorChannel == RequestOrigin.ActivatedVoice
                    && grant.Scope == expectedScope);
            approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Questions)
                .Where(question => string.Equals(question.Spec.SourceId, "mcp-selected-provider-result-continuation", StringComparison.Ordinal))
                .Should().NotBeEmpty().And.OnlyContain(question => question.AnswerChannel == RequestOrigin.ActivatedVoice);
        }
        var history = new HostedConversationHistoryContext(f.Request, "Next request", f.Time.Now, f.Time.Now.AddSeconds(15));
        history.Include(new(receipt.Message, ConversationHistoryRole.Assistant)).Should().BeFalse();
        if (copilot)
        {
            var input = 0;
            foreach (var request in requests)
            {
                if (request.Round == 1) { input = 0; }
                request.Context.Constraints!.Version.Should().Be(3);
                request.Provenance.Request.Origin.Should().Be(f.Request.Origin);
                request.Budget.InputUtf8Bytes.Should().Be(ModelToolProtocol.CopilotConversationInputUtf8Bytes - input);
                input += ModelToolProtocol.SerializeRequest(request).Length;
            }
            f.Audits.Where(item => string.Equals(item.ActionId, "model.copilot.transmission", StringComparison.Ordinal)
                    && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)
                .Should().HaveCount(uses * 2)
                .And.OnlyContain(item => item.ReasonCode == HostedTransmissionReviewService.AutomaticReason);
            permissions.Audits.Should().HaveCount(level == SessionPermissionLevel.ApproveAll ? uses * 2 : 0)
                .And.OnlyContain(audit => !audit.GrantsEvaluated);
            copilotRuntime.Streams.Should().Be(0);
            copilotTransport.Disposed.Should().BeTrue();
            host.IsQuiescent.Should().BeTrue();
        }
    }

    [Fact]
    public async Task OrdinaryCopilotOmitsMcpEvenWhenTheNativeSourceAndPermissionOwnersAreComposed()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var source = new McpSource();
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time));
        var broker = new CapabilityBroker(source.Account);
        var approvals = new McpApprovals(f);
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, new([]),
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) => throw new InvalidOperationException("Ordinary Copilot cannot request MCP."),
            approvals.Present);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool);
        (await service.SubmitAsync(new(f.Session, null), "Use the exact reference.", () => true, Token))
            .Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        runtime.ToolMode.Should().Be(ModelToolMode.None);
        broker.Methods.Should().BeEmpty();
        approvals.Questions.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryMcpCancellationSeparatesCallerWaiterFromPhysicalJoinWithoutLateAnswerOrLineage(bool expireQueued)
    {
        using var f = new Fixture { TrackPendingRecords = true };
        using var root = f.Root();
        using var source = new McpSource();
        using var caller = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = new TaskCompletionSource<ImmutableArray<byte>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var broker = new McpBroker(source.Account) { EnteredCall = entered, PendingCall = pending };
        var transport = new FreshMcpTransport(ConversationMcpCall("tool", "search", """{"query":"reference"}"""));
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var approvals = new McpApprovals(f);
        using var policy = await source.Policy();
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) =>
            Task.FromResult<ConversationMcpSourceSelection?>(new(source.ServerId, source.Account, () => true)), approvals.Present);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool);
        var submission = service.SubmitAsync(new(f.Session, null), "Find the reviewed reference.", () => true, caller.Token);
        Task joined = Task.CompletedTask;
        HostRequest? retainedRequest = null;
        try
        {
            await Task.WhenAny(entered.Task, submission).WaitAsync(Token);
            entered.Task.IsCompleted.Should().BeTrue("the ordinary turn must reach the held MCP call");
            if (expireQueued)
            {
                var queued = await service.SubmitQueuedAsync(new(f.Session, null), "A separately expiring MCP intent.", () => true, Token);
                f.Time.FireDeadline();
                var expired = (await queued.Completion).RequireReceipt();
                expired.Message.Outcome.Should().Be(ModelTurnOutcome.Denied);
                expired.Message.Reason.Should().Be(ModelTurnReason.ContextExpired);
                expired.Message.Execution.Should().BeNull();
                transport.Requests.Should().ContainSingle();
            }
            await caller.CancelAsync();
            Func<Task> waiter = async () => await submission;
            var unconfirmed = await waiter.Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
            retainedRequest = unconfirmed.Which.Request;
            broker.Disposed.Should().BeFalse();
            joined = service.DisposeAsync().AsTask();
            joined.IsCompleted.Should().BeFalse("ending the caller waiter is not a physical MCP join");
        }
        finally
        {
            pending.TrySetResult(ImmutableArray.CreateRange(
                """{"jsonrpc":"2.0","id":3,"result":{"content":[{"type":"text","text":"late external result"}]}}"""u8.ToArray()));
        }
        await joined;
        await host.WaitForQuiescenceAsync(Token);
        var retained = await ((ISessionConversationStore)f).ReadConversationMessageAsync(
            retainedRequest!.SessionId, retainedRequest.RequestId, Token);
        retained!.Outcome.Should().BeNull("shutdown retires admission without manufacturing a confirmed terminal receipt");
        f.ExecutionCompletions.Should().Be(0);
        retained.AssistantResponse.Should().BeNull();
        retained.ResourceLineage.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        broker.Disposed.Should().BeTrue();
        broker.DisposeCalls.Should().Be(1);
    }

    private static async Task<ModelTurn> AdmitConversationMcp(Fixture f)
    {
        var context = new ModelContextEnvelope(f.Request, "Use only one exact original-task MCP operation.", "Find the reviewed reference.",
            [], f.Time.Now, f.Time.Now.AddSeconds(15), ModelToolMode.InteractiveConversation,
            new(3, [McpTool.Id], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
                ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000));
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
        turn.ConversationTarget = await f.ReadMetadataAsync(f.Session.SessionId, Token);
        return turn;
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("mode")]
    [InlineData("version")]
    [InlineData("provider")]
    [InlineData("duplicate")]
    public async Task FreshMcpCannotBindAnotherOwnerModeVersionProviderOrInvocation(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var source = new McpSource();
        var turn = await AdmitConversationMcp(f);
        var approvals = new McpApprovals(f);
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, new CapabilityBroker(source.Account),
            new([]), approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) => throw new InvalidOperationException("Binding is not source permission."), approvals.Present);
        await using var invocation = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        if (fault is "provider" or "mode" or "version")
        {
            var context = fault is "mode" ? f.Context(toolMode: ModelToolMode.ReadOnly)
                : fault is "version" ? f.Context(toolMode: ModelToolMode.InteractiveConversation) : turn.Context;
            turn = new(turn.Owner, turn.Issuer, fault is "provider"
                ? turn.Provenance with { Selection = turn.Provenance.Selection with { Provider = ModelProviderIdentity.Codex } }
                : turn.Provenance,
                context, turn.Wire, turn.SessionGeneration, turn.TaskRevision, turn.ControlRevision, turn.Registration);
        }
        if (fault is "duplicate") { f.Host.BindConversationMcp(turn, invocation); }
        var host = fault is "owner" ? f.Qualified(ModelProviderSelection.OllamaCandidate) : f.Host;
        Action bind = () => host.BindConversationMcp(turn, invocation);
        bind.Should().Throw<InvalidOperationException>();
        approvals.Questions.Should().Be(0);
    }

    [Fact]
    public async Task FreshMcpRequiresBothNativePresentersAndRejectsRetiredOrRepeatedOperationsBeforeConnecting()
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var source = new McpSource();
        var turn = await AdmitConversationMcp(f);
        var broker = new CapabilityBroker(source.Account);
        var approvals = new McpApprovals(f);
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, new([]),
            approvals, f, f, f.CancelAudit, f.Time);
        tool.IsAvailable.Should().BeFalse();
        Action unavailable = () => tool.Bind(turn, () => true, _ => Task.CompletedTask);
        unavailable.Should().Throw<InvalidOperationException>();
        Action noChooser = () => tool.BindPresenters(null!, approvals.Present);
        noChooser.Should().Throw<ArgumentNullException>();
        Action noReviewer = () => tool.BindPresenters((_, _, _, _) => Task.FromResult<ConversationMcpSourceSelection?>(null), null!);
        noReviewer.Should().Throw<ArgumentNullException>();
        tool.IsAvailable.Should().BeFalse();
        unavailable.Should().Throw<InvalidOperationException>();
        tool.BindPresenters((_, _, _, _) =>
            Task.FromResult<ConversationMcpSourceSelection?>(new(source.ServerId, source.Account, () => true)), approvals.Present);
        await using var invocation = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        var target = turn.ConversationTarget;
        turn.ConversationTarget = null;
        (await invocation.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        turn.ConversationTarget = target;
        (await invocation.InvokeAsync("{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        const string input = """{"kind":"resource","identity":"data://item","arguments":"{}"}""";
        (await invocation.InvokeAsync(input, Token)).Outcome.Should().Be(CapabilityOutcome.Succeeded);
        (await invocation.InvokeAsync(input, Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        await invocation.JoinAsync();
        (await invocation.ValidateAsync(Token)).Should().BeTrue();
        await using var joinedBeforeUse = tool.Bind(turn, () => true, _ => Task.CompletedTask);
        await joinedBeforeUse.JoinAsync();
        (await joinedBeforeUse.InvokeAsync(input, Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        approvals.Revoke();
        Func<Task> revoked = async () => await invocation.ValidateAsync(Token);
        await revoked.Should().ThrowAsync<InvalidOperationException>();
        await invocation.DisposeAsync();
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
        await using var retired = tool.Bind(turn, () => false, _ => Task.CompletedTask);
        (await retired.InvokeAsync(input, Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        var calls = 0;
        await using var retiring = tool.Bind(turn, () => ++calls == 1, _ => Task.CompletedTask);
        (await retiring.ValidateAsync(Token)).Should().BeFalse();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Func<Task> validateCancelled = async () => await retired.ValidateAsync(cancelled.Token);
        await validateCancelled.Should().ThrowAsync<OperationCanceledException>();
        broker.Methods.Count(method => method is "resources/read").Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreshMcpInvocationRejectsAnExactRequestWithAnotherExecutionOrProfileBeforeServerWork(bool profile)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var source = new McpSource();
        var turn = await AdmitConversationMcp(f);
        var review = new ConversationMcpReview(profile ? turn.Provenance
            : turn.Provenance with { Turn = new(Guid.NewGuid()) }, turn.Profile,
            new(McpCapabilityKind.Tool, "search", """{"query":"reference"}"""));
        if (profile)
        {
            turn.Profile = new(Kora.Core.Providers.ProviderService.Claude, new("account"), new(1),
                new("model"), new("reasoning"), new("context"));
        }
        var broker = new CapabilityBroker(source.Account);
        var approvals = new McpApprovals(f);
        using var effects = await source.Policy();
        await using var invocation = new McpInvocation(source.Configuration, broker, effects, approvals, f, f,
            f.CancelAudit, f.Time, turn.Provenance.Request, turn.SessionGeneration, source.ServerId,
            new(source.Account), approvals.Present, null, () => true, conversationReview: review);
        Action bind = () => invocation.BindTurn(turn);
        bind.Should().Throw<InvalidOperationException>();
        broker.Methods.Should().BeEmpty();
        approvals.Questions.Should().Be(0);
    }

    [Theory]
    [InlineData("no-source")]
    [InlineData("source-retired")]
    [InlineData("chooser-retired")]
    [InlineData("resolve-retired")]
    [InlineData("missing-account")]
    [InlineData("overflow")]
    [InlineData("server-error")]
    [InlineData("expired")]
    public async Task FreshMcpNeverFallsBackAfterMissingSourceRetirementIncompleteAuthorityOrOversizeResult(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        using var source = new McpSource();
        var turn = await AdmitConversationMcp(f);
        var current = true;
        var broker = new CapabilityBroker(source.Account)
        {
            ReplyResult = (method, _) => method is "tools/call"
                ? """{"isError":true,"content":[{"type":"text","text":"read failed"}]}"""
                : method is "resources/read" && fault is "overflow"
                    ? JsonSerializer.Serialize(new { contents = new[] { new { uri = "data://item", text = new string('x', 3900) } } }) : null,
        };
        var approvals = new McpApprovals(f);
        using var effects = await source.Policy();
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, effects,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) =>
        {
            if (fault is "chooser-retired") { current = false; }
            if (fault is "resolve-retired") { source.BeforeLoad = () => current = false; }
            return Task.FromResult<ConversationMcpSourceSelection?>(fault is "no-source" ? null
                : new(source.ServerId, fault is "missing-account" ? null : source.Account, () => fault is not "source-retired"));
        }, approvals.Present);
        await using var invocation = tool.Bind(turn, () => current, _ => Task.CompletedTask);
        if (fault is "expired") { f.Time.Now = f.Time.Now.AddSeconds(16); }
        var input = fault is "server-error"
            ? """{"kind":"tool","identity":"search","arguments":"{\"query\":\"reference\"}"}"""
            : """{"kind":"resource","identity":"data://item","arguments":"{}"}""";
        if (fault is "missing-account")
        {
            Func<Task> run = async () => await invocation.InvokeAsync(input, Token);
            await run.Should().ThrowAsync<InvalidOperationException>();
        }
        else
        {
            var result = await invocation.InvokeAsync(input, Token);
            result.Outcome.Should().Be(fault is "overflow" or "server-error" ? CapabilityOutcome.Failed : CapabilityOutcome.Denied);
            result.Mcp.Should().BeNull();
            result.ResourceUse.Should().BeNull();
        }
        if (fault is not ("overflow" or "server-error")) { broker.Methods.Should().BeEmpty(); }
    }

    [Theory]
    [InlineData(SessionMetadataTool.Id)]
    [InlineData(Kora.Core.Network.WebPageCapability.Id)]
    [InlineData(McpTool.Id)]
    [InlineData(Kora.Core.Scripts.ConversationScriptTool.Id)]
    public async Task ThirdConversationResourceIsRefusedBeforeAnySourceOrTransportWork(string id)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = await AdmitConversationMcp(f);
        turn.ResourceLineage = new(1, turn.Provenance,
            [new(SessionMetadataTool.Id, new(Guid.NewGuid()), new string('a', 64)),
            new(Kora.Core.Network.WebPageCapability.Id, new(Guid.NewGuid()), new string('b', 64))]);
        var result = await f.Host.InvokeToolAsync(turn, id, "{}", Token, Token);
        result.Outcome.Should().Be(CapabilityOutcome.Denied);
        result.Reason.Should().Be("conversation-resource-source-limit");
        result.ResourceUse.Should().BeNull();
    }

    private sealed class FreshMcpTransport(string call) : IModelToolTransport
    {
        internal List<ModelToolRequest> Requests { get; } = [];
        public Task<ModelToolTransportReply> CompleteAsync(ModelToolRequest request, CancellationToken token)
        {
            Requests.Add(request);
            var answer = ModelToolProtocol.ParseAssistant(Encoding.UTF8.GetBytes(request.Round == 1 ? call
                : """{"kind":"answer","answer":"The observed MCP reference is available."}"""), context: request.Context);
            return Task.FromResult(new ModelToolTransportReply(ModelTurnOutcome.Succeeded, request.Provenance, answer,
                new(ModelToolProtocol.SerializeRequest(request).Length, ModelToolProtocol.SerializeMessage(answer).Length)));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
