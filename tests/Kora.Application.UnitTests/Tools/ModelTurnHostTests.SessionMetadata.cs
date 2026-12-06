using System.Text;

using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    private const string MetadataSubject = "10000000-0000-0000-0000-000000000001";
    private const string MetadataGet = """{"kind":"toolCalls","calls":[{"callId":"get_1","capabilityId":"sessions.get","input":{"id":"10000000-0000-0000-0000-000000000001"}}]}""";

    private sealed class MetadataCommitAudit : ICommittedAuthorityAuditReader, IHostInteractionStore
    {
        internal required Func<EvidenceQuery, EvidenceReadBatch> Read { get; init; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken) => ValueTask.FromResult(Read(query));
        public ValueTask<HostInteractionDecision> TransactAsync(HostRequest request,
            Func<HostInteractionSnapshot, HostInteractionCommit> transition, CancellationToken cancellationToken) =>
            throw new NotSupportedException("The passive test audit reader cannot issue authority.");
    }

    private static EvidenceReadBatch MetadataCommitBatch(HostRequest request, int revision, long head, DateTimeOffset now, Guid eventId)
    {
        var audit = new SecurityAuditEvent(eventId, SecurityAuditCategory.ProtectedOperation,
            revision == 2 ? "conversation.execution" : "conversation.answer", SecurityAuditOutcome.Succeeded,
            SecurityAuditInitiator.TypedCommand, request.SessionId.Value.ToString("D"));
        var provenance = new AuthorityAuditProvenance(1, "security_audit_events", head, "digest", "trace", "span",
            new(revision - 1), new(1), null, null, null, null, null,
            [new("conversation-message", request.RequestId.Value.ToString("D"), revision, "message-digest"),
                new("task", request.TaskId.Value.ToString("D"), revision, "task-digest")]);
        var record = new EvidenceRecord(new(EvidenceSource.AuthorityAudit, new(eventId)), now, null,
            EvidenceSegmentStatus.Present, request, null, eventId, null, null, null, null, null,
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [], AuditSequence: head, AuthorityProvenance: provenance);
        var position = new EvidencePosition(head, EvidenceSource.AuthorityAudit, eventId.ToString("D"), -1);
        return new(new(0, 0, 0, 0), [new(position, record)], position, false, false);
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task SessionMetadata_exact_own_dispatch_and_terminal_commits_preserve_native_order_and_voice_success(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        MetadataSource(f);
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value => projection(value) with { AuthorityRevision = 1 + f.ExecutionStarts + f.ExecutionCompletions };
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        var reads = 0;
        var audit = new MetadataCommitAudit
        {
            Read = query =>
            {
                reads++;
                query.RequestId.Should().Be(f.Retained!.Request.RequestId);
                query.FromAuditSequence.Should().Be(query.UntilAuditSequence);
                return MetadataCommitBatch(f.Retained.Request, (int)f.Retained.Revision,
                    query.FromAuditSequence!.Value, f.Time.GetUtcNow(), Guid.NewGuid());
            },
        };
        await using var service = f.ConversationService(host, execution: host, interactions: audit);
        var receipt = await service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
            "Original", origin, () => true, (_, _) =>
            {
                f.ExecutionStarts.Should().Be(0, "native and voice review remain before dispatch");
                transport.Requests.Should().BeEmpty();
                return Task.FromResult(SessionMetadataReview.Decision.Confirm);
            }, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.Request.Origin.Should().Be(origin);
        reads.Should().Be(2);
        transport.Requests.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("unconfirmed")]
    [InlineData("receipt-request")]
    [InlineData("task-request")]
    [InlineData("generation")]
    [InlineData("message-revision")]
    [InlineData("task-revision")]
    [InlineData("unrelated-head")]
    [InlineData("work-unavailable")]
    [InlineData("more")]
    [InlineData("scan-limit")]
    [InlineData("partial")]
    [InlineData("missing")]
    [InlineData("audit-host")]
    [InlineData("audit-source")]
    [InlineData("audit-action")]
    [InlineData("audit-null")]
    [InlineData("audit-sequence")]
    [InlineData("event-null")]
    [InlineData("event-reference")]
    [InlineData("audit-event")]
    [InlineData("provenance-null")]
    [InlineData("provenance-sequence")]
    [InlineData("provenance-generation")]
    [InlineData("provenance-table")]
    [InlineData("provenance-intent")]
    [InlineData("changes-count")]
    [InlineData("message-kind")]
    [InlineData("message-id")]
    [InlineData("message-change-revision")]
    [InlineData("task-kind")]
    [InlineData("task-id")]
    [InlineData("task-change-revision")]
    [InlineData("retire-before")]
    [InlineData("retire-during-read")]
    [InlineData("change-during-read")]
    [InlineData("replayed-event")]
    public async Task SessionMetadata_own_commit_requires_exact_receipt_event_and_unchanged_frozen_source(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        long head = 1;
        var current = true;
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value => projection(value) with { AuthorityRevision = head };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var caller = HostRequest.Create(RequestOrigin.LocalUi);
        var eventId = Guid.NewGuid();
        var audit = new MetadataCommitAudit
        {
            Read = query =>
            {
                var batch = MetadataCommitBatch(caller, (int)query.FromAuditSequence!.Value,
                    query.FromAuditSequence.Value, f.Time.GetUtcNow(), eventId);
                var record = batch.Candidates[0].Record;
                var provenance = record.AuthorityProvenance!;
                if (fault is "more") { return batch with { HasMore = true }; }
                if (fault is "scan-limit") { return batch with { ScanLimitReached = true }; }
                if (fault is "partial") { return batch with { Status = EvidencePageStatus.Partial }; }
                if (fault is "missing") { return batch with { Candidates = [] }; }
                record = fault switch
                {
                    "audit-host" => record with { Host = f.Request },
                    "audit-source" => record with { Reference = new(EvidenceSource.Log, new(eventId)) },
                    "audit-action" => record with { Audit = new(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
                        "unrelated", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.TypedCommand, "target") },
                    "audit-null" => record with { Audit = null },
                    "audit-sequence" => record with { AuditSequence = 99 },
                    "event-null" => record with { CorrelationId = null },
                    "event-reference" => record with { Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())) },
                    "audit-event" => record with { Audit = new(Guid.NewGuid(), SecurityAuditCategory.ProtectedOperation,
                        record.Audit!.ActionId, SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.TypedCommand, "target") },
                    "provenance-null" => record with { AuthorityProvenance = null },
                    "provenance-sequence" => record with { AuthorityProvenance = provenance with { Sequence = 99 } },
                    "provenance-generation" => record with { AuthorityProvenance = provenance with { SessionGeneration = new(2) } },
                    "provenance-table" => record with { AuthorityProvenance = provenance with { Table = "diagnostics" } },
                    "provenance-intent" => record with { AuthorityProvenance = provenance with { IntentRevision = new(99) } },
                    "changes-count" => record with { AuthorityProvenance = provenance with { Changes = [] } },
                    _ => record,
                };
                var changes = provenance.Changes.ToArray();
                foreach (var (prefix, index) in new[] { ("message", 0), ("task", 1) })
                {
                    if (string.Equals(fault, prefix + "-kind", StringComparison.Ordinal)) { changes[index] = changes[index] with { Kind = "unrelated" }; }
                    if (string.Equals(fault, prefix + "-id", StringComparison.Ordinal)) { changes[index] = changes[index] with { Id = Guid.NewGuid().ToString("D") }; }
                    if (string.Equals(fault, prefix + "-change-revision", StringComparison.Ordinal)) { changes[index] = changes[index] with { Revision = 99 }; }
                }
                if (fault.StartsWith("message-", StringComparison.Ordinal) || fault.StartsWith("task-", StringComparison.Ordinal))
                { record = record with { AuthorityProvenance = provenance with { Changes = changes } }; }
                if (fault is "retire-during-read") { current = false; }
                if (fault is "change-during-read") { head++; }
                return batch with { Candidates = [new(batch.Candidates[0].Position, record)] };
            },
        };
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => current,
            callerLedger: new(caller, new(1), audit, HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Tool)));
        var review = await invocation.PrepareAsync("Original", Token);
        if (fault is not "unconfirmed") { (await invocation.ConfirmAsync(Token)).Should().BeTrue(); }
        head = fault is "unrelated-head" ? 3 : 2;
        if (fault is "work-unavailable") { f.RemainingProjection = _ => throw new IOException("Unavailable"); }
        if (fault is "retire-before") { current = false; }
        var receipt = new ConversationSubmissionReceipt(new(caller, new(1), 1, 2, f.Time.GetUtcNow(), "Original", null, null),
            new(caller, new(2), HostTaskState.DispatchRecorded));
        receipt = fault switch
        {
            "receipt-request" => receipt with { Message = receipt.Message with { Request = f.Request } },
            "task-request" => receipt with { Task = new(f.Request, new(2), HostTaskState.DispatchRecorded) },
            "generation" => receipt with { Message = receipt.Message with { Generation = new(2) } },
            "message-revision" => receipt with { Message = receipt.Message with { Revision = 3 } },
            "task-revision" => receipt with { Task = new(caller, new(3), HostTaskState.DispatchRecorded) },
            _ => receipt,
        };
        if (fault is "valid" or "replayed-event")
        {
            await invocation.AdmitCallerCommitAsync(receipt, Token);
            (await invocation.ValidateAsync(Token)).Should().BeTrue();
            var disclosed = await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token);
            disclosed.SessionMetadata.Should().BeSameAs(review.Snapshot, "own commits cannot replace the reviewed data");
            head = 3;
            var terminal = receipt with { Message = receipt.Message with { Revision = 3 },
                Task = new(caller, new(3), HostTaskState.Succeeded) };
            if (fault is "replayed-event")
            { await invocation.Invoking(value => value.AdmitCallerCommitAsync(terminal, Token)).Should().ThrowAsync<InvalidOperationException>(); }
            else
            {
                eventId = Guid.NewGuid();
                await invocation.AdmitCallerCommitAsync(terminal, Token);
                await invocation.Invoking(value => value.AdmitCallerCommitAsync(terminal, Token)).Should().ThrowAsync<InvalidDataException>();
            }
        }
        else
        {
            await invocation.Invoking(value => value.AdmitCallerCommitAsync(receipt, Token)).Should().ThrowAsync<Exception>();
            (await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token)).Outcome
                .Should().Be(CapabilityOutcome.Denied);
        }
    }

    private static ModelTurnHost MetadataHost(Fixture fixture, IModelTurnAdapter adapter,
        Kora.Application.Configuration.McpCapabilityPreferences? capabilities = null)
    {
        fixture.ProfileCatalogue.Status = Kora.Core.Providers.ProviderCatalogueStatus.Current;
        fixture.ProfilePreferences.Value = new(Kora.Core.Providers.ProviderService.Local, [Profile()]);
        return fixture.ConfiguredProfiles(adapter: adapter, capabilities: capabilities);
    }

    private static void MetadataSource(Fixture fixture)
    {
        var entry = DiscoveryEntry(1, "Untrusted name", active: false);
        fixture.DiscoveryEntries = new() { [entry.Authority.SessionId.Value] = entry };
        var request = new HostRequest(new(Guid.NewGuid()), entry.Authority.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        fixture.RemainingProjection = value => value with
        {
            Session = fixture.DiscoveryEntries[entry.Authority.SessionId.Value],
            Queue = new(entry.Authority.SessionId, entry.Authority.Generation, 0, []),
            Tasks = [new(new(request, new(1), HostTaskState.Unknown), new(1), "private diagnostic never projected", false, null)],
            OmittedTasks = 1,
            PendingQuestions = [new(new(request, new(Guid.Parse("10000000-0000-0000-0000-000000000005")), new(1)),
                new(1), QuestionStatus.Pending, QuestionKind.Text, null, DateTimeOffset.UnixEpoch.AddMinutes(2))],
            OmittedQuestions = 2,
        };
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task SessionMetadata_admits_then_reviews_then_discloses_one_exact_source_and_retains_only_in_caller(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        MetadataSource(f);
        var target = new SessionWorkspaceEntry(f.Session, null);
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        var reviews = 0;
        var receipt = await service.SubmitSessionMetadataAsync(target, new(Guid.Parse(MetadataSubject)), "What work and observed expiry?",
            origin, () => true, (review, _) =>
            {
                reviews++;
                f.RetainCalls.Should().Be(1);
                f.Task!.Task.State.Should().Be(HostTaskState.IntentRecorded);
                transport.Requests.Should().BeEmpty();
                review.Snapshot.Active.Should().BeFalse();
                review.Snapshot.OmittedQuestions.Should().Be(2);
                review.Snapshot.EarliestObservedQuestionExpiry.Should().Be(DateTimeOffset.UnixEpoch.AddMinutes(2));
                review.ExpiresAt.Should().Be(f.Time.GetUtcNow().Add(ModelToolProtocol.Deadline));
                review.Preview.Should().NotContain("private diagnostic");
                return Task.FromResult(SessionMetadataReview.Decision.Confirm);
            }, Token);
        reviews.Should().Be(1);
        receipt.Message.Request.SessionId.Should().Be(target.Authority.SessionId);
        receipt.Message.AssistantResponse.Should().NotBeNull();
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        f.RetainCalls.Should().Be(1);
        f.ExecutionStarts.Should().Be(1);
        transport.Requests.Should().HaveCount(2);
        transport.Requests.Should().OnlyContain(request => request.Context.ToolMode == ModelToolMode.SessionMetadata
            && request.Context.Tools.Count == 1 && request.Provenance.Request.SessionId == target.Authority.SessionId);
        var result = transport.Requests[1].Messages.OfType<ModelToolResultMessage>().Single();
        Encoding.UTF8.GetString(result.Result.AsSpan()).Should().Contain("earliestObservedQuestionExpiry")
            .And.Contain("omittedQuestions").And.NotContain("questionId").And.NotContain("private diagnostic");
        f.DiscoveryEntries![Guid.Parse(MetadataSubject)].Authority.IsActive.Should().BeFalse();
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("unknown-decision")]
    [InlineData("stale")]
    [InlineData("source-failure")]
    [InlineData("cancel-token")]
    [InlineData("disclosure-expired")]
    public async Task SessionMetadata_refusal_or_stale_preparation_retains_truthful_caller_terminal_without_execution(string change)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var receipt = await service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
            "Original question", RequestOrigin.LocalUi, () => true, (review, _) =>
            {
                if (change is "stale") { f.DiscoveryEntries![Guid.Parse(MetadataSubject)] = DiscoveryEntry(1, "Changed", false); }
                if (change is "source-failure") { throw new IOException("private source content"); }
                if (change is "cancel-token") { cancellation.Cancel(); }
                if (change is "disclosure-expired") { f.Time.Now = review.ExpiresAt!.Value; }
                return Task.FromResult(change is "cancel" ? SessionMetadataReview.Decision.Cancel
                    : change is "unknown-decision" ? (SessionMetadataReview.Decision)99 : SessionMetadataReview.Decision.Confirm);
            }, cancellation.Token);
        receipt.Message.Outcome.Should().Be(change is "cancel-token" ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.Denied);
        receipt.Message.AssistantResponse.Should().BeNull();
        transport.Requests.Should().BeEmpty();
        f.RetainCalls.Should().Be(1);
        f.ExecutionStarts.Should().Be(0);
        f.Messages.Should().NotContain(message => message.Contains("private source content", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SessionMetadata_unavailable_local_admission_reads_and_presents_no_cross_session_metadata()
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var reads = 0;
        f.RemainingProjection = value => { reads++; return value; };
        var host = f.ConfiguredProfiles(production: true);
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)), "Original",
            RequestOrigin.LocalUi, () => true, (_, _) => throw new InvalidOperationException("review must not occur"), Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
        reads.Should().Be(0);
        f.Adapter.Calls.Should().Be(0);
    }

    [Theory]
    [InlineData("rename")]
    [InlineData("privacy")]
    [InlineData("control")]
    [InlineData("omission")]
    public async Task SessionMetadata_continuation_changes_prevent_source_result_or_second_model_send(string change)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var projection = f.RemainingProjection!;
        var transport = new ToolTransport(MetadataGet, FinalAnswer)
        {
            AfterRequest = _ =>
            {
                if (change is "rename") { f.DiscoveryEntries![Guid.Parse(MetadataSubject)] = DiscoveryEntry(1, "Changed", false); }
                if (change is "privacy") { f.CanControl = false; }
                if (change is "control") { f.ControlRevision++; }
                if (change is "omission") { f.RemainingProjection = value => projection(value) with { OmittedQuestions = 3 }; }
            }
        };
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        try
        {
            var receipt = await service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)), "Original",
                RequestOrigin.LocalUi, () => true, (_, _) => Task.FromResult(SessionMetadataReview.Decision.Confirm), Token);
            receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
            receipt.Message.AssistantResponse.Should().BeNull();
        }
        catch (ConversationSubmissionUnconfirmedException)
        { change.Should().BeOneOf("privacy", "control"); }
        transport.Requests.Should().HaveCount(1);
        host.IsQuiescent.Should().BeTrue();
    }

    [Fact]
    public async Task SessionMetadata_joins_noncooperative_provider_before_releasing_cancelled_caller()
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var provider = new TaskCompletionSource<ModelToolTransportReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new ToolTransport { Pending = provider.Task, AfterRequest = _ => entered.SetResult() };
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var run = service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)), "Original",
            RequestOrigin.LocalUi, () => true, (_, _) => Task.FromResult(SessionMetadataReview.Decision.Confirm), cancellation.Token);
        await Task.WhenAny(run, entered.Task).WaitAsync(Token);
        entered.Task.IsCompleted.Should().BeTrue("provider admission must actually reach the coordinated provider barrier");
        cancellation.Cancel();
        run.IsCompleted.Should().BeFalse();
        host.IsQuiescent.Should().BeFalse();
        provider.SetResult(ToolTransport.Reply(transport.Requests.Single(), FinalAnswer));
        try
        {
            var receipt = await run;
            receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        }
        catch (ConversationSubmissionUnconfirmedException) { }
        host.IsQuiescent.Should().BeTrue();
        transport.Requests.Should().HaveCount(1);
    }

    [Fact]
    public async Task SessionMetadata_invocation_is_separate_one_use_and_rejects_foreign_inputs_without_reads_of_bodies()
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var current = true;
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => current);
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
        (await invocation.InvokeAsync(SessionMetadataTool.Id, "{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        await invocation.PrepareAsync("Original", Token);
        await invocation.Invoking(value => value.PrepareAsync("replacement", Token)).Should().ThrowAsync<InvalidOperationException>();
        (await invocation.ConfirmAsync(Token)).Should().BeTrue();
        (await invocation.ConfirmAsync(Token)).Should().BeFalse();
        (await invocation.InvokeAsync("sessions.list", "{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        (await invocation.InvokeAsync(SessionMetadataTool.Id, "{}", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        (await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Succeeded);
        (await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token)).Outcome.Should().Be(CapabilityOutcome.Denied);
        current = false;
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
        invocation.Dispose();
        (await invocation.ValidateAsync(Token)).Should().BeFalse();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("mode")]
    [InlineData("provider")]
    [InlineData("duplicate")]
    public async Task SessionMetadata_binding_rejects_foreign_host_mode_provider_or_reuse(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var host = f.Host;
        var turn = (await host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: fault is "mode" ? ModelToolMode.ReadOnly : ModelToolMode.SessionMetadata), Token)).Turn!;
        if (fault is "provider")
        {
            turn = new(turn.Owner, turn.Issuer, turn.Provenance with { Selection = ModelProviderSelection.CopilotCandidate },
                turn.Context, turn.Wire, turn.SessionGeneration, turn.TaskRevision, turn.ControlRevision, turn.Registration);
        }
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true);
        if (fault is "duplicate") { host.BindSessionMetadata(turn, invocation); }
        var called = fault is "owner" ? f.Qualified(ModelProviderSelection.OllamaCandidate) : host;
        Action bind = () => called.BindSessionMetadata(turn, invocation);
        bind.Should().Throw<InvalidOperationException>();
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task SessionMetadata_requires_bound_review_and_canonical_execution_before_provider_access()
    {
        using var f = new Fixture();
        using var root = f.Root();
        var turn = (await f.Host.AdmitAsync(ModelProviderSelection.OllamaCandidate,
            f.Context(toolMode: ModelToolMode.SessionMetadata), Token)).Turn!;
        var result = await f.Host.RunAsync(turn, Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Denied);
        result.Reason.Should().Be(ModelTurnReason.SessionNotAdmitted);
        f.Adapter.Calls.Should().Be(0);
        await using var missingHost = f.ConversationService(new TestAdmission(ModelTurnOutcome.Unavailable));
        await using var missingExecution = f.ConversationService(f.Host);
        foreach (var service in new[] { missingHost, missingExecution })
        {
            await service.Invoking(value => value.SubmitSessionMetadataAsync(new(f.Session, null),
                new(Guid.Parse(MetadataSubject)), "Original", RequestOrigin.LocalUi, () => true,
                (_, _) => throw new InvalidOperationException("No review permitted"), Token))
                .Should().ThrowAsync<InvalidOperationException>().WithMessage("*unavailable*");
        }
        f.RetainCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionMetadata_rename_intent_retires_only_the_exact_subject_before_mutation(bool exact)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true);
        await invocation.PrepareAsync("Original", Token);
        await workspace.Invoking(value => value.RenameAsync(exact ? new(Guid.Parse(MetadataSubject)) : new(Guid.NewGuid()),
            new(1), 0, new("Changed"), RequestOrigin.HostSystem, Token)).Should().ThrowAsync<InvalidOperationException>();
        (await invocation.ValidateAsync(Token)).Should().Be(!exact);
        if (exact)
        {
            await invocation.Invoking(value => value.PrepareAsync("replacement", Token)).Should().ThrowAsync<InvalidOperationException>();
            (await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token))
                .Outcome.Should().Be(CapabilityOutcome.Denied);
        }
        f.Adapter.Calls.Should().Be(0);
    }

    [Fact]
    public async Task SessionMetadata_unavailable_work_stays_unknown_through_confirmation_and_one_exact_result()
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        f.RemainingProjection = _ => throw new IOException("private work is unreadable");
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var audit = new MetadataCommitAudit { Read = _ => throw new InvalidOperationException("Unknown work has no ledger head to advance.") };
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true,
            callerLedger: new(f.Request, new(1), audit, HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Tool)));
        var review = await invocation.PrepareAsync("Original", Token);
        review.Snapshot.Availability.Should().Be(SessionWorkOverviewAvailability.ReadUnavailable);
        review.Snapshot.ObservedTaskCounts.Should().BeNull();
        (await invocation.ConfirmAsync(Token)).Should().BeTrue();
        await invocation.AdmitCallerCommitAsync(new(new(f.Request, new(1), 1, 2, f.Time.GetUtcNow(), "Original", null, null),
            new(f.Request, new(2), HostTaskState.DispatchRecorded)), Token);
        var result = await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token);
        result.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        result.SessionMetadata.Should().Be(review.Snapshot);
        result.SessionMetadata!.EarliestObservedQuestionExpiry.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionMetadata_passive_timeout_or_cancellation_physically_joins_noncooperative_exact_metadata_read(bool deadline)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var clock = new ManualTime { ExpectedDeadline = TimeSpan.FromSeconds(10) };
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken sourceToken = default;
        f.MetadataToken = value => sourceToken = value;
        f.BeforeRead = async () =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance, overviewTime: clock);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var read = workspace.ReadSessionMetadataAsync(new(Guid.Parse(MetadataSubject)), cancellation.Token);
        try
        {
            await entered.Task.WaitAsync(Token);
            if (deadline) { clock.FireDeadline(); }
            else { cancellation.Cancel(); }
            sourceToken.IsCancellationRequested.Should().BeTrue();
            read.IsCompleted.Should().BeFalse();
        }
        finally { release.TrySetResult(); }
        if (deadline) { await read.Invoking(async value => await value).Should().ThrowAsync<TimeoutException>(); }
        else { await read.Invoking(async value => await value).Should().ThrowAsync<OperationCanceledException>(); }
        f.RetainCalls.Should().Be(0);
        f.ExecutionStarts.Should().Be(0);
    }
}
