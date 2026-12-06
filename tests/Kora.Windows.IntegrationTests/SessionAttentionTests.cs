using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionAttentionTests
{
    [Theory]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.UnregisteredModel, "request failed")]
    [InlineData(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, "request cancelled")]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.HostInterrupted, "outcome uncertain")]
    public async Task BackgroundTerminalAttentionDoesNotClaimAnAnswerWithoutAGenuineReply(
        ModelTurnOutcome outcome, ModelTurnReason reason, string expected)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var background = f.Request.SessionId;
            var request = new HostRequest(new(Guid.NewGuid()), background, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            Kora.Core.Conversation.ConversationSubmissionReceipt receipt;
            using (var activity = HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request))
            {
                await f.Store.RetainConversationMessageAsync(request, new(1), 1, "Owned background request", static () => true, f.Token);
                receipt = await f.Store.CompleteConversationSubmissionAsync(request, outcome, reason, static () => true, f.Token);
            }
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            try
            {
                await model.RefreshAsync();
                await model.OpenAsync(model.Sessions.Single(entry => entry.Authority.SessionId == f.Request.SessionId));
                model.MarkAttention(background, SessionsViewModel.CompletionAttention(new(receipt, null)));
                model.AttentionSummary.Should().Contain(expected).And.NotContain("answer ready");
                model.MarkAttention(background, SessionsViewModel.CompletionAttention(new(null, new IOException("Unconfirmed owned result"))));
                model.AttentionSummary.Should().Contain("outcome uncertain").And.NotContain("answer ready");
            }
            finally { model.Close(); }
        });
    }

    [Fact]
    public async Task Other_session_attention_opens_that_session_and_clears_only_its_reply()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var first = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var second = f.Request.SessionId;
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            try
            {
                await model.RefreshAsync();
                var firstEntry = model.Sessions.Single(row => row.Authority.SessionId == first);
                var secondEntry = model.Sessions.Single(row => row.Authority.SessionId == second);
                await model.OpenAsync(firstEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse();

                model.MarkAttention(second, SessionAttentionReason.Reply);
                model.MarkAttention(second, SessionAttentionReason.Question);
                model.NeedsAttention(second).Should().BeTrue();
                model.AttentionSummary.Should().Contain("Test conversation:").And.Contain("question waiting").And.Contain("answer ready");

                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord.Should().Be(secondEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse("the open session is not another session");

                await model.OpenAsync(firstEntry);
                model.NeedsAttention(second).Should().BeTrue("opening clears the finished reply, not a waiting question");
                model.ClearAttention(second, SessionAttentionReason.Question);
                model.NeedsAttention(second).Should().BeFalse();
                model.AttentionSummary.Should().BeEmpty();

                model.MarkAttention(second, SessionAttentionReason.Approval);
                model.ListSearchKind = Kora.Core.Storage.SessionListSearchKind.ExactId;
                model.ListQuery = first.Value.ToString("D");
                await model.SearchListAsync();
                model.Sessions.Should().ContainSingle().Which.Authority.SessionId.Should().Be(first);
                model.AttentionSummary.Should().Contain("Test conversation: approval waiting");
                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(second);
                model.HasBlockingQuestion.Should().BeTrue("opening filtered-out attention cannot consume its approval");
            }
            finally { model.Close(); }
        });
    }
}
