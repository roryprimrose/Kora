using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;

using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Tools;
using Kora.Core.Dependencies;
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

    private sealed class MetadataCommitIssuer : IConversationAuthorityCommitIssuer
    {
        private readonly ConditionalWeakTable<ConversationSubmissionReceipt, ConversationAuthorityCommit> issued = new();
        private readonly ConditionalWeakTable<ConversationMessage, ConversationAuthorityCommit> deliveries = new();
        internal int Takes { get; private set; }
        internal int DeliveryTakes { get; private set; }
        internal void Issue(ConversationSubmissionReceipt receipt, ConversationAuthorityCommit commit) => issued.AddOrUpdate(receipt, commit);
        internal void IssueDelivery(ConversationMessage message, ConversationAuthorityCommit commit) => deliveries.AddOrUpdate(message, commit);
        public ConversationAuthorityCommit? TakeAuthorityCommit(ConversationSubmissionReceipt receipt)
        {
            Takes++;
            return issued.TryGetValue(receipt, out var commit) && issued.Remove(receipt) ? commit : null;
        }

        public ConversationAuthorityCommit? TakeDeliveryCommit(ConversationMessage message)
        {
            DeliveryTakes++;
            return deliveries.TryGetValue(message, out var commit) && deliveries.Remove(message) ? commit : null;
        }
    }

    /// <summary>
    /// The fake store issues one single-use commit per returned receipt and per recorded reply delivery, at its
    /// modelled authority head; every delivery record takes one authority sequence, as the real store's does.
    /// </summary>
    private sealed partial class Fixture : IConversationAuthorityCommitIssuer
    {
        private readonly MetadataCommitIssuer authorityCommits = new();
        private int issuedDeliveries;
        internal int AuthorityCommitTakes => authorityCommits.Takes;
        internal int DeliveryCommitTakes { get; private set; }
        internal long AuthorityHead => 1 + ExecutionStarts + ExecutionCompletions + Deliveries.Count;
        internal bool WithholdAuthorityCommits { get; set; }
        internal Func<ConversationAuthorityCommit, ConversationAuthorityCommit?>? DeliveryCommitShape { get; set; }

        private ConversationSubmissionReceipt IssueAuthorityCommit(ConversationSubmissionReceipt receipt, bool settled = false)
        {
            if (WithholdAuthorityCommits) { return receipt; }
            var request = receipt.Message.Request;
            var revision = checked((int)receipt.Message.Revision);
            ImmutableArray<ConversationCommitChange> changes =
            [
                new(ConversationCommitChangeKind.Message, request.RequestId.Value, revision),
                new(ConversationCommitChangeKind.Task, receipt.Task.Request.TaskId.Value, receipt.Task.Revision.Value),
            ];
            if (settled) { changes = changes.Add(new(ConversationCommitChangeKind.AttemptSettlement, request.RequestId.Value, 1)); }
            authorityCommits.Issue(receipt, new(request, receipt.Message.Generation, revision, AuthorityHead, changes));
            return receipt;
        }

        public ConversationAuthorityCommit? TakeAuthorityCommit(ConversationSubmissionReceipt receipt) =>
            authorityCommits.TakeAuthorityCommit(receipt);

        // The shared delivery fake records no message, so each newly recorded delivery issues one commit when taken.
        public ConversationAuthorityCommit? TakeDeliveryCommit(ConversationMessage message)
        {
            DeliveryCommitTakes++;
            if (Deliveries.Count <= issuedDeliveries) { return null; }
            issuedDeliveries = Deliveries.Count;
            var commit = new ConversationAuthorityCommit(message.Request, message.Generation, 1, AuthorityHead,
                [new(ConversationCommitChangeKind.Presentation, message.Request.RequestId.Value, 1)]);
            return DeliveryCommitShape is { } shape ? shape(commit) : commit;
        }
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task SessionMetadata_exact_own_dispatch_and_terminal_commits_preserve_native_order_and_voice_success(RequestOrigin origin)
    {
        using var f = new Fixture(origin);
        using var root = f.Root();
        MetadataSource(f);
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        // No audit reader exists: caller progress is proven only by the store's own post-commit receipts.
        await using var service = f.ConversationService(host, execution: host);
        var receipt = await service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
            "Original", origin, () => true, (_, _) =>
            {
                f.ExecutionStarts.Should().Be(0, "native and voice review remain before dispatch");
                transport.Requests.Should().BeEmpty();
                return Task.FromResult(SessionMetadataReview.Decision.Confirm);
            }, Token);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.Request.Origin.Should().Be(origin);
        f.AuthorityCommitTakes.Should().Be(2);
        transport.Requests.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("intervening")]
    public async Task SessionMetadata_caller_commit_without_exact_store_receipt_or_with_intervening_change_discloses_nothing(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        var projection = f.RemainingProjection!;
        if (fault is "intervening") { f.RemainingProjection = value => projection(value) with { AuthorityRevision = f.AuthorityHead + 1 }; }
        f.WithholdAuthorityCommits = fault is "missing";
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        await service.Invoking(value => value.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
                "Original", RequestOrigin.LocalUi, () => true, (_, _) => Task.FromResult(SessionMetadataReview.Decision.Confirm), Token))
            .Should().ThrowExactlyAsync<ConversationSubmissionUnconfirmedException>();
        transport.Requests.Should().NotContain(request => request.Messages.OfType<ModelToolResultMessage>().Any());
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("success")]
    [InlineData("failed-write")]
    [InlineData("failed-write-moved-head")]
    [InlineData("missing-proof")]
    [InlineData("unrelated-sequence")]
    [InlineData("unrelated-after-delivery")]
    [InlineData("access-loss-during-delivery")]
    [InlineData("content-change-during-delivery")]
    public async Task SessionMetadata_bound_voice_reply_delivery_advances_only_by_its_exact_proof_and_keeps_final_readback(string fault)
    {
        using var f = new Fixture(RequestOrigin.ActivatedVoice);
        using var root = f.Root();
        MetadataSource(f);
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value =>
        {
            var delivered = f.Deliveries.Count > 0;
            if (fault is "access-loss-during-delivery" && delivered) { f.CanControl = false; }
            var moved = fault is "unrelated-after-delivery" && delivered
                || fault is "failed-write-moved-head" && f.DeliveryCommitTakes > 0;
            return projection(value) with
            {
                AuthorityRevision = f.AuthorityHead + (moved ? 1 : 0),
                OmittedQuestions = fault is "content-change-during-delivery" && delivered ? 3 : 2,
            };
        };
        if (fault is "failed-write" or "failed-write-moved-head") { f.DeliveryFault = new IOException("Delivery unavailable"); }
        if (fault is "missing-proof") { f.DeliveryCommitShape = _ => null; }
        if (fault is "unrelated-sequence") { f.DeliveryCommitShape = commit => commit with { Sequence = commit.Sequence + 1 }; }
        var transport = new ToolTransport(MetadataGet, FinalAnswer);
        await using var loop = CreateLoop(f, transport);
        var host = MetadataHost(f, loop);
        await using var service = f.ConversationService(host, execution: host);
        service.BindTaskResponseOutput((_, _) => throw new InvalidOperationException("No output review."), () => true);
        var submit = () => service.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
            "Original", RequestOrigin.ActivatedVoice, () => true, (_, _) => Task.FromResult(SessionMetadataReview.Decision.Confirm), Token);
        if (fault is "success" or "failed-write")
        {
            (await submit()).Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
            f.Deliveries.Should().Equal(fault is "success" ? [ReplyDelivery.Suppressed] : []);
        }
        else
        {
            await submit.Should().ThrowExactlyAsync<ConversationSubmissionUnconfirmedException>();
            f.Deliveries.Should().HaveCount(fault is "failed-write-moved-head" ? 0 : 1);
        }
        f.AuthorityCommitTakes.Should().Be(2);
        f.DeliveryCommitTakes.Should().Be(1, "any delivery proof is consumed once, even after a failed write");
        transport.Requests.Should().HaveCount(2);
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("settled")]
    [InlineData("no-ledger")]
    [InlineData("unconfirmed")]
    [InlineData("receipt-request")]
    [InlineData("task-request")]
    [InlineData("generation")]
    [InlineData("message-revision")]
    [InlineData("task-revision")]
    [InlineData("missing")]
    [InlineData("copied-receipt")]
    [InlineData("replayed")]
    [InlineData("commit-task")]
    [InlineData("commit-session")]
    [InlineData("commit-generation")]
    [InlineData("commit-revision")]
    [InlineData("commit-sequence")]
    [InlineData("changes-default")]
    [InlineData("changes-extra")]
    [InlineData("settlement-at-dispatch")]
    [InlineData("message-change-id")]
    [InlineData("message-change-revision")]
    [InlineData("task-change-kind")]
    [InlineData("task-change-id")]
    [InlineData("intervening")]
    [InlineData("work-unavailable")]
    [InlineData("source-change")]
    [InlineData("access-change")]
    [InlineData("retire-before")]
    [InlineData("retire-during-read")]
    [InlineData("change-during-read")]
    public async Task SessionMetadata_own_commit_requires_exact_store_receipt_and_unchanged_frozen_source(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        long head = 1;
        var current = true;
        var omitted = 2;
        Action? onRead = null;
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value =>
        {
            onRead?.Invoke();
            return projection(value) with { AuthorityRevision = head, OmittedQuestions = omitted };
        };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var caller = HostRequest.Create(RequestOrigin.LocalUi);
        var issuer = new MetadataCommitIssuer();
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => current,
            callerLedger: fault is "no-ledger" ? null : new(caller, new(1), issuer));
        var review = await invocation.PrepareAsync("Original", Token);
        if (fault is not "unconfirmed") { (await invocation.ConfirmAsync(Token)).Should().BeTrue(); }
        head = fault is "intervening" ? 3 : 2;
        if (fault is "work-unavailable") { f.RemainingProjection = _ => throw new IOException("Unavailable"); }
        if (fault is "retire-before") { current = false; }
        if (fault is "source-change") { f.DiscoveryEntries![Guid.Parse(MetadataSubject)] = DiscoveryEntry(1, "Changed", false); }
        if (fault is "access-change") { f.CanControl = false; }
        if (fault is "retire-during-read") { onRead = () => current = false; }
        if (fault is "change-during-read") { onRead = () => omitted = 3; }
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
        ConversationCommitChange message = new(ConversationCommitChangeKind.Message, caller.RequestId.Value, 2);
        ConversationCommitChange task = new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 2);
        var commit = new ConversationAuthorityCommit(caller, new(1), 2, 2, [message, task]);
        commit = fault switch
        {
            "commit-task" => commit with { Request = new(caller.RequestId, caller.SessionId, new(Guid.NewGuid()), caller.Origin) },
            "commit-session" => commit with { Request = f.Request },
            "commit-generation" => commit with { Generation = new(2) },
            "commit-revision" => commit with { Revision = 3 },
            "commit-sequence" => commit with { Sequence = 3 },
            "changes-default" => commit with { Changes = default },
            "changes-extra" => commit with { Changes = [message, task, new(ConversationCommitChangeKind.Task, Guid.NewGuid(), 1)] },
            "settlement-at-dispatch" => commit with { Changes = [message, task,
                new(ConversationCommitChangeKind.AttemptSettlement, caller.RequestId.Value, 1)] },
            "message-change-id" => commit with { Changes = [message with { Id = Guid.NewGuid() }, task] },
            "message-change-revision" => commit with { Changes = [message with { Revision = 3 }, task] },
            "task-change-kind" => commit with { Changes = [message, task with { Kind = ConversationCommitChangeKind.Unknown }] },
            "task-change-id" => commit with { Changes = [message, task with { Id = Guid.NewGuid() }] },
            _ => commit,
        };
        if (fault is not "missing") { issuer.Issue(receipt, commit); }
        if (fault is "replayed") { issuer.TakeAuthorityCommit(receipt).Should().NotBeNull(); }
        var presented = fault is "copied-receipt" ? receipt with { Message = receipt.Message with { } } : receipt;
        if (fault is "valid" or "settled" or "no-ledger")
        {
            await invocation.AdmitCallerCommitAsync(presented, Token);
            (await invocation.ValidateAsync(Token)).Should().Be(fault is not "no-ledger", "only an exact store commit advances the head");
            if (fault is "no-ledger")
            {
                await invocation.AdmitDeliveryCommitAsync(issuer, presented.Message, written: true, Token);
                issuer.DeliveryTakes.Should().Be(0, "a route without a caller ledger has no frozen head to advance");
                return;
            }
            var disclosed = await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token);
            disclosed.SessionMetadata.Should().BeSameAs(review.Snapshot, "own commits cannot replace the reviewed data");
            head = 3;
            var terminal = receipt with { Message = receipt.Message with { Revision = 3 },
                Task = new(caller, new(3), HostTaskState.Succeeded) };
            ConversationCommitChange[] own = [message with { Revision = 3 }, task with { Revision = 3 }];
            issuer.Issue(terminal, new(caller, new(1), 3, 3, fault is "settled"
                ? [.. own, new(ConversationCommitChangeKind.AttemptSettlement, caller.RequestId.Value, 1)] : [.. own]));
            await invocation.AdmitCallerCommitAsync(terminal, Token);
            (await invocation.ValidateAsync(Token)).Should().BeTrue();
            await invocation.Invoking(value => value.AdmitCallerCommitAsync(terminal, Token)).Should().ThrowAsync<InvalidDataException>();
            issuer.Takes.Should().Be(2);
        }
        else
        {
            await invocation.Invoking(value => value.AdmitCallerCommitAsync(presented, Token)).Should().ThrowAsync<Exception>();
            var disclose = () => invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token).AsTask();
            if (fault is "access-change") { await disclose.Should().ThrowAsync<InvalidOperationException>("lost access reads nothing"); }
            else { (await disclose()).Outcome.Should().Be(CapabilityOutcome.Denied); }
        }
    }

    [Fact]
    public async Task SessionMetadata_settled_terminal_rejects_settlement_for_another_request()
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        long head = 1;
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value => projection(value) with { AuthorityRevision = head };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var caller = HostRequest.Create(RequestOrigin.LocalUi);
        var issuer = new MetadataCommitIssuer();
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true,
            callerLedger: new(caller, new(1), issuer));
        await invocation.PrepareAsync("Original", Token);
        (await invocation.ConfirmAsync(Token)).Should().BeTrue();
        head = 2;
        var dispatch = new ConversationSubmissionReceipt(new(caller, new(1), 1, 2, f.Time.GetUtcNow(), "Original", null, null),
            new(caller, new(2), HostTaskState.DispatchRecorded));
        issuer.Issue(dispatch, new(caller, new(1), 2, 2, [new(ConversationCommitChangeKind.Message, caller.RequestId.Value, 2),
            new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 2)]));
        await invocation.AdmitCallerCommitAsync(dispatch, Token);
        head = 3;
        var terminal = dispatch with { Message = dispatch.Message with { Revision = 3 }, Task = new(caller, new(3), HostTaskState.Succeeded) };
        issuer.Issue(terminal, new(caller, new(1), 3, 3, [new(ConversationCommitChangeKind.Message, caller.RequestId.Value, 3),
            new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 3),
            new(ConversationCommitChangeKind.AttemptSettlement, Guid.NewGuid(), 1)]));
        await invocation.Invoking(value => value.AdmitCallerCommitAsync(terminal, Token)).Should().ThrowAsync<InvalidOperationException>();
        (await invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token)).Outcome
            .Should().Be(CapabilityOutcome.Denied);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("not-written")]
    [InlineData("before-terminal")]
    [InlineData("copied-message")]
    [InlineData("other-writer")]
    [InlineData("missing")]
    [InlineData("commit-request")]
    [InlineData("commit-generation")]
    [InlineData("commit-revision")]
    [InlineData("commit-sequence")]
    [InlineData("changes-default")]
    [InlineData("change-kind")]
    [InlineData("change-id")]
    [InlineData("change-revision")]
    [InlineData("changes-extra")]
    [InlineData("unrelated-head")]
    [InlineData("access-loss")]
    public async Task SessionMetadata_reply_delivery_proof_binds_the_exact_terminal_message_issuer_and_first_presentation(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        MetadataSource(f);
        long head = 1;
        var projection = f.RemainingProjection!;
        f.RemainingProjection = value => projection(value) with { AuthorityRevision = head };
        var workspace = new SessionWorkspaceService(f, new(f), f, NullLogger<SessionWorkspaceService>.Instance);
        var caller = HostRequest.Create(RequestOrigin.ActivatedVoice);
        var issuer = new MetadataCommitIssuer();
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true,
            callerLedger: new(caller, new(1), issuer));
        await invocation.PrepareAsync("Original", Token);
        (await invocation.ConfirmAsync(Token)).Should().BeTrue();
        head = 2;
        var dispatch = new ConversationSubmissionReceipt(new(caller, new(1), 1, 2, f.Time.GetUtcNow(), "Original", null, null),
            new(caller, new(2), HostTaskState.DispatchRecorded));
        issuer.Issue(dispatch, new(caller, new(1), 2, 2, [new(ConversationCommitChangeKind.Message, caller.RequestId.Value, 2),
            new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 2)]));
        await invocation.AdmitCallerCommitAsync(dispatch, Token);
        var terminal = dispatch with { Message = dispatch.Message with { Revision = 3 }, Task = new(caller, new(3), HostTaskState.Succeeded) };
        if (fault is not "before-terminal")
        {
            head = 3;
            issuer.Issue(terminal, new(caller, new(1), 3, 3, [new(ConversationCommitChangeKind.Message, caller.RequestId.Value, 3),
                new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 3)]));
            await invocation.AdmitCallerCommitAsync(terminal, Token);
        }
        head = fault is "unrelated-head" ? 5 : 4;
        if (fault is "access-loss") { f.CanControl = false; }
        ConversationCommitChange presentation = new(ConversationCommitChangeKind.Presentation, caller.RequestId.Value, 1);
        var commit = new ConversationAuthorityCommit(caller, new(1), 1, fault is "before-terminal" ? 3 : 4, [presentation]);
        commit = fault switch
        {
            "commit-request" => commit with { Request = f.Request },
            "commit-generation" => commit with { Generation = new(2) },
            "commit-revision" => commit with { Revision = 2 },
            "commit-sequence" => commit with { Sequence = 5 },
            "changes-default" => commit with { Changes = default },
            "change-kind" => commit with { Changes = [presentation with { Kind = ConversationCommitChangeKind.Message }] },
            "change-id" => commit with { Changes = [presentation with { Id = Guid.NewGuid() }] },
            "change-revision" => commit with { Changes = [presentation with { Revision = 2 }] },
            "changes-extra" => commit with { Changes = [presentation, new(ConversationCommitChangeKind.Task, caller.TaskId.Value, 4)] },
            _ => commit,
        };
        var message = fault is "copied-message" ? terminal.Message with { } : terminal.Message;
        if (fault is not "missing") { issuer.IssueDelivery(message, commit); }
        object writer = fault is "other-writer" ? new MetadataCommitIssuer() : issuer;
        var disclose = () => invocation.InvokeAsync(SessionMetadataTool.Id, $$"""{"id":"{{MetadataSubject}}"}""", Token).AsTask();
        if (fault is "valid")
        {
            await invocation.AdmitDeliveryCommitAsync(writer, message, written: true, Token);
            (await invocation.ValidateAsync(Token)).Should().BeTrue("the exact own delivery proof advanced the head once");
            issuer.IssueDelivery(message, commit with { Sequence = 5 });
            head = 5;
            await invocation.Invoking(value => value.AdmitDeliveryCommitAsync(writer, message, written: true, Token))
                .Should().ThrowAsync<InvalidDataException>("one delivery may follow the terminal");
            (await disclose()).Outcome.Should().Be(CapabilityOutcome.Denied);
        }
        else if (fault is "not-written")
        {
            await invocation.AdmitDeliveryCommitAsync(writer, message, written: false, Token);
            issuer.TakeDeliveryCommit(message).Should().BeNull("a failed write's proof is consumed and never reused");
            (await invocation.ValidateAsync(Token)).Should().BeFalse("an unproven head movement still fails readback");
        }
        else
        {
            await invocation.Invoking(value => value.AdmitDeliveryCommitAsync(writer, message, written: true, Token))
                .Should().ThrowAsync<Exception>();
            if (fault is "access-loss") { await disclose.Should().ThrowAsync<InvalidOperationException>("lost access reads nothing"); }
            else { (await disclose()).Outcome.Should().Be(CapabilityOutcome.Denied); }
        }
        issuer.DeliveryTakes.Should().BeGreaterThanOrEqualTo(1);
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
            AuthorityRevision = fixture.AuthorityHead,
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
        // Every change also fails the caller's own terminal commit boundary, as the audited native store did before.
        await service.Invoking(value => value.SubmitSessionMetadataAsync(new(f.Session, null), new(Guid.Parse(MetadataSubject)),
                "Original", RequestOrigin.LocalUi, () => true, (_, _) => Task.FromResult(SessionMetadataReview.Decision.Confirm), Token))
            .Should().ThrowExactlyAsync<ConversationSubmissionUnconfirmedException>();
        transport.Requests.Should().HaveCount(1);
        transport.Requests.Should().NotContain(request => request.Messages.OfType<ModelToolResultMessage>().Any());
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
        var issuer = new MetadataCommitIssuer();
        using var invocation = new SessionMetadataInvocation(workspace, new(Guid.Parse(MetadataSubject)), () => true,
            callerLedger: new(f.Request, new(1), issuer));
        var review = await invocation.PrepareAsync("Original", Token);
        review.Snapshot.Availability.Should().Be(SessionWorkOverviewAvailability.ReadUnavailable);
        review.Snapshot.ObservedTaskCounts.Should().BeNull();
        (await invocation.ConfirmAsync(Token)).Should().BeTrue();
        await invocation.AdmitCallerCommitAsync(new(new(f.Request, new(1), 1, 2, f.Time.GetUtcNow(), "Original", null, null),
            new(f.Request, new(2), HostTaskState.DispatchRecorded)), Token);
        issuer.Takes.Should().Be(0, "unknown work has no frozen head to advance");
        await invocation.AdmitDeliveryCommitAsync(issuer, new(f.Request, new(1), 1, 3, f.Time.GetUtcNow(), "Original", null, null),
            written: true, Token);
        issuer.DeliveryTakes.Should().Be(0);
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
