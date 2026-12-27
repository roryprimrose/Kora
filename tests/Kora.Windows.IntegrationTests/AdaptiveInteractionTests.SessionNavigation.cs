using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task OpenAllWorkUsesActivityAndPreservesExactSelectionAndUnsentInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            f.Model.ComposerBody = "keep this exact unsent input";
            var extraWindows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => extraWindows++);
            window.SessionView.FindControl<Button>("ManageSessions").Should().BeNull();
            await f.Run("open all work");
            window.UpdateLayout();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            var view = window.SessionView;
            view.FindControl<TabItem>("ActivityTab")!.IsSelected.Should().BeTrue();
            view.FindControl<Button>("StopAllSubmittedWork")!.IsEffectivelyVisible.Should().BeTrue();
            view.DataContext.Should().BeSameAs(f.Model);
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Conversation.Authority);
            view.FindControl<TextBox>("SessionComposer")!.Text.Should().Be("keep this exact unsent input");
            window.FindControl<Button>("SessionsActivity")!.IsEnabled.Should().BeFalse("Activity belongs to the already selected Sessions rail entry");
            view.FindControl<Button>("BackToChat")!.IsEnabled.Should().BeTrue();
            view.FindControl<Button>("BackToChat")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            window.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            window.IsVisible.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("keep this exact unsent input");
            extraWindows.Should().Be(0);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ChatDeleteRevealsTheSelectedConversationAndCancelsWithoutDiscardingInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var view = f.Window!.SessionView;
            var target = f.Model.SelectedSessionRecord!;
            f.Model.ComposerBody = "unsent chat input";
            view.ShowReviewTarget(activity: true);
            view.FindControl<Button>("ChatDeleteSession")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            var question = view.FindControl<SessionDeleteQuestion>("DeleteQuestion")!;
            view.IsConversationPresented.Should().BeTrue(f.Model.Status);
            question.IsEffectivelyVisible.Should().BeTrue(f.Model.Status);
            f.Model.SessionDeletePrompt.Should().Contain(target.Metadata!.Name.Value);
            f.Model.SessionDeleteReviewText.Should().Be("You can't undo this.", "the ordinary question omits the unsent-message warning");
            f.Model.HasSessionDeleteReview.Should().BeTrue();
            var cancel = question.FindControl<Button>("CancelSessionDelete")!;
            cancel.IsFocused.Should().BeTrue();
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Model.CanConfirmDisposition.Should().BeFalse();
            f.Model.ComposerBody.Should().Be("unsent chat input");
            (await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token)).Should().Be(target);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task HostedChatCompletesCreateAndRenameWithoutOpeningAnotherWindow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            f.Sessions.Open();
            f.Model.NameDraft = "New hosted topic";
            await f.Model.CreateAsync();
            var created = f.Model.SelectedSessionRecord!;
            created.Metadata!.Name.Value.Should().Be("New hosted topic");
            f.Model.ComposerBody = "unsent created topic";
            f.Model.NameDraft = "Renamed hosted topic";
            await f.Model.RenameAsync();
            f.Model.SelectedSessionRecord!.Authority.SessionId.Should().Be(created.Authority.SessionId);
            f.Model.SelectedSessionRecord.Metadata!.Name.Value.Should().Be("Renamed hosted topic");
            f.Model.ComposerBody.Should().Be("unsent created topic");
            var saved = await f.Native.Interactions.ReadMetadataAsync(created.Authority.SessionId, f.Native.Token);
            saved.Metadata!.Name.Value.Should().Be("Renamed hosted topic");
            f.Window!.ActiveActivity.Should().Be(WorkbenchActivity.Sessions);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData("session")]
    [InlineData("minimize")]
    [InlineData("hide")]
    public async Task LeavingChatRetiresItsExactReviewWithoutChangingRetainedSession(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Sessions.Open();
            var view = f.Window!.SessionView;
            view.FindControl<Button>("ChatDeleteSession")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            var admitted = f.Model.CaptureDeleteReviewEligibility();
            f.Model.CanConfirmDisposition.Should().BeTrue(f.Model.Status);
            var session = f.Model.SelectedSessionRecord!;
            var window = f.Window!;
            if (string.Equals(boundary, "session", StringComparison.Ordinal)) { await f.Run("open all work"); }
            else if (string.Equals(boundary, "minimize", StringComparison.Ordinal)) { window.WindowState = WindowState.Minimized; }
            else { window.Hide(); }
            admitted().Should().BeFalse();
            f.Model.CanConfirmDisposition.Should().BeFalse();
            var saved = await f.Native.Interactions.ReadMetadataAsync(session.Authority.SessionId, f.Native.Token);
            saved.Authority.Should().Be(session.Authority);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task NarrowActivityKeepsWorkReachableWithoutAnExtraPane()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("open all work");
            var window = f.Window!;
            window.Width = 640;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var view = window.SessionView;
            view.FindControl<ListBox>("WorkRecords")!.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<Button>("CheckWork")!.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<Button>("BackToChat")!.IsEffectivelyVisible.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task CollapseKeepsTheNamedChatAsTheCompactWindowAndItsComposer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            f.Model.ComposerBody = "compact named topic input";
            window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            window.IsExpanded.Should().BeFalse();
            window.IsSessionWorkspacePresented.Should().BeTrue();
            window.IsSessionListPresented.Should().BeFalse();
            window.SessionView.FindControl<TextBox>("SessionComposer")!.IsEffectivelyVisible.Should().BeTrue();
            window.SessionView.FindControl<TextBox>("SessionComposer")!.Text.Should().Be("compact named topic input");
            window.SessionView.FindControl<TabItem>("ActivityTab")!.IsVisible.Should().BeFalse();
            window.FindControl<Button>("ShowCurrentInteraction").Should().BeNull("the compact window is the session");
            f.Model.SelectedSessionRecord.Should().NotBeNull();
            f.Model.ComposerBody.Should().Be("compact named topic input");
            await f.Run("show sessions");
            window.IsExpanded.Should().BeTrue();
            window.SessionView.FindControl<TabItem>("ActivityTab")!.IsVisible.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("compact named topic input");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task CompactTitleSwitchesSessionsAndStartsANewSessionWithoutTheSessionList()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var view = window.SessionView;
            var switcher = view.FindControl<ToggleButton>("SessionSwitcherButton")!;
            var menu = view.FindControl<Popup>("SessionSwitcherMenu")!;
            switcher.IsEffectivelyVisible.Should().BeFalse("the expanded workbench has its own session list");
            window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            switcher.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<Panel>("ConversationHeadingHost")!.IsVisible.Should().BeFalse();
            window.IsSessionListPresented.Should().BeFalse();

            async Task<Button> Option(string name)
            {
                switcher.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                await view.Operation;
                window.UpdateLayout();
                menu.IsOpen.Should().BeTrue();
                return menu.Child!.GetLogicalDescendants().OfType<Button>()
                    .Single(button => button.Tag is Kora.Core.Storage.SessionWorkspaceEntry entry
                        && string.Equals(entry.Metadata?.Name.Value, name, StringComparison.Ordinal));
            }
            (await Option("Second topic")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            f.Model.SelectedSessionRecord!.Metadata!.Name.Value.Should().Be("Second topic");
            menu.IsOpen.Should().BeFalse("choosing a session closes the switcher");
            window.IsExpanded.Should().BeFalse("switching sessions keeps the compact window");

            switcher.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            view.FindControl<Button>("SwitcherNewChat")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();
            var created = f.Model.SelectedSessionRecord!;
            created.Metadata!.Name.Value.Should().Be(SessionsViewModel.NewChatName);
            created.Authority.IsActive.Should().BeTrue();
            f.Model.CanCompose.Should().BeTrue("the new session is ready to type into");
            menu.IsOpen.Should().BeFalse();
            window.IsExpanded.Should().BeFalse();
            window.IsSessionListPresented.Should().BeFalse();

            await f.Run("show sessions");
            window.IsExpanded.Should().BeTrue();
            switcher.IsVisible.Should().BeFalse();
            view.FindControl<Panel>("ConversationHeadingHost")!.IsVisible.Should().BeTrue();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task CompactNamedComposerCompletesSubmissionToTheSameSelectedSession()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Sessions.OpenCompact();
            await f.Sessions.InteractionOperation;
            f.Admission.AllowUnavailable = true;
            var composer = f.Window!.SessionView.FindControl<TextBox>("SessionComposer")!;
            composer.Text = "submit from compact named session";
            f.Window.SessionView.FindControl<Button>("SubmitMessage")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Window.SessionView.Operation;
            f.Model.ConversationMessages.Should().ContainSingle().Which.Request.SessionId.Should().Be(f.Conversation.Authority.SessionId);
            f.Model.ConversationMessages[0].Body.Should().Be("submit from compact named session");
            f.Model.ComposerBody.Should().BeEmpty();
            f.Admission.Calls.Should().Be(1);
            f.Window.IsExpanded.Should().BeFalse();
        });
    }
}
