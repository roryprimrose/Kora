using System.Text;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Scripts;
using Kora.Core.Skills;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging.Abstractions;

using ModelScriptTool = Kora.Application.Scripts.ConversationScriptTool;
using ScriptTool = Kora.Core.Scripts.ConversationScriptTool;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private const string ScriptText = "Get-ChildItem C:\\Data";
    private const string ScriptInputJson = """{"script":"Get-ChildItem C:\\Data","purpose":"List the files in the Data folder."}""";
    private const string ScriptCall =
        """{"kind":"toolCalls","calls":[{"callId":"script","capabilityId":"scripts.run_powershell","input":{"script":"Get-ChildItem C:\\Data","purpose":"List the files in the Data folder."}}]}""";
    private const string ChangedScriptCall =
        """{"kind":"toolCalls","calls":[{"callId":"script","capabilityId":"scripts.run_powershell","input":{"script":"Get-ChildItem C:\\Data -Recurse","purpose":"List the files in the Data folder."}}]}""";
    private const string ScriptAnswer = """{"kind":"answer","answer":"The Data folder has notes.txt."}""";
    private static readonly ScriptAccessRequest NotesAccess =
        new(ScriptResource.Create(ScriptResourceKind.Program, @"C:\Tools\notes.exe"), ScriptOperation.Run);

    private static async Task<ModelTurn> AdmitConversationScript(Fixture f)
    {
        var context = new ModelContextEnvelope(f.Request, "Use only the reviewed script.", "List my Data folder.",
            [], f.Time.Now, f.Time.Now.AddSeconds(15), ModelToolMode.InteractiveConversation,
            new(3, [ScriptTool.Id], ModelToolProtocol.MaximumCalls, ModelToolProtocol.MaximumRounds,
                ModelToolProtocol.MaximumInputUtf8Bytes, ModelToolProtocol.MaximumOutputUtf8Bytes, 15000));
        return (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate, context, Token)).Turn!;
    }

    private static async Task<(ConversationSubmissionReceipt Receipt, ToolTransport Transport, ClaudeRuntime? Claude)> SubmitScriptAsync(
        Fixture f, ScriptHarness harness, bool claude = false, params string[] script) =>
        await SubmitScriptAsync(f, harness, null, claude, script);

    private static async Task<(ConversationSubmissionReceipt Receipt, ToolTransport Transport, ClaudeRuntime? Claude)> SubmitScriptAsync(
        Fixture f, ScriptHarness harness, Kora.Application.Configuration.McpCapabilityPreferences? capabilities, bool claude,
        params string[] script)
    {
        var transport = new ToolTransport(script.Length == 0 ? [ScriptCall, ScriptAnswer] : script);
        await using var loop = claude ? null : CreateLoop(f, transport);
        var runtime = claude ? new ClaudeRuntime(toolTransport: transport) : null;
        var host = claude ? f.ClaudeProfiles(runtime!, new(f, f.Time)) : MetadataHost(f, loop!, capabilities);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationScriptTool: harness.Tool);
        var receipt = await service.SubmitAsync(new(f.Session, null), "List my Data folder.", () => true, Token);
        return (receipt, transport, runtime);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ModelScriptToolIsOfferedOnlyWhileItsReviewerIsBoundAndPowerShellIsReady(bool ready)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f) { Ready = ready };
        var turn = await AdmitConversationScript(f);
        FluentActions.Invoking(() => harness.Tool.Bind(turn, () => true)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => harness.Tool.BindPresenter(null!, () => true, _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => harness.Tool.BindPresenter((_, _, _, _) => throw new InvalidOperationException(), null!, _ => { }))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => harness.Tool.BindPresenter((_, _, _, _) => throw new InvalidOperationException(), () => true, null!))
            .Should().Throw<ArgumentNullException>();
        var (unbound, unboundTransport, _) = await SubmitScriptAsync(f, harness, false, FinalAnswer);
        unbound.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        unboundTransport.Requests.Single().Context.Tools.Should().NotContain(tool => string.Equals(tool.Id, ScriptTool.Id, StringComparison.Ordinal));
        harness.Bind();

        var (receipt, transport, _) = await SubmitScriptAsync(f, harness, false, FinalAnswer);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        var context = transport.Requests.Single().Context;
        context.Tools.Any(tool => string.Equals(tool.Id, ScriptTool.Id, StringComparison.Ordinal)).Should().Be(ready);
        context.SystemPolicy.Contains(ScriptTool.Policy, StringComparison.Ordinal).Should().Be(ready);
        harness.Runs.Should().BeEmpty();
        harness.Reviews.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SessionPermissionLevel.ReviewAll, false)]
    [InlineData(SessionPermissionLevel.ApproveAll, false)]
    [InlineData(SessionPermissionLevel.ModelReview, true)]
    [InlineData(SessionPermissionLevel.ApproveAll, true)]
    public async Task ApprovedModelScriptIsAlwaysReviewedThenRunsAndItsBoundedResultContinuesTheSameTurn(
        SessionPermissionLevel level, bool claude)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f) { Level = level };
        harness.Answers.Enqueue("once");
        harness.Bind();

        var (receipt, transport, runtime) = await SubmitScriptAsync(f, harness, claude);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse!.Body.Should().Contain("notes.txt");
        harness.Presented.Should().Be(1, "a model-written script's review is shown whatever the session level");
        var review = harness.Reviews[0];
        review.AlwaysShown.Should().BeTrue();
        review.SourceId.Should().Be("script-review");
        review.ReviewText.Should().Be(ScriptText);
        review.Proposal.Request.InvocationId.Should().NotBeNull();
        review.Proposal.Request.TaskId.Should().Be(receipt.Message.Request.TaskId);
        harness.Executed.Should().Be(1);
        var run = harness.Runs.Should().ContainSingle().Subject;
        run.Text.Should().Be(ScriptText);
        run.Name.Should().Be(claude ? "Script written by Claude" : "Script written by the on-device model");
        run.TimeLimit.Should().Be(ModelScriptTool.TimeLimit);
        transport.Requests.Should().HaveCount(2);
        var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
        result.CapabilityId.Should().Be(ScriptTool.Id);
        Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("notes.txt").And.Contain("The script ran.");
        receipt.Message.ResourceLineage!.Sources.Should().ContainSingle().Which.CapabilityId.Should().Be(ScriptTool.Id);
        receipt.Message.Observations.Should().BeNull();
        harness.Published.Should().ContainSingle().Which.Succeeded.Should().BeTrue();
        harness.Audit.Events.Select(item => (item.ActionId, item.Outcome, item.ReasonCode)).Should().Equal(
            ("script.run", SecurityAuditOutcome.Requested, null), ("script.run", SecurityAuditOutcome.Succeeded, "script-completed"));
        var evidence = JsonSerializer.Serialize(harness.Audit.Events) + JsonSerializer.Serialize(f.Audits) + string.Join("\n", f.Messages);
        evidence.Should().NotContain("Get-ChildItem").And.NotContain("notes.txt").And.NotContain("List the files");
        if (claude)
        {
            runtime!.Sends.Should().HaveCount(2, "the script result continues Claude through its own admitted hosted send");
            f.Audits.Where(item => string.Equals(item.ActionId, "model.claude.transmission", StringComparison.Ordinal) && item.Outcome == SecurityAuditOutcome.Succeeded)
                .Should().HaveCount(4).And.OnlyContain(item => string.Equals(item.ReasonCode, "hosted-provider-settings", StringComparison.Ordinal));
        }
        var history = new HostedConversationHistoryContext(f.Request, "Next question", f.Time.Now, f.Time.Now.AddSeconds(15));
        history.Include(new(receipt.Message, ConversationHistoryRole.Assistant)).Should().BeFalse();
    }

    [Theory]
    [InlineData("never")]
    [InlineData("cancel")]
    public async Task RefusedModelScriptRunsNothingAndReturnsAPlainRefusalToTheModel(string answer)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f) { Level = SessionPermissionLevel.ApproveAll };
        harness.Answers.Enqueue(answer);
        harness.Bind();

        var (receipt, transport, _) = await SubmitScriptAsync(f, harness);

        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        harness.Executed.Should().Be(0);
        var result = Encoding.UTF8.GetString(transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single().Result.AsSpan());
        result.Should().Contain("The user chose not to run the script").And.Contain("Declined").And.NotContain("notes.txt");
        harness.Published.Should().ContainSingle().Which.Result.Outcome.Should().Be(ScriptRunOutcome.Declined);
        harness.Audit.Events[^1].ReasonCode.Should().Be("script-declined");
        f.Questions.Snapshot.Grants.Select(grant => grant.Scope).Should().Equal(
            answer is "never" ? new[] { OperationGrantScope.Never } : Array.Empty<OperationGrantScope>());
    }

    [Fact]
    public async Task AlwaysAllowForAModelScriptSkipsOnlyItsExactTextAndAChangedScriptAsksAgain()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f);
        harness.Answers.Enqueue("perpetual");
        harness.Answers.Enqueue("once");
        harness.Bind();

        (await SubmitScriptAsync(f, harness)).Receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        (await SubmitScriptAsync(f, harness)).Receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        harness.Presented.Should().Be(1);
        (await SubmitScriptAsync(f, harness, false, ChangedScriptCall, ScriptAnswer)).Receipt.Message.Outcome
            .Should().Be(ModelTurnOutcome.Succeeded);

        harness.Presented.Should().Be(2);
        harness.Executed.Should().Be(3);
        harness.Runs.Select(item => item.Text).Should().Equal(ScriptText, ScriptText, ScriptText + " -Recurse");
        f.Questions.Snapshot.Grants.Select(grant => grant.Scope).Should().Equal(OperationGrantScope.Perpetual, OperationGrantScope.Once);
    }

    [Theory]
    [InlineData(SessionPermissionLevel.ReviewAll, 2, false)]
    [InlineData(SessionPermissionLevel.ReviewAll, 2, true)]
    [InlineData(SessionPermissionLevel.ApproveAll, 1, false)]
    public async Task MidRunRequestsFollowTheNormalScriptPermissionsAndModelScriptsCannotRequestSessionActions(
        SessionPermissionLevel level, int presented, bool capabilityControls)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f) { Level = level };
        harness.Answers.Enqueue("once");
        harness.Answers.Enqueue("once");
        var decisions = new List<ScriptAccessDecision>();
        harness.Script = async (handler, token) =>
        {
            (await handler.ReviewAsync(new([NotesAccess], [FixedSessionAction.Lock], []), token)).Should().BeTrue();
            decisions.Add(await handler.RequestAccessAsync(NotesAccess, token));
            (await handler.RequestSessionActionAsync(FixedSessionAction.Lock, token)).Should().BeFalse();
            return new(ScriptRunOutcome.Completed, "notes.txt");
        };
        harness.Bind();
        Kora.Application.Configuration.McpCapabilityPreferences? capabilities = null;
        if (capabilityControls)
        {
            var preferences = new Tools.KoraMcpServerTests.MemoryStore();
            var directories = new Kora.Application.Configuration.LocalArtifactDirectoryPreferences(preferences);
            capabilities = new(new Kora.Application.Configuration.ArtifactUsePreferences(preferences), directories,
                new Kora.Application.Configuration.ArtifactDirectoryConfigurationService(directories, f));
        }

        (await SubmitScriptAsync(f, harness, capabilities, false)).Receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);

        decisions.Should().Equal(ScriptAccessDecision.Allowed);
        harness.Presented.Should().Be(presented);
        harness.Reviews.Select(item => item.SourceId).Should().Equal("script-review", "script-access");
        harness.Published.Single().PendingAction.Should().BeNull();
    }

    [Theory]
    [InlineData("io")]
    [InlineData("busy")]
    public async Task AScriptHostFailureEndsTheTurnWithoutAnAnswerOrRetainedObservation(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f);
        harness.Answers.Enqueue("once");
        harness.Script = async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], [], []), token)).Should().BeTrue();
            throw fault is "io" ? new IOException("join unconfirmed") : new InvalidOperationException("Another script is still running.");
        };
        harness.Bind();

        var (receipt, transport, _) = await SubmitScriptAsync(f, harness);

        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        receipt.Message.Observations.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        harness.Published.Should().BeEmpty();
        harness.Audit.Events[^1].ReasonCode.Should().Be("script-host-failed");
    }

    [Fact]
    public async Task StoppingTheConversationCancelsAndJoinsTheRunningScriptBeforeTheTurnEnds()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f);
        harness.Answers.Enqueue("once");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var joined = false;
        harness.Script = async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], [], []), token)).Should().BeTrue();
            started.SetResult();
            try { await Task.Delay(Timeout.Infinite, token); }
            finally { joined = true; }
            return new(ScriptRunOutcome.Completed);
        };
        harness.Bind();
        var transport = new ToolTransport(ScriptCall, ScriptAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, cancellationAudit: f.CancelAudit,
            conversationScriptTool: harness.Tool);
        var target = new SessionWorkspaceEntry(f.Session, null);

        var submission = service.SubmitAsync(target, "List my Data folder.", () => true, Token);
        await started.Task;
        var running = (await service.ReadRunningConversationAsync(target, static () => true, Token))!;
        (await service.CancelRunningConversationAsync(running.Target, static () => true, Token, RequestOrigin.LocalUi))
            .Phase.Should().Be(ConversationExecutionPhase.Cancelling);
        var receipt = await submission;

        joined.Should().BeTrue();
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Cancelled);
        receipt.Message.AssistantResponse.Should().BeNull();
        transport.Requests.Should().ContainSingle();
        harness.Published.Should().BeEmpty();
        harness.Audit.Events[^1].ReasonCode.Should().Be("script-cancelled");
    }

    [Fact]
    public async Task AModelScriptInvocationIsOneUseRefusesInvalidInputAndHidesResultsAfterItsTurnRetires()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var harness = new ScriptHarness(f);
        harness.Answers.Enqueue("once");
        harness.Answers.Enqueue("once");
        harness.Bind();
        var turn = await AdmitConversationScript(f);
        var live = true;
        using (var invocation = harness.Tool.Bind(turn, () => live))
        {
            (await invocation.ValidateAsync(Token)).Should().BeTrue();
            (await invocation.InvokeAsync("{}", Token)).Reason.Should().Be("invalid-script-request");
            var reply = await invocation.InvokeAsync(ScriptInputJson, Token);
            reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
            reply.ResourceUse!.Source.CapabilityId.Should().Be(ScriptTool.Id);
            reply.ResourceUse.Execution.Should().Be(turn.Provenance);
            (await invocation.InvokeAsync(ScriptInputJson, Token)).Reason.Should().Be("model-script-invocation-retired");
            live = false;
            (await invocation.ValidateAsync(Token)).Should().BeFalse();
            await FluentActions.Invoking(async () => await invocation.ValidateAsync(new CancellationToken(true)))
                .Should().ThrowAsync<OperationCanceledException>();
        }
        live = true;
        var retired = harness.Tool.Bind(turn, () => live);
        retired.Dispose();
        (await retired.ValidateAsync(Token)).Should().BeFalse();
        (await retired.InvokeAsync(ScriptInputJson, Token)).Reason.Should().Be("model-script-invocation-retired");

        harness.Script = async (handler, token) =>
        {
            (await handler.ReviewAsync(new([], [], []), token)).Should().BeTrue();
            live = false;
            return new(ScriptRunOutcome.Completed, "late");
        };
        using var late = harness.Tool.Bind(turn, () => live);
        (await late.InvokeAsync(ScriptInputJson, Token)).Script!.Output.Should().Be("late");
        harness.Published.Should().ContainSingle("a result whose conversation has retired is not shown");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("mode")]
    [InlineData("version")]
    [InlineData("provider")]
    [InlineData("duplicate")]
    public async Task ModelScriptBindingCannotTransferToAnotherOwnerModeProviderOrInvocation(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = await AdmitConversationScript(f);
        var harness = new ScriptHarness(f);
        harness.Bind();
        using var invocation = harness.Tool.Bind(turn, () => true);
        if (fault is "provider" or "mode" or "version")
        {
            var context = fault is "mode" ? f.Context(toolMode: ModelToolMode.ReadOnly)
                : fault is "version" ? f.Context(toolMode: ModelToolMode.InteractiveConversation) : turn.Context;
            turn = new(turn.Owner, turn.Issuer, fault is "provider"
                ? turn.Provenance with { Selection = ModelProviderSelection.CopilotCandidate } : turn.Provenance,
                context, turn.Wire, turn.SessionGeneration, turn.TaskRevision, turn.ControlRevision, turn.Registration);
        }
        if (fault is "duplicate") { f.Host.BindConversationScript(turn, invocation); }
        var host = fault is "owner" ? f.Qualified(ModelProviderSelection.OllamaCandidate) : f.Host;
        FluentActions.Invoking(() => host.BindConversationScript(turn, invocation)).Should().Throw<InvalidOperationException>();
        harness.Reviews.Should().BeEmpty();
    }

    private sealed class ScriptHarness : IScriptHost
    {
        internal ScriptHarness(Fixture fixture)
        {
            F = fixture;
            Authorization = new(fixture.Questions, fixture.Time);
            Tool = new(new ScriptRunWorkflow(this, Authorization, Audit), fixture.Time);
            Script = async (handler, token) =>
            {
                if (!await handler.ReviewAsync(new([NotesAccess], [], []), token)) { return new(ScriptRunOutcome.Declined); }
                Executed++;
                return new(ScriptRunOutcome.Completed, "notes.txt");
            };
        }

        private Fixture F { get; }
        internal HostAuthorizationService Authorization { get; }
        internal ScriptAudit Audit { get; } = new();
        internal ModelScriptTool Tool { get; }
        internal SessionPermissionLevel Level { get; set; } = SessionPermissionLevel.ReviewAll;
        internal bool Ready { get; set; } = true;
        internal Queue<string> Answers { get; } = new();
        internal List<ScriptPermissionReview> Reviews { get; } = [];
        internal List<ScriptRunReport> Published { get; } = [];
        internal List<ScriptRunDefinition> Runs { get; } = [];
        internal int Presented { get; private set; }
        internal int Executed { get; set; }
        internal Func<IScriptRunHandler, CancellationToken, Task<ScriptRunResult>> Script { get; set; }
        public string ImplementationDigest => new('c', 64);
        public bool IsQuiescent => true;

        internal void Bind() => Tool.BindPresenter(PresentAsync, () => Ready, Published.Add);

        public Task<ScriptRunResult> RunAsync(ScriptRunDefinition script, IScriptRunHandler handler, CancellationToken cancellationToken)
        {
            Runs.Add(script);
            return Script(handler, cancellationToken);
        }

        private async Task<ScriptPermissionPresentation> PresentAsync(ScriptPermissionReview review, HostRevision generation,
            Func<bool> current, CancellationToken token)
        {
            Reviews.Add(review);
            current().Should().BeTrue();
            generation.Should().Be(F.Session.Generation);
            F.Questions.Change(value => value with
            {
                Intent = F.Task!.Task, Session = F.Session, Proposal = review.Proposal, Policy = new(true, true, false, true),
                Permission = SessionPermissionPolicy.Default(F.Session) with { Level = Level },
            });
            var decision = await Authorization.RequestScriptPermissionAsync(review, token);
            if (decision.Outcome != HostInteractionOutcome.Presented) { return new(null, decision); }
            Presented++;
            var answer = Answers.Dequeue();
            if (answer is "cancel") { return new(decision.Question, new(HostInteractionOutcome.Cancelled, "cancelled")); }
            return new(decision.Question, await Authorization.ApproveAsync(decision.Question!.Key, new([answer]),
                RequestOrigin.LocalUi, token));
        }
    }

    private sealed class ScriptAudit : ISecurityAuditLog
    {
        internal List<SecurityAuditEvent> Events { get; } = [];
        public void Write(SecurityAuditEvent auditEvent) => Events.Add(auditEvent);
    }
}
