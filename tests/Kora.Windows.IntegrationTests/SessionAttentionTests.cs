using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;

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
    [InlineData("current")]
    [InlineData("unrelated")]
    [InlineData("same-session-notice")]
    [InlineData("expired")]
    [InlineData("replaced")]
    [InlineData("selection")]
    [InlineData("access")]
    public async Task CapturedLiveRequestHasPriorityAndCannotRetargetOrApprove(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var original = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var reply = f.Request.SessionId;
            f.Request = InteractionStorageFixture.NewRequest();
            await f.AdmitAsync(newSession: true);
            var question = f.Request.SessionId;
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var model = CreateModel(f, access);
            var live = true;
            model.BindPendingRequestCapture(session => session == question ? () => live : null);
            try
            {
                await model.RefreshAsync();
                await model.OpenAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
                model.MarkAttention(reply, SessionAttentionReason.Reply);
                model.MarkAttention(question, SessionAttentionReason.Approval);
                var audits = f.Count("security_audit_events");
                var grants = await f.Store.ReadGrantsAsync(f.Token);
                var navigate = model.CapturePendingRequestNavigation(static () => true, RequestOrigin.ActivatedVoice);
                if (boundary is "expired") { live = false; }
                if (boundary is "replaced")
                {
                    model.ClearAttention(question, SessionAttentionReason.Approval);
                    model.MarkAttention(question, SessionAttentionReason.Approval);
                }
                if (boundary is "selection")
                { await model.OpenAsync(model.Sessions.Single(row => row.Authority.SessionId == reply)); }
                if (boundary is "access") { access.CanControl = false; }
                if (boundary is "unrelated") { model.MarkAttention(reply, SessionAttentionReason.Failed); }
                if (boundary is "same-session-notice") { model.MarkAttention(question, SessionAttentionReason.Reply); }
                (await navigate()).Should().Be(boundary is "current" or "unrelated" or "same-session-notice");
                if (boundary is "current" or "unrelated" or "same-session-notice")
                {
                    model.SelectedSessionRecord!.Authority.SessionId.Should().Be(question);
                    model.HasBlockingQuestion.Should().BeTrue("navigation cannot consume an approval");
                    model.NeedsAttention(reply).Should().BeTrue("a completion must not take the blocking request's turn");
                }
                else { model.SelectedSessionRecord!.Authority.SessionId.Should().NotBe(question); }
                f.Count("security_audit_events").Should().Be(audits);
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEquivalentTo(grants);
                access.CanControl = true;
                await model.OpenAsync(model.Sessions.Single(row => row.Authority.SessionId == original));
            }
            finally { model.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SessionsStopAllRetainsItsJoinAfterClosingWithoutRestoringPrivateResults(bool fails)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access { CanControl = false };
            var model = CreateModel(f, access);
            var joined = new TaskCompletionSource<AllWorkStopResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Func<bool>? original = null;
            model.BindStopAll((current, _) => { original = current; return joined.Task; });
            var window = new ChatTestWindow(model);
            window.ShowActivity();
            try
            {
                model.CanStopAll.Should().BeFalse();
                access.CanControl = true;
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions[0]);
                original.Should().BeNull("passive session inspection never stops work");
                var button = window.FindControl<Button>("StopAllSubmittedWork")!;
                var buttonPeer = ControlAutomationPeer.CreatePeerForElement(button)!;
                buttonPeer.GetName().Should().Be("Stop all work in every conversation");
                buttonPeer.GetHelpText().Should().Contain("all conversations").And.Contain("Nothing stops until you confirm");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var stopping = model.StopAllOperation;
                original!().Should().BeTrue();
                window.Close();
                original().Should().BeFalse();
                stopping.IsCompleted.Should().BeFalse("withdrawing UI is not resource quiescence");
                if (fails) { joined.SetException(new IOException("Synthetic physical join failure.")); }
                else { joined.SetResult(new(AllWorkStopResult.OutcomeKind.Completed)); }
                await stopping;
                model.StopAllResult.Should().BeNull();
                model.StopAllStatus.Should().BeEmpty();
                model.CanStopAll.Should().BeFalse();
            }
            finally
            {
                joined.TrySetResult(new(AllWorkStopResult.OutcomeKind.Cancelled));
                await model.StopAllOperation;
                window.Close();
                model.Close();
            }
        });
    }

    private static SessionsViewModel CreateModel(InteractionStorageFixture fixture, WindowsSqliteSessionWorkspaceTests.Access access)
    {
        var sink = new WindowsSqliteEvidenceSink(fixture.Paths);
        sink.Initialize();
        return new(WindowsSqliteSessionWorkspaceTests.Service(fixture, access),
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, fixture.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance);
    }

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
            model.BindPendingRequestCapture(_ => static () => true);
            try
            {
                await model.RefreshAsync();
                var firstEntry = model.Sessions.Single(row => row.Authority.SessionId == first);
                var secondEntry = model.Sessions.Single(row => row.Authority.SessionId == second);
                await model.OpenAsync(firstEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse();

                model.MarkAttention(second, SessionAttentionReason.Reply);
                model.MarkAttention(second, SessionAttentionReason.Question);
                model.AttentionSessionCount.Should().Be(1);
                model.AttentionOnly = true;
                model.Sessions.Should().ContainSingle().Which.Should().Be(secondEntry);
                model.AttentionOnly = false;
                model.NeedsAttention(second).Should().BeTrue();
                model.AttentionSummary.Should().Contain("Test conversation:").And.Contain("question waiting").And.Contain("answer ready");

                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord.Should().Be(secondEntry);
                model.HasOtherSessionsNeedingAttention.Should().BeFalse("the open session is not another session");
                model.AttentionSessionCount.Should().Be(1, "opening the session does not answer a question");

                await model.OpenAsync(firstEntry);
                model.NeedsAttention(second).Should().BeTrue("opening clears the finished reply, not a waiting question");
                model.ClearAttention(second, SessionAttentionReason.Question);
                model.AttentionSessionCount.Should().Be(0);
                model.NeedsAttention(second).Should().BeFalse();
                model.AttentionSummary.Should().BeEmpty();

                model.MarkAttention(second, SessionAttentionReason.Approval);
                model.ListSearchKind = Kora.Core.Storage.SessionListSearchKind.ExactId;
                model.ListQuery = first.Value.ToString("D");
                await model.SearchListAsync();
                model.Sessions.Should().ContainSingle().Which.Authority.SessionId.Should().Be(first);
                model.AttentionSummary.Should().Contain("Test conversation: permission needed");
                await model.OpenNextAttentionAsync();
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(second);
                model.HasBlockingQuestion.Should().BeTrue("opening filtered-out attention cannot consume its approval");
            }
            finally { model.Close(); }
        });
    }
}
