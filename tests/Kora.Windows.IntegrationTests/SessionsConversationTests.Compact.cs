using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoNativeViewsShareExactSelectionBufferAndAdmittedUserHostRowsWithoutPassiveImportOrActivity(bool workspaceFirst)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var workspace = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            workspace.Show();
            compact.Show();
            try
            {
                var before = await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token);
                model.SelectedSessionRecord.Should().BeNull();
                model.ConversationMessages.Should().BeEmpty();
                model.CanSubmitConversation.Should().BeFalse();
                model.ComposerTarget.Should().Contain("Select a session");
                f.Count("conversation_drafts").Should().Be(0);
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                const string body = "  shared original e\u0301🙂\r\nsame target  ";
                workspace.Chat.FindControl<TextBox>("SessionComposer")!.Text = body;
                compact.FindControl<TextBox>("ConversationComposer")!.Text.Should().Be(body);
                compact.FindControl<TextBox>("ConversationComposer")!.Text = body + " edited";
                workspace.Chat.FindControl<TextBox>("SessionComposer")!.Text.Should().Be(body + " edited");
                await model.SelectAsync(model.SelectedSessionRecord);
                model.ComposerBody.Should().Be(body + " edited", "projecting the already-selected row must not clear a shared draft");
                model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId);
                (await f.Store.ReadRetentionAsync(f.Request.SessionId, f.Token)).Should().Be(before);
                f.Count("conversation_messages").Should().Be(0);
                if (workspaceFirst) { workspace.Close(); } else { compact.Close(); }
                model.ComposerBody.Should().Be(body + " edited");
                model.CanSubmitConversation.Should().BeTrue();
                var surviving = workspaceFirst ? (Window)compact : workspace;
                Click(surviving, workspaceFirst ? "SubmitConversation" : "SubmitMessage");
                await (workspaceFirst ? compact.ConversationOperation : workspace.Chat.Operation);
                model.ConversationStatus.Should().Contain("Kora didn't answer this message (Unavailable, UnregisteredModel)");
                model.ShowsConversationStatus.Should().BeTrue("a turn without an answer stays visible in the chat");
                model.ComposerBody.Should().BeEmpty();
                if (workspaceFirst)
                {
                    Click(compact, "ReadConversation");
                    await compact.ConversationOperation;
                }
                else
                {
                    workspace.UpdateLayout();
                    workspace.Chat.GetVisualDescendants().OfType<TextBlock>().Single(text =>
                        text.Name is "ContentUserText" && ReferenceEquals(text.DataContext, model.ConversationMessages.Single()))
                        .Text.Should().Be(body + " edited", "Chat presents the retained original without a manual refresh");
                }
                var displayed = model.ConversationMessages.Should().ContainSingle().Which;
                displayed.Body.Should().Be(body + " edited");
                displayed.ExpectedTaskState.Should().Be(HostTaskState.Unavailable);
                (await f.Store.ReadConversationMessageAsync(f.Request.SessionId, displayed.Request.RequestId, f.Token))
                    .Should().Be(displayed);
                f.Count("host_questions").Should().Be(0);
                f.Count("scoped_grants").Should().Be(0);
                surviving.Close();
                model.CanRead.Should().BeFalse();
                model.ConversationMessages.Should().BeEmpty();
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task LastNativeOwnerAsksOnceCorrectlyOwnedOnlyForTextItCannotSave(bool compactLast, int choice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var workspace = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            workspace.Show();
            compact.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                await model.ReadConversationAsync();
                // Credential-like text is never saved, so closing still asks before losing it.
                const string unsaveable = "api_key=synthetic-only-compact-close-marker";
                model.ComposerBody = unsaveable;
                Window? decision = null;
                var decisions = 0;
                using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((view, _) =>
                {
                    if (!string.Equals(view.Title, "Discard unsent message?", StringComparison.Ordinal)) { return; }
                    decision = view;
                    decisions++;
                });
                var first = compactLast ? (Window)workspace : compact;
                var last = compactLast ? (Window)compact : workspace;
                first.Close();
                decisions.Should().Be(0);
                last.Close();
                last.Close();
                // Closing first tries to save the text; the question opens only once that save is refused.
                for (var attempt = 0; attempt < 3000 && decisions == 0; attempt++)
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }
                decisions.Should().Be(1);
                decision!.Owner.Should().BeSameAs(last);
                model.CanRead.Should().BeFalse();
                model.ComposerBody = "hostile second-surface edit while awaiting decision";
                model.ComposerBody.Should().Be(unsaveable);
                decision.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, "Draft" + (ComposerDraftDecision)choice, StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await owner.CloseOperation;
                var cancelled = (ComposerDraftDecision)choice == ComposerDraftDecision.Cancel;
                last.IsVisible.Should().Be(cancelled);
                if (cancelled)
                {
                    model.ComposerBody.Should().Be(unsaveable);
                    model.SelectedSessionRecord!.Authority.SessionId.Should().Be(f.Request.SessionId);
                }
                (await f.Store.ReadConversationDraftAsync(f.Request.SessionId, f.Token)).Draft.Body.Should().BeNull();
                f.Count("conversation_messages").Should().Be(0);
            }
            finally { owner.Revoke(); }
        });
    }

    [Fact]
    public async Task PrivacyRevokesBothNativeViewsAndFencesDelayedDecisionWithoutSavingOrRetargeting()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composed = new Composition(f);
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var workspace = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            workspace.Show();
            compact.Show();
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "private shared body";
            var decision = new TaskCompletionSource<ComposerDraftDecision>();
            model.DecideComposerDraft = () => decision.Task;
            var protect = model.ConfirmUnsentDiscardAsync(all: true);
            owner.Revoke();
            decision.SetResult(ComposerDraftDecision.Discard);
            (await protect).Should().BeFalse();
            workspace.IsVisible.Should().BeFalse();
            compact.IsVisible.Should().BeFalse();
            workspace.Chat.FindControl<TextBox>("SessionComposer")!.Text.Should().BeNullOrEmpty();
            compact.FindControl<TextBox>("ConversationComposer")!.Text.Should().BeNullOrEmpty();
            model.SelectedSessionRecord.Should().BeNull();
            model.ComposerBody.Should().BeEmpty();
            model.CanCompose.Should().BeFalse();
            f.Count("conversation_drafts").Should().Be(0);
            f.Count("conversation_messages").Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedPhysicalCommitFencesControlLossAndOneShotConcurrentSubmission(bool revokeControl)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            Composition? subject = null;
            f.Reopen(new SelectionCheckpoint(() =>
            {
                if (revokeControl) { subject!.Access.ControlRevision++; }
                subject!.Model.SubmitConversationAsync().IsCompletedSuccessfully.Should().BeTrue();
                subject.Model.ComposerBody = "not admitted second buffer";
            }));
            await f.Store.InitializeAsync(f.Token);
            await using var composed = new Composition(f);
            subject = composed;
            var model = composed.Model;
            var owner = new SessionsPresentationOwner(model);
            var workspace = new ChatTestWindow(model, owner);
            var compact = new CompactSessionWindow(model, owner);
            workspace.Show();
            compact.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "single original submission";
                Click(compact, "SubmitConversation");
                await compact.ConversationOperation;
                if (revokeControl)
                {
                    f.Count("conversation_messages").Should().Be(0);
                    model.ComposerBody.Should().BeEmpty("private control epoch changed; both views revoke private content");
                    model.CanSubmitConversation.Should().BeFalse();
                }
                else
                {
                    f.Count("conversation_messages").Should().Be(1);
                    model.ComposerBody.Should().BeEmpty();
                    (await f.Store.ReadConversationPageAsync(f.Request.SessionId, null, 25, f.Token))
                        .Messages.Single().Body.Should().Be("single original submission");
                }
                workspace.Chat.FindControl<TextBox>("SessionComposer")!.Text.Should().BeNullOrEmpty();
                compact.FindControl<TextBox>("ConversationComposer")!.Text.Should().BeNullOrEmpty();
            }
            finally { owner.Revoke(); }
        });
    }

    private static void Click(Window window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
