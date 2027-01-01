using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Fact]
    public Task HostedChatScalesExistingAndNewMarkdownMessagesComposerAndDraftPreview() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var adapter = new OriginalRequestAdapter { Answer = "A **formatted** answer" };
            await using var composition = new Composition(f, adapter: adapter);
            var model = composition.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await using var hosted = await OpenHostedActionAsync(model);
            var main = (Kora.Application.ViewModels.MainViewModel)hosted.Window.DataContext!;
            using var typography = HeadlessTestApp.Typography.Bind(main);
            var editor = hosted.Chat.FindControl<TextBox>("SessionComposer")!;
            var editorSize = editor.FontSize;
            model.ComposerBody = "First message";
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            var baseline = CheckRows(1, 13);
            main.ReaderTextScalePercent = 150;
            await main.AppearanceUpdate;
            CheckRows(1, 19.5).Should().BeGreaterThan(baseline);

            hosted.Window.ShowSessions(expanded: false);
            await hosted.Chat.AutomaticSelection;
            hosted.Window.IsExpanded.Should().BeFalse();
            model.ComposerBody = "Second message";
            hosted.Chat.FindControl<ToggleButton>("PreviewMarkdown")!.IsChecked = true;
            hosted.Window.UpdateLayout();
            var preview = hosted.Chat.FindControl<ChatMarkdownBlock>("DraftPreview")!;
            preview.IsEffectivelyVisible.Should().BeTrue();
            preview.Children.OfType<TextBlock>().Single().FontSize.Should().Be(19.5);
            editor.FontSize.Should().Be(editorSize * 1.5);
            editor.Text.Should().Be("Second message");
            await model.SubmitConversationAsync();
            await model.ReadConversationAsync();
            CheckRows(2, 19.5);
            main.ReaderTextScalePercent = 75;
            await main.AppearanceUpdate;
            CheckRows(2, 9.75).Should().BeLessThan(baseline);
            editor.FontSize.Should().Be(editorSize * 0.75);
            adapter.Calls.Should().Be(2);

            double CheckRows(int count, double fontSize)
            {
                Dispatcher.UIThread.RunJobs();
                hosted.Window.UpdateLayout();
                var rows = hosted.Chat.ConversationScroll.GetVisualDescendants().OfType<ChatMarkdownBlock>()
                    .Where(block => block.IsEffectivelyVisible).ToArray();
                rows.Count(block => block.Name is "ContentUserText").Should().Be(count);
                rows.Count(block => block.Name is "ContentAssistantMarkdown").Should().Be(count);
                var lines = rows.Select(block => block.Children.OfType<TextBlock>().Single()).ToArray();
                lines.Should().OnlyContain(line => line.FontSize == fontSize && line.Bounds.Height > 0);
                return lines[0].Bounds.Height;
            }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MarkdownPreviewRequiresTextAndLeavesBlankDraftUntouched(bool compact) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            await using var composition = new Composition(f);
            var model = composition.Model;
            var owner = new SessionsPresentationOwner(model);
            Window window = compact ? new CompactSessionWindow(model, owner) : new ChatTestWindow(model, owner);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var editor = HostedSearchFixture.Composer(window);
                var toggle = window.FindControl<ToggleButton>("PreviewMarkdown")!;
                var preview = window.FindControl<ChatMarkdownBlock>("DraftPreview")!;
                var status = model.Status;
                var visibility = model.OutputVisibilityOperation;
                ClickPreview(window, toggle);
                preview.IsEffectivelyVisible.Should().BeFalse();
                toggle.IsEffectivelyEnabled.Should().BeFalse();
                toggle.IsChecked.Should().BeFalse();
                model.ComposerBody.Should().BeEmpty();

                editor.Text = "**Preview**";
                toggle.Focus().Should().BeTrue();
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                preview.IsEffectivelyVisible.Should().BeTrue();
                editor.Text = " \t\r\n ";
                ReadingLayout(window);
                toggle.IsEffectivelyEnabled.Should().BeFalse();
                toggle.Focus().Should().BeFalse();
                preview.IsEffectivelyVisible.Should().BeFalse();
                preview.Children.Should().BeEmpty();
                model.ComposerBody.Should().Be(" \t\r\n ");
                model.ComposerDirty.Should().BeTrue();
                editor.Text = "More text";
                preview.Children.OfType<TextBlock>().Single().Text.Should().Be("More text");
                model.Status.Should().Be(status);
                model.OutputVisibilityOperation.Should().BeSameAs(visibility);
                f.Count("conversation_messages").Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
            }
            finally { owner.Revoke(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MarkdownPreviewAndConversationFormatBothRolesWithoutChangingSource(bool compact) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            const string question = "Brief response:\r\nQuestion\r\n\r\nDetailed response:\r\n- **Try *this*** with `code`";
            const string answer = "Brief response:\nSummary\n\nDetailed response:\n# Result\n\n**Done**";
            var adapter = new OriginalRequestAdapter { Answer = answer };
            await using var composition = new Composition(f, adapter: adapter);
            var model = composition.Model;
            var owner = new SessionsPresentationOwner(model);
            Window window = compact ? new CompactSessionWindow(model, owner) : new ChatTestWindow(model, owner);
            window.Show();
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                var editor = HostedSearchFixture.Composer(window);
                var toggle = window.FindControl<ToggleButton>("PreviewMarkdown")!;
                var preview = window.FindControl<ChatMarkdownBlock>("DraftPreview")!;
                editor.Text = "![example](https://example.org/image.png)";
                preview.Children.Should().BeEmpty();
                toggle.IsChecked = true;
                preview.Children.Should().ContainSingle().Which.Should().BeOfType<TextBlock>()
                    .Which.Text.Should().Be(editor.Text, "images stay literal and never load");
                editor.Text = "  first line\r\nsecond line  ";
                preview.Children.OfType<TextBlock>().Single().Text.Should().Be(editor.Text);
                editor.Text = question;
                window.UpdateLayout();
                preview.IsEffectivelyVisible.Should().BeTrue();
                CheckQuestion(preview);
                toggle.IsChecked = false;
                preview.Children.Should().BeEmpty();
                model.ComposerBody.Should().Be(question);
                adapter.Calls.Should().Be(0);
                f.Count("conversation_drafts").Should().Be(0);
                toggle.IsChecked = true;
                Click(window, compact ? "SubmitConversation" : "SubmitMessage");
                await KeyboardSubmitOperation(window);
                await model.ReadConversationAsync();
                window.UpdateLayout();
                preview.Children.Should().BeEmpty();
                adapter.Calls.Should().Be(1);
                var message = model.ConversationMessages.Should().ContainSingle().Which;
                message.Body.Should().Be(question);
                message.IsOnDeviceAnswer.Should().BeTrue();
                message.AssistantResponse!.Body.Should().Be(answer);
                window.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text)
                    .Should().NotContain(ConversationResponse.OnDeviceAnswerNotice);
                var blocks = window.GetVisualDescendants().OfType<ChatMarkdownBlock>()
                    .Where(block => block.IsEffectivelyVisible && ReferenceEquals(block.DataContext, message)).ToArray();
                CheckQuestion(blocks.Single(block => block.Name is "ContentUserText" or "OriginalMessageText"));
                var reply = blocks.Single(block => block.Name is "ContentAssistantMarkdown" or "RetainedAssistantText");
                var lines = reply.Children.OfType<TextBlock>().ToArray();
                lines.Select(line => line.Inlines?.Text ?? line.Text).Should().Equal("Summary", "Result", "Done");
                lines[1].FontSize.Should().BeGreaterThan(lines[0].FontSize);
                lines[2].Inlines!.OfType<Span>().Single().FontWeight.Should().Be(FontWeight.Bold);
            }
            finally { owner.Revoke(); }

            static void CheckQuestion(ChatMarkdownBlock block)
            {
                var lines = block.Children.OfType<TextBlock>().ToArray();
                lines[0].Text.Should().Contain("Brief response:");
                lines[1].Text.Should().Contain("Detailed response:");
                lines[2].Inlines!.Text.Should().Be("- Try this with code");
                var spans = lines[2].Inlines!.OfType<Span>().ToArray();
                spans[0].FontWeight.Should().Be(FontWeight.Bold);
                spans[0].Inlines.OfType<Span>().Single().FontStyle.Should().Be(FontStyle.Italic);
                spans[1].FontFamily.Name.Should().Be("Consolas");
            }
        });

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
                var status = compact.FindControl<TextBlock>("ConversationStatusMessage")!;
                status.IsEffectivelyVisible.Should().BeFalse("the composer already prompts for a session");
                compact.FindControl<TextBlock>("RunningConversationMessage")!.IsEffectivelyVisible.Should().BeFalse();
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
                model.ConversationStatus.Should().Be(ModelUnavailableStatus);
                model.ShowsConversationStatus.Should().BeTrue("a turn without an answer stays visible in the chat");
                model.ComposerBody.Should().BeEmpty();
                if (workspaceFirst)
                {
                    status.IsEffectivelyVisible.Should().BeTrue();
                    status.Text.Should().Be(model.ConversationStatus);
                    Click(compact, "ReadConversation");
                    await compact.ConversationOperation;
                }
                else
                {
                    workspace.UpdateLayout();
                    var question = workspace.Chat.GetVisualDescendants().OfType<ChatMarkdownBlock>().Single(block =>
                        block.Name is "ContentUserText" && ReferenceEquals(block.DataContext, model.ConversationMessages.Single()));
                    question.Markdown.Should().Be(body + " edited", "Chat receives the retained original without a manual refresh");
                    question.Children.OfType<TextBlock>().Single().Text.Should().Be(body + " edited");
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

    private static void ClickPreview(Window window, Button toggle)
    {
        ReadingLayout(window);
        var point = toggle.TranslatePoint(new Point(toggle.Bounds.Width / 2, toggle.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        ReadingLayout(window);
    }

    private static void Click(Window window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
