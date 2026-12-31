using System.Text.Json;

using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public Task RetentionBoundViewportConfirmsOnlyTheDisplayedReplyAfterSwitchingSessions() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var earlier = await WindowsSqliteAnswerReviewTests.Answer(f, f.Request.SessionId, "earlier reply");
            await using var composed = new Composition(f);
            var second = await composed.Workspace.CreateAsync(new("Second conversation"), RequestOrigin.LocalUi, f.Token);
            var answer = await WindowsSqliteAnswerReviewTests.Answer(f, second.Authority.SessionId, "visible reply");
            await using var admission = new DiagnosticRetentionAdmission(f.Store, f.Store, new(f.Tasks));
            var configuration = new SessionRetentionConfigurationService(new LocalSessionRetentionPreferences(f.Paths),
                new(), admission, composed.Audit);
            configuration.Observe();
            await using var retention = new SessionRetentionService(f.Store, configuration, composed.Access,
                new AvaloniaUiDispatcher(), f.Time, NullLogger<SessionRetentionService>.Instance);
            composed.Workspace.BindRetention(retention);
            var model = composed.Model;
            await model.RefreshAsync();
            var first = model.Sessions.Single(row => row.Authority.SessionId == f.Request.SessionId);
            await model.OpenAsync(first);
            await model.OpenAsync(second);
            model.UnseenOutput.Should().Be(answer.Request.RequestId);
            var before = WindowsSqliteConversationTests.AuditText(f);
            model.ObserveVisibleOutput(earlier, static () => true);
            await model.OutputVisibilityOperation;
            var window = ReadingWindow(new SessionInteractionView { DataContext = model });
            try
            {
                window.Show();
                window.Activate();
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                AssertOnlyOutputVisibilityAdded(f, before, answer);
                model.Status.Should().NotContain("couldn't confirm that this reply was shown");
                model.ProjectSessionRow(second).HasUnseenOutput.Should().BeFalse();
                model.ProjectSessionRow(first).HasUnseenOutput.Should().BeTrue();
                using var root = HostActivity.BeginRoot(answer.Request, HostActivityLayer.Desktop, HostOperation.Presentation);
                (await composed.Workspace.MarkOutputVisibleAsync(second, answer, static () => true, f.Token)).Should().BeFalse();
                AssertOnlyOutputVisibilityAdded(f, before, answer);
                var remaining = await f.Store.ReadUnseenOutputsAsync(f.Token);
                remaining.Should().ContainSingle();
                remaining[f.Request.SessionId].Should().Be(earlier.Request.RequestId);
            }
            finally
            {
                model.Close();
                await model.JoinStoreWorkAsync();
                window.Close();
            }
        });

    [Fact]
    public Task EmptyPreviewDoesNotRetryAFailedReplyAcknowledgment() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            var checkpoint = new InteractionTransactionCheckpoint();
            f.Reopen(checkpoint);
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var answer = await WindowsSqliteAnswerReviewTests.Answer(f, f.Request.SessionId, "visible reply");
            await using var composed = new Composition(f);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.OpenAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = ReadingWindow(view);
            try
            {
                checkpoint.Commit = static (_, _) => throw new IOException("Visibility write failed.");
                window.Show();
                window.Activate();
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                model.Status.Should().Contain("couldn't confirm that this reply was shown");
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                var failed = model.OutputVisibilityOperation;
                checkpoint.Commit = null;
                ClickPreview(window, view.FindControl<Button>("PreviewMarkdown")!);
                await model.OutputVisibilityOperation;
                view.FindControl<ChatMarkdownBlock>("DraftPreview")!.IsEffectivelyVisible.Should().BeFalse();
                model.OutputVisibilityOperation.Should().BeSameAs(failed);
                model.UnseenOutput.Should().Be(answer.Request.RequestId);
            }
            finally
            {
                checkpoint.Commit = null;
                model.Close();
                await model.JoinStoreWorkAsync();
                window.Close();
            }
        });

    [Theory]
    [InlineData("background")]
    [InlineData("private-access-lost")]
    [InlineData("scrolled-away")]
    public Task OnlyThePrivateForegroundAnswerViewportClearsUnseenOutput(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var session = f.Request.SessionId;
            await SeedReadingMessages(f, session, 8);
            var answer = await WindowsSqliteAnswerReviewTests.Answer(f, session, "viewport");
            await using var composed = new Composition(f);
            var model = composed.Model;
            await model.RefreshAsync();
            var entry = model.Sessions.Single();
            await model.OpenAsync(entry);
            model.ProjectSessionRow(entry).Kind.Should().Be(SessionRowKind.Unseen);
            model.AttentionSessionCount.Should().Be(0, "unseen alone is not a decision or missed delivery");
            var interaction = new SessionInteractionView { DataContext = model };
            var window = ReadingWindow(interaction);
            var other = new Window();
            var background = string.Equals(boundary, "background", StringComparison.Ordinal);
            var privateAccessLost = string.Equals(boundary, "private-access-lost", StringComparison.Ordinal);
            var scrolledAway = string.Equals(boundary, "scrolled-away", StringComparison.Ordinal);
            try
            {
                if (background)
                {
                    other.Show();
                    other.Activate();
                    window.ShowActivated = false;
                }
                window.Show();
                if (background) { window.IsActive.Should().BeFalse(); }
                else { window.Activate(); }
                if (privateAccessLost) { composed.Access.CanInspect = false; }
                var scroll = interaction.FindControl<ScrollViewer>("ConversationScroll")!;
                if (scrolledAway)
                {
                    window.UpdateLayout();
                    scroll.Offset = new(0, 250);
                }
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                (await f.Store.ReadUnseenOutputsAsync(f.Token))[session].Should().Be(answer.Request.RequestId);
                if (privateAccessLost)
                {
                    model.ProjectSessionRow(entry).AccessibleName.Should().BeEmpty();
                    composed.Access.CanInspect = true;
                    await model.ReadLatestConversationAsync();
                }
                if (background) { other.Close(); window.Activate(); }
                if (scrolledAway) { scroll.ScrollToEnd(); }
                ReadingLayout(window);
                await model.OutputVisibilityOperation;
                (await f.Store.ReadUnseenOutputsAsync(f.Token)).Should().BeEmpty();
                model.ProjectSessionRow(entry).HasUnseenOutput.Should().BeFalse();
                f.Count("conversation_answer_reviews").Should().Be(0);
            }
            finally
            {
                if (other.IsVisible) { other.Close(); }
                model.Close();
                await model.JoinStoreWorkAsync();
                window.Close();
            }
        });

    // A shown answer is recorded asynchronously; settle it so later baselines see no unrelated visibility audit.
    private static async Task SettleVisibleOutputAsync(Window window, SessionsViewModel model,
        InteractionStorageFixture fixture, HostId<SessionIdentity> session)
    {
        await model.ListReloadOperation;
        await model.RefreshAsync();
        ReadingLayout(window);
        await model.OutputVisibilityOperation;
        ReadingLayout(window);
        await model.OutputVisibilityOperation;
        (await fixture.Store.ReadUnseenOutputsAsync(fixture.Token)).Should().NotContainKey(session);
    }

    private static void AssertOnlyOutputVisibilityAdded(InteractionStorageFixture fixture, string before,
        ConversationMessage answer)
    {
        var after = WindowsSqliteConversationTests.AuditText(fixture);
        after.Should().StartWith(before);
        using var receipt = JsonDocument.Parse(after[before.Length..]);
        var row = receipt.RootElement;
        row.GetProperty("Audit").GetProperty("ActionId").GetString().Should().Be("session.output.visible");
        var changes = row.GetProperty("Changes").EnumerateArray().Should().ContainSingle().Subject;
        changes.GetProperty("Kind").GetString().Should().Be("output-visible");
        changes.GetProperty("Id").GetString().Should().Be(answer.Request.SessionId.Value.ToString("D"));
        changes.GetProperty("Revision").GetInt64().Should().Be(answer.Sequence);
        row.GetProperty("Request").GetProperty("RequestId").GetProperty("Value").GetGuid()
            .Should().Be(answer.Request.RequestId.Value);
    }

    [Fact]
    public Task ProjectSessionRowKeepsUnseenSeparateFromDecisionsFailuresWorkAndMissedPlayback() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var session = f.Request.SessionId;
            var answer = await WindowsSqliteAnswerReviewTests.Answer(f, session, "still unseen");
            using (HostActivity.BeginRoot(answer.Request, HostActivityLayer.Application, HostOperation.Presentation))
            { await f.Store.RecordDeliveryAsync(answer, ReplyDelivery.Interrupted, f.Token); }
            var release = new TaskCompletionSource<ModelProviderReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            var adapter = new MemoryAnswerAdapter { Pending = release.Task };
            await using var composed = new Composition(f, adapter: adapter);
            var model = composed.Model;
            await model.RefreshAsync();
            var entry = model.Sessions.Single();
            await model.OpenAsync(entry);
            model.ProjectSessionRow(entry).Kind.Should().Be(SessionRowKind.Missed);
            model.ComposerBody = "A separate request";
            var pending = model.SubmitConversationAsync();
            try
            {
                await adapter.Entered.Task.WaitAsync(f.Token);
                model.ProjectSessionRow(entry).Kind.Should().Be(SessionRowKind.Working);
                model.MarkAttention(session, SessionAttentionReason.Failed);
                model.ProjectSessionRow(entry).Kind.Should().Be(SessionRowKind.Failure);
                model.MarkAttention(session, SessionAttentionReason.Question);
                model.ProjectSessionRow(entry).Kind.Should().Be(SessionRowKind.Answer);
                model.MarkAttention(session, SessionAttentionReason.Approval);
                model.ProjectSessionRow(entry).Should().Be(new SessionRowState(SessionRowKind.Permission,
                    "Needs permission", true, "Test conversation, Unseen output, Needs permission"));
                model.AttentionSessionCount.Should().Be(1);
                model.ClearAttention(session, SessionAttentionReason.Approval);
                model.ClearAttention(session, SessionAttentionReason.Question);
                model.ClearAttention(session, SessionAttentionReason.Failed);
            }
            finally
            {
                release.TrySetResult(new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                    new("A new answer.", null)));
                await pending;
                model.Close();
                await model.JoinStoreWorkAsync();
            }
            f.Count("conversation_answer_reviews").Should().Be(0);
        });
}
