using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteConversationTests
{
    [Fact]
    public async Task ExecutionCommitsIssueOneSingleUseAuthorityCommitForOnlyTheExactReturnedReceipt()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        IConversationAuthorityCommitIssuer issuer = f.Store;
        var request = Fresh(f.Request.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var retained = await f.Store.RetainConversationMessageAsync(request, new(1), 1, "original", static () => true, f.Token);
        issuer.TakeAuthorityCommit(retained).Should().BeNull("only execution transitions issue a caller commit");

        var dispatched = await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token);
        var dispatchHead = AuthorityHead(f);
        issuer.TakeAuthorityCommit(dispatched with { }).Should().BeNull("an equal copy is not the returned receipt");
        var dispatch = issuer.TakeAuthorityCommit(dispatched);
        dispatch.Should().NotBeNull("rejecting a copy must not consume the authentic receipt");
        dispatch!.Request.Should().Be(request);
        dispatch.Generation.Should().Be(dispatched.Message.Generation);
        dispatch.Revision.Should().Be(2);
        dispatch.Sequence.Should().Be(dispatchHead);
        dispatch.Changes.Should().Equal(new ConversationCommitChange(ConversationCommitChangeKind.Message, request.RequestId.Value, 2),
            new ConversationCommitChange(ConversationCommitChangeKind.Task, request.TaskId.Value, 2));
        issuer.TakeAuthorityCommit(dispatched).Should().BeNull("a taken commit is never replayed");

        var completed = await f.Store.CompleteConversationExecutionAsync(request,
            new(ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded, provenance), static () => true, f.Token);
        var terminal = issuer.TakeAuthorityCommit(completed);
        terminal.Should().NotBeNull();
        terminal!.Revision.Should().Be(3);
        terminal.Sequence.Should().Be(AuthorityHead(f)).And.Be(dispatchHead + 1);
        terminal.Changes.Should().Equal(new ConversationCommitChange(ConversationCommitChangeKind.Message, request.RequestId.Value, 3),
            new ConversationCommitChange(ConversationCommitChangeKind.Task, request.TaskId.Value, 3));
        issuer.TakeAuthorityCommit(completed).Should().BeNull();

        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
        issuer = f.Store;
        issuer.TakeAuthorityCommit(completed).Should().BeNull("commits are never persisted or restored");
    }

    [Fact]
    public async Task ReplyDeliveryIssuesOneSingleUsePresentationCommitOnlyForTheExactWrittenMessage()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await FinishInitial(f);
        IConversationAuthorityCommitIssuer issuer = f.Store;
        var request = Fresh(f.Request.SessionId);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        await f.Store.RetainConversationMessageAsync(request, new(1), 1, "original", static () => true, f.Token);
        issuer.TakeAuthorityCommit(await f.Store.BeginConversationExecutionAsync(request, provenance, 1, static () => true, f.Token))
            .Should().NotBeNull();
        var completed = await f.Store.CompleteConversationExecutionAsync(request,
            new(ModelTurnOutcome.Succeeded, ModelTurnReason.ProviderOutcome, provenance, new("private answer", null)),
            static () => true, f.Token);
        issuer.TakeAuthorityCommit(completed).Should().NotBeNull();
        issuer.TakeDeliveryCommit(completed.Message).Should().BeNull("a terminal commit is not a delivery proof");

        var changed = completed.Message with { Body = "other" };
        await f.Store.Invoking(store => store.RecordDeliveryAsync(changed, ReplyDelivery.Suppressed, f.Token).AsTask())
            .Should().ThrowAsync<InvalidOperationException>();
        issuer.TakeDeliveryCommit(changed).Should().BeNull("a rejected write issues no proof");
        issuer.TakeDeliveryCommit(completed.Message).Should().BeNull();

        var before = AuthorityHead(f);
        await f.Store.RecordDeliveryAsync(completed.Message, ReplyDelivery.Suppressed, f.Token);
        issuer.TakeDeliveryCommit(completed.Message with { }).Should().BeNull("an equal copy is not the written message");
        var delivery = issuer.TakeDeliveryCommit(completed.Message);
        delivery.Should().NotBeNull();
        delivery!.Request.Should().Be(request);
        delivery.Generation.Should().Be(completed.Message.Generation);
        delivery.Revision.Should().Be(1);
        delivery.Sequence.Should().Be(AuthorityHead(f)).And.Be(before + 1);
        delivery.Changes.Should().Equal(new ConversationCommitChange(ConversationCommitChangeKind.Presentation, request.RequestId.Value, 1));
        issuer.TakeDeliveryCommit(completed.Message).Should().BeNull("a taken delivery proof is never replayed");
        issuer.TakeAuthorityCommit(completed).Should().BeNull();
    }

    private static long AuthorityHead(InteractionStorageFixture f)
    {
        using var connection = f.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT sequence FROM authority_head WHERE singleton=1;";
        return (long)command.ExecuteScalar()!;
    }
}
