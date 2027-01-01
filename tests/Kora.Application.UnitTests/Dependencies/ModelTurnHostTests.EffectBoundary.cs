using System.Text;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Mcp;
using Kora.Core.Authorization;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Mcp;
using Kora.Core.Providers;
using Kora.Core.Scripts;
using Kora.Core.Storage;
using Kora.Core.Tools;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public async Task A_dispatched_visibility_effect_runs_only_after_its_exact_turn_is_disqualified_from_recovery()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var root = f.Root();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var order = new List<string>();
        f.OnRecoveryMark = () => order.Add("mark");
        host.BindVisibility((_, current, _) =>
        {
            order.Add("effect");
            return Task.FromResult(current());
        });
        f.Adapter.OnTool = async invoke =>
            (await invoke(SurfaceVisibilityTool.Id, """{"action":"hide-presence"}""", Token))
                .Outcome.Should().Be(CapabilityOutcome.Succeeded);
        var receipt = await service.SubmitAsync(new(f.Session, null), "Please hide the dots for now", static () => true, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        order.Should().Equal("mark", "effect");
        var mark = f.RecoveryMarks.Should().ContainSingle().Subject;
        mark.Execution.Should().Be(receipt.Message.Execution);
        mark.Generation.Should().Be(receipt.Message.Generation);
        mark.Admitted.Should().BeTrue();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("io")]
    [InlineData("data")]
    [InlineData("missing")]
    [InlineData("withdrawn")]
    public async Task An_unconfirmed_recovery_mark_prevents_the_visibility_effect(string fault)
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var root = f.Root();
        f.RecoveryFault = fault switch
        {
            "invalid" => new InvalidOperationException("stale dispatch"),
            "io" => new IOException("store unavailable"),
            "data" => new InvalidDataException("terminal intent"),
            _ => null,
        };
        var host = f.ConfiguredProfiles(workspace: fault is "missing" ? new NonRecoveryWorkspace(f) : null);
        await using var service = f.ConversationService(host, execution: host);
        var effects = 0;
        Task<bool> Present(SurfaceVisibility _, Func<bool> __, CancellationToken ___)
        {
            effects++;
            return Task.FromResult(true);
        }
        host.BindVisibility(Present);
        // A replaced presenter retires the admitted one after the store has confirmed the mark.
        if (fault is "withdrawn") { f.OnRecoveryMark = () => host.BindVisibility((action, current, token) => Present(action, current, token)); }
        CapabilityReply? reply = null;
        f.Adapter.OnTool = async invoke => reply = await invoke(SurfaceVisibilityTool.Id, """{"action":"hide-presence"}""", Token);
        await service.SubmitAsync(new(f.Session, null), "Please hide the dots for now", static () => true, Token);
        effects.Should().Be(0);
        reply!.Outcome.Should().Be(CapabilityOutcome.Unavailable);
        reply.Reason.Should().Be(fault is "missing"
            ? "conversation-effect-boundary-unavailable" : "conversation-effect-boundary-unconfirmed");
        f.RecoveryMarks.Should().HaveCount(fault is "missing" ? 0 : 1);
    }

    [Fact]
    public async Task A_cancelled_recovery_mark_prevents_the_visibility_effect()
    {
        using var f = new Fixture();
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        using var root = f.Root();
        f.RecoveryFault = new OperationCanceledException();
        var host = f.ConfiguredProfiles();
        await using var service = f.ConversationService(host, execution: host);
        var effects = 0;
        host.BindVisibility((_, _, _) =>
        {
            effects++;
            return Task.FromResult(true);
        });
        var completed = false;
        f.Adapter.OnTool = async invoke =>
        {
            await invoke(SurfaceVisibilityTool.Id, """{"action":"hide-presence"}""", Token);
            completed = true;
        };
        // The cancelled mark leaves the submission unconfirmed: no retry or rollback claim, and no effect.
        await this.Invoking(_ => service.SubmitAsync(new(f.Session, null), "Please hide the dots for now", static () => true, Token))
            .Should().ThrowAsync<ConversationSubmissionUnconfirmedException>()
            .WithInnerException(typeof(OperationCanceledException));
        completed.Should().BeFalse();
        effects.Should().Be(0);
        f.RecoveryMarks.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_dispatched_provider_settings_call_reaches_its_service_only_after_a_confirmed_recovery_mark(bool rejected)
    {
        using var f = new Fixture();
        using var root = f.Root();
        if (rejected) { f.RecoveryFault = new InvalidOperationException("stale dispatch"); }
        var transport = new ToolTransport(
            """{"kind":"toolCalls","calls":[{"callId":"state","capabilityId":"providers.get_settings","input":{}}]}""",
            FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = f.LoopHost(loop, providerSettings: true);
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.ProviderSettings), Token)).Turn!;
        turn.ConversationTarget = new(f.Session, null);
        await host.RunAsync(turn, Token);
        var mark = f.RecoveryMarks.Should().ContainSingle().Subject;
        mark.Execution.Should().Be(turn.Provenance);
        mark.Generation.Should().Be(turn.SessionGeneration);
        f.ProfileCatalogue.Calls.Should().Be(rejected ? 0 : 1);
        f.ProfilePreferences.Writes.Should().Be(0);
        turn.ConsequentialToolDispatched.Should().BeTrue();
    }

    [Theory]
    [InlineData("confirmed")]
    [InlineData("lost")]
    [InlineData("refused")]
    [InlineData("cancelled")]
    public async Task A_conversation_mcp_server_starts_only_after_its_dispatch_and_recovery_mark_are_confirmed(string boundary)
    {
        using var f = NativeRetryFixture();
        using var source = new McpSource();
        File.WriteAllText(source.File,
            """{"servers":{"reference":{"command":"C:\\Installed\\server.exe","args":["--stdio"],"cwd":"C:\\Workspace","env":{}}}}""");
        source.Configuration.Load();
        var descriptor = await source.Configuration.ResolveAsync(source.ServerId, null, Token);
        f.RecoveryFault = boundary switch
        {
            "refused" => new InvalidOperationException("stale dispatch"),
            "cancelled" => new OperationCanceledException(),
            _ => null,
        };
        var transport = new FreshMcpTransport(ConversationMcpCall("tool", "search", """{"query":"reference"}"""));
        await using var loop = CreateLoop(f, transport);
        var host = f.ConfiguredProfiles(adapter: loop);
        var wire = new McpBroker(source.Account);
        var broker = new StdioBroker(descriptor.Identity, wire);
        var approvals = new McpApprovals(f) { LoseDispatchActionId = boundary is "lost" ? "mcp.process.launch" : null };
        using var policy = new McpReadOnlyPolicy([new(descriptor.Identity, descriptor.SourceRevision, "search", new McpToolSchema(McpSchema).Digest)]);
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) => Task.FromResult<ConversationMcpSourceSelection?>(
            new(source.ServerId, null, static () => true)), approvals.Present);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool);
        var launched = false;
        f.OnRecoveryMark = () => launched = broker.Launched;
        var submit = () => service.SubmitAsync(new(f.Session, null), "Use the reviewed MCP reference.", static () => true, Token);

        HostRequest request;
        if (boundary is "confirmed") { request = (await submit()).Message.Request; }
        else
        {
            // A lost dispatch confirmation or refused mark leaves the submission unconfirmed and never starts the server.
            var unconfirmed = await submit.Should().ThrowAsync<ConversationSubmissionUnconfirmedException>();
            request = unconfirmed.Which.Request;
        }

        launched.Should().BeFalse("the recovery mark must commit before the server process can start");
        broker.Launched.Should().Be(boundary is "confirmed");
        wire.Methods.Should().Equal(boundary is "confirmed" ? ["initialize", "tools/list", "tools/call"] : []);
        // Cleanup and the read-only tool call never add a mark: only the launch is a possible native effect.
        f.RecoveryMarks.Should().HaveCount(boundary is "lost" ? 0 : 1);
        if (boundary is not "lost") { f.RecoveryMarks[0].Execution.Request.RequestId.Should().Be(request.RequestId); }
        // The flag is set before the dispatch is awaited, so no path may settle this turn as clean.
        if (f.NativeSettlements.TryGetValue(request.RequestId, out var settlement))
        { settlement.Effects.Should().Be(ConversationAttemptEffects.ConsequentialDispatchObserved); }
        else { boundary.Should().NotBe("confirmed"); }
        broker.PreparationReleased.Should().BeTrue();
        if (boundary is "confirmed")
        {
            // The fence never blocks the separately approved cleanup of a server it let start.
            approvals.ProcessActions.Should().Equal("launch", "cleanup");
            wire.Disposed.Should().BeTrue();
        }
        else { approvals.ProcessActions.Should().NotContain("cleanup"); }
    }

    [Fact]
    public async Task A_read_only_conversation_mcp_call_is_dispatched_without_a_recovery_mark_or_consequential_settlement()
    {
        using var f = NativeRetryFixture();
        using var source = new McpSource();
        var broker = new McpBroker(source.Account);
        var transport = new FreshMcpTransport(ConversationMcpCall("tool", "search", """{"query":"reference"}"""));
        await using var loop = CreateLoop(f, transport);
        var host = f.ConfiguredProfiles(adapter: loop);
        var approvals = new McpApprovals(f);
        using var policy = await source.Policy();
        var tool = new Kora.Application.Mcp.ConversationMcpTool(source.Configuration, broker, policy,
            approvals, f, f, f.CancelAudit, f.Time);
        tool.BindPresenters((_, _, _, _) =>
            Task.FromResult<ConversationMcpSourceSelection?>(new(source.ServerId, source.Account, () => true)), approvals.Present);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        await using var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationMcpTool: tool);

        var result = await service.SubmitAsync(new(f.Session, null), "Find the reviewed reference.", static () => true, Token);

        result.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Admissions).Should().Contain(admission => admission.Dispatched
            && admission.Proposal.Binding.ActionId == "mcp.read-only");
        approvals.Snapshots.Values.SelectMany(snapshot => snapshot.Admissions).Should().NotContain(admission =>
            admission.Proposal.Binding.ActionId.StartsWith("mcp.process.", StringComparison.Ordinal));
        approvals.ProcessActions.Should().BeEmpty();
        broker.Methods.Should().Equal("initialize", "tools/list", "tools/call");
        f.RecoveryMarks.Should().BeEmpty();
        f.NativeSettlements[result.Message.Request.RequestId].Effects.Should().Be(ConversationAttemptEffects.NoConsequentialDispatch);
    }

    [Theory]
    [InlineData("confirmed")]
    [InlineData("refused")]
    [InlineData("missing")]
    [InlineData("cancelled")]
    public async Task An_approved_conversation_script_starts_only_after_its_recovery_mark_is_confirmed(string boundary)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.RecoveryFault = boundary switch
        {
            "refused" => new InvalidDataException("terminal intent"),
            "cancelled" => new OperationCanceledException(),
            _ => null,
        };
        var harness = new ScriptHarness(f) { Level = SessionPermissionLevel.ApproveAll };
        harness.Answers.Enqueue("once");
        harness.Bind();
        var order = new List<string>();
        f.OnRecoveryMark = () => order.Add("mark");
        harness.Script = async (handler, token) =>
        {
            if (!await handler.ReviewAsync(new([NotesAccess], []), token)) { return new(ScriptRunOutcome.Declined); }
            order.Add("start");
            harness.Executed++;
            return new(ScriptRunOutcome.Completed, "notes.txt");
        };
        var transport = new ToolTransport(ScriptCall, ScriptAnswer);
        await using var loop = CreateLoop(f, transport);
        f.ProfileCatalogue.Status = ProviderCatalogueStatus.Current;
        f.ProfilePreferences.Value = new(ProviderService.Local, [Profile()]);
        var host = f.ConfiguredProfiles(adapter: loop, workspace: boundary is "missing" ? new NonRecoveryWorkspace(f) : null);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var service = new SessionConversationService(f, f, workspace, f, host, f.Time,
            NullLogger<SessionConversationService>.Instance, execution: host, conversationScriptTool: harness.Tool);
        var submit = () => service.SubmitAsync(new(f.Session, null), "List my Data folder.", () => true, Token);

        if (boundary is "cancelled")
        {
            // A cancelled mark leaves the submission unconfirmed rather than claiming a decline or a failure.
            await submit.Should().ThrowAsync<ConversationSubmissionUnconfirmedException>()
                .WithInnerException(typeof(OperationCanceledException));
        }
        else
        {
            var receipt = await submit();
            if (boundary is "confirmed")
            {
                receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
                var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
                Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("The script ran.");
            }
            // A refused or unavailable mark is never reported as a completed script or the user's decline.
            else { receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Unknown); }
        }
        // The worker joins and disposes even when the fence stopped the start.
        await service.DisposeAsync();

        harness.Presented.Should().Be(1);
        if (boundary is "confirmed")
        {
            order.Should().Equal("mark", "start");
            harness.Executed.Should().Be(1);
            harness.Audit.Events.Should().Contain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        }
        else
        {
            order.Should().NotContain("start");
            harness.Executed.Should().Be(0);
            harness.Published.Should().NotContain(report => report.Succeeded);
            harness.Audit.Events.Should().NotContain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        }
        f.RecoveryMarks.Should().HaveCount(boundary is "missing" ? 0 : 1);
    }

    private sealed partial class Fixture : IConversationRecoveryStore
    {
        internal List<(ModelTurnProvenance Execution, HostRevision Generation, bool Admitted)> RecoveryMarks { get; } = [];
        internal Exception? RecoveryFault { get; set; }
        internal Action? OnRecoveryMark { get; set; }

        public ValueTask DisqualifyRecoveryAsync(ModelTurnProvenance execution, HostRevision generation,
            Func<bool> admitted, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            RecoveryMarks.Add((execution, generation, admitted()));
            OnRecoveryMark?.Invoke();
            return RecoveryFault is null ? ValueTask.CompletedTask : ValueTask.FromException(RecoveryFault);
        }
    }

    private sealed class NonRecoveryWorkspace(Fixture f) : ISessionWorkspaceStore
    {
        public ValueTask<SessionWorkspaceEntry> ReadMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) => f.ReadMetadataAsync(session, token);
        public ValueTask<HostTaskObservation?> ReadTaskAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token) => f.ReadTaskAsync(session, task, token);
        public ValueTask<SessionDispositionPreview> PreviewDispositionAsync(HostId<SessionIdentity> session, HostRevision generation, long revision, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionDispositionReceipt> DisposeSessionAsync(HostRequest request, SessionDispositionPreview preview, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskRecord> RecordControlIntentAsync(HostRequest request, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<WorkSessionAuthorization>> ReadSessionsAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<SessionWorkspaceEntry>> ReadMetadataPageAsync(Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<HostTaskObservation> CancelWaitingTaskAsync(HostRequest request, HostTaskCancellationTarget target, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> CreateNamedSessionAsync(HostRequest request, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionWorkspaceEntry> RenameSessionAsync(HostRequest request, HostRevision generation, long revision, SessionName name, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostQuestionRecord>> ReadQuestionPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<SessionPage<HostTaskRecord>> ReadTaskPageAsync(HostId<SessionIdentity> session, Guid? after, int limit, CancellationToken token) => throw new NotSupportedException();
        public ValueTask<WorkSessionAuthorization> ChangeIdleLifecycleAsync(HostRequest request, HostRevision generation, bool active, Func<bool> admitted, CancellationToken token) => throw new NotSupportedException();
    }
}
