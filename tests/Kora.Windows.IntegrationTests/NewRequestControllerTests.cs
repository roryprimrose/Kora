using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class NewRequestControllerTests
{
    [WindowsFact]
    public async Task WorkspaceReusesOneIsolatedWindowAndExactNavigationProtectsDirtyNamedBufferBeforePrivacyAndLifecycleRevocation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var fixture = new NativeUxFixtureSession(parent);
            await fixture.InitializeAsync();
            var conversation = new SessionConversationService(fixture.Interactions, fixture.Interactions, fixture.Sessions,
                fixture.Access, new NoAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            using var sessions = new SessionsWindowController(fixture.Main, fixture.Sessions, fixture.Evidence,
                fixture.Access, NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            using var controller = new NewRequestWindowController(fixture.Main, fixture.Sessions, fixture.Access,
                () => new(fixture.Sessions, conversation, fixture.Access, NullLogger<NewRequestComposer>.Instance), sessions,
                new AvaloniaUiDispatcher());
            controller.Bind();
            sessions.Bind();
            sessions.OpenNewRequest = controller.Open;
            NewRequestWindow? window = null;
            ResponseWindow? sessionsWindow = null;
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<NewRequestWindow>((view, _) => { window = view; opens++; });
            using var sessionsOpened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => sessionsWindow = view);
            sessions.Open();
            var chat = sessionsWindow!.SessionView;
            chat.BindChatActions(controller.Open, () => throw new InvalidOperationException("Not an attachment action."));
            var named = (SessionsViewModel)chat.DataContext!;
            await named.RefreshAsync();
            var original = named.Sessions.First(entry => entry.Authority.IsActive);
            await named.SelectAsync(original);
            named.ComposerBody = "dirty named-session memory";
            chat.FindControl<Avalonia.Controls.Primitives.ToggleButton>("SessionListMenuButton")!.IsChecked = true;
            chat.FindControl<Button>("DraftNewRequest")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            opens.Should().Be(1);
            var state = ((NewRequestViewModel)window!.DataContext!).Composer;
            state.Body = "isolated native memory";
            var query = window.GetVisualDescendants().OfType<TextBox>().Single(control => control.Name is "DraftFindQuery");
            query.Text = "native";
            window.GetVisualDescendants().OfType<Button>().Single(control => control.Name is "DraftFindFirst")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.FindControl<TextBox>("NewRequestBody")!.SelectedText.Should().Be("native");
            query.Text.Should().Be("native");
            controller.Open();
            opens.Should().Be(1);
            ((NewRequestViewModel)window.DataContext!).Composer.Should().BeSameAs(state);
            state.Body.Should().Be("isolated native memory");
            window.FindControl<Button>("CreateTarget")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Operation;
            query.Text.Should().BeEmpty("target creation retires current draft Find");
            var exact = state.Target!.Authority.SessionId;
            named.DecideComposerDraft = () => Task.FromResult(ComposerDraftDecision.Cancel);
            window.FindControl<Button>("OpenNewRequestSession")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Operation;
            named.SelectedSessionRecord!.Authority.SessionId.Should().Be(exact);
            named.ComposerBody.Should().BeEmpty();
            await sessions.NavigateAsync(original.Authority.SessionId, () => true, fixture.Token);
            named.ComposerBody.Should().Be("dirty named-session memory", "navigation preserves the original topic buffer without asking to discard");
            named.DecideComposerDraft = () => Task.FromResult(ComposerDraftDecision.Discard);
            window.FindControl<Button>("OpenNewRequestSession")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Operation;
            named.SelectedSessionRecord!.Authority.SessionId.Should().Be(exact);
            named.ComposerBody.Should().BeEmpty();
            state.Body.Should().Be("isolated native memory", "explicit navigation never transfers or saves this body");
            (await fixture.Interactions.ReadConversationDraftAsync(exact, fixture.Token)).Draft.Body.Should().BeNull();
            var before = await fixture.Interactions.ReadRetentionAsync(exact, fixture.Token);
            await state.Inspect();
            (await fixture.Interactions.ReadRetentionAsync(exact, fixture.Token)).Should().Be(before);
            await fixture.Sessions.ChangeLifecycleAsync(exact, new(1), false, RequestOrigin.LocalUi, fixture.Token);
            window.IsVisible.Should().BeFalse();
            state.Body.Should().BeEmpty();
            state.CanSubmit.Should().BeFalse();
            controller.Open();
            opens.Should().Be(2);
            state = ((NewRequestViewModel)window!.DataContext!).Composer;
            state.Body = "private closing memory";
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            fixture.Access.SetOpen(false);
            fixture.Main.CloseForObservedPrivacyEvent("Synthetic New request privacy closure", hidePresentation: true);
            await closed.Task.WaitAsync(fixture.Token);
            await fixture.Main.PrivacyClosureTask;
            window.IsVisible.Should().BeFalse();
            state.Body.Should().BeEmpty();
            window.FindControl<TextBox>("NewRequestBody")!.Text.Should().BeNullOrEmpty();
            controller.Open();
            opens.Should().Be(2);
            controller.Dispose();
            fixture.Access.SetOpen(true);
            controller.Open();
            opens.Should().Be(2);
        });
    }

    [Fact]
    public async Task ChatMenusOpenTheSameMemoryOnlyRequestWithoutCreatingOrSubmitting()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await f.InitializeAsync();
            var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions, f.Access,
                new NoAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            using var responses = new ResponseWindowController(f.Main, NullLogger<ResponseWindowController>.Instance);
            using var sessions = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, f.Access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            using var requests = new NewRequestWindowController(f.Main, f.Sessions, f.Access,
                () => new(f.Sessions, conversation, f.Access, NullLogger<NewRequestComposer>.Instance), sessions,
                new AvaloniaUiDispatcher());
            requests.BindWorkbench(responses.PrepareWorkbenchOwner,
                view => responses.ShowHostedView(WorkbenchActivity.NewRequest, view));
            requests.Bind();
            sessions.CreateInteraction = (model, presentation) =>
            {
                var primary = responses.PrepareSessions(model, presentation, sessions.Open);
                primary.SessionView.BindChatActions(requests.Open, () => throw new InvalidOperationException());
                return primary;
            };
            sessions.Bind();
            await sessions.ShowInteractionAsync(true, static () => true);
            var shell = responses.PrepareWorkbenchOwner();
            var chat = shell.SessionView;
            var named = (SessionsViewModel)chat.DataContext!;
            named.ComposerBody = "separate chat message";
            chat.FindControl<ToggleButton>("SessionListMenuButton")!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            chat.FindControl<Button>("DraftNewRequest")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var isolated = requests.View!;
            var draft = ((NewRequestViewModel)isolated.DataContext!).Composer;
            draft.Body.Should().BeEmpty();
            draft.Body = "private text";
            await sessions.ShowInteractionAsync(false, static () => true);
            chat.FindControl<ToggleButton>("SessionSwitcherButton")!.IsChecked = true;
            await chat.Operation;
            chat.FindControl<Button>("SwitcherDraftNewRequest")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            shell.PresentedHostedView.Should().BeSameAs(isolated);
            draft.Body.Should().Be("private text");
            draft.Creation.Should().BeNull();
            draft.Submission.Should().BeNull();
            named.ComposerBody.Should().Be("separate chat message");
        });
    }

    private sealed class NoAdmission : IModelTurnAdmission
    {
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token) => throw new InvalidOperationException("Navigation tests never submit or admit a provider.");
    }
}
