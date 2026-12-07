using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Application;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Storage;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NewRequestControllerTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task QuarantinedNativeExitUsesRetiredInputAndEmptyWorkWithoutPrivateWindows(bool loaded, bool queued)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: !queued, listOverflow: queued);
            await f.InitializeAsync();
            var access = new ShutdownAccess(f.Access, f.Main);
            await using var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions,
                access, new NoAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            using var sessions = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            using var requests = new NewRequestWindowController(f.Main, f.Sessions, access,
                () => new(f.Sessions, conversation, access, NullLogger<NewRequestComposer>.Instance), sessions,
                new AvaloniaUiDispatcher());
            sessions.Bind();
            requests.Bind();
            ConversationShutdownGuard.Bind(f.Main, requests, sessions);
            using var questions = new NativeQuestionHost(f.Interactions, TimeProvider.System, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(f.Main, conversation, f.Queue, questions, new(f.Tasks),
                new(NullLogger<NativeDetailRenderer>.Instance),
                () => throw new InvalidOperationException("Private work must not be shown during quarantined Exit."));
            SessionsWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SessionsWindow>((view, _) => window = view);
            if (loaded)
            {
                sessions.Open();
                var model = (SessionsViewModel)window!.DataContext!;
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.First(row => row.Authority.IsActive));
                model.ComposerBody = "Private input retired by privacy, not discarded by Exit";
                model.DecideComposerDraft = () => throw new InvalidOperationException("Private discard review must not open.");
            }
            f.Main.CloseForObservedPrivacyEvent("Synthetic private retirement", hidePresentation: true);
            await f.Main.PrivacyClosureTask;
            f.Main.IsPrivacyPresentationHeld.Should().BeTrue();
            var closed = false;
            f.Main.WindowActionRequested += (_, action) => closed |= action == WindowAction.Close;
            using (var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Main.ExitAsync();
            }

            closed.Should().Be(!queued);
            f.Main.IsPrivacyPresentationHeld.Should().BeTrue();
            access.CanInspect.Should().BeFalse();
            access.CanControl.Should().BeFalse();
            access.CanReviewApplicationExit.Should().BeFalse();
            f.Voice.StartCalls.Should().Be(0);
            if (queued)
            {
                var target = f.LifecycleTarget ?? throw new InvalidOperationException("The pending fixture queue is unavailable.");
                (await f.Interactions.ReadQueueAsync(target.SessionId, TestContext.Current.CancellationToken)).Entries
                    .Should().Contain(entry => entry.State == SessionQueueState.Pending);
                f.Main.TrayInputStatus.Should().Be("Closing did not finish because input, submitted work or a required review could not be confirmed. Review the current closing notice before asking to exit again.");
            }
            f.Main.BindConversationShutdown(null);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProductionShutdownSavesEveryTopicWithoutAskingAndStillProtectsNewRequest(bool discardNewRequest)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var f = new NativeUxFixtureSession(parent);
            await f.InitializeAsync();
            var access = new ShutdownAccess(f.Access, f.Main);
            var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions,
                access, new NoAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            using var sessions = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            using var requests = new NewRequestWindowController(f.Main, f.Sessions, access,
                () => new(f.Sessions, conversation, access, NullLogger<NewRequestComposer>.Instance), sessions,
                new AvaloniaUiDispatcher());
            sessions.Bind();
            requests.Bind();
            ConversationShutdownGuard.Bind(f.Main, requests, sessions);
            SessionsWindow? workspace = null;
            NewRequestWindow? request = null;
            using var sessionOpened = Window.WindowOpenedEvent.AddClassHandler<SessionsWindow>((view, _) => workspace = view);
            using var requestOpened = Window.WindowOpenedEvent.AddClassHandler<NewRequestWindow>((view, _) => request = view);
            sessions.Open();
            var state = (SessionsViewModel)workspace!.DataContext!;
            await state.RefreshAsync();
            var topic = state.Sessions.First(row => row.Authority.IsActive);
            await state.SelectAsync(topic);
            state.ComposerBody = "topic input retained while unselected";
            await state.SelectAsync(null);
            state.ComposerBody.Should().BeEmpty();
            state.HasUnsentMessages.Should().BeTrue();
            requests.Open();
            ((NewRequestViewModel)request!.DataContext!).Composer.Body = "new request input";
            var requestDecisions = 0;
            request.DecideDraft = () =>
            {
                requestDecisions++;
                return Task.FromResult(discardNewRequest ? ComposerDraftDecision.Discard : ComposerDraftDecision.Cancel);
            };
            state.DecideComposerDraft = () => throw new InvalidOperationException("Saved topic text needs no discard review.");
            var closed = false;
            f.Main.WindowActionRequested += (_, action) => closed |= action == WindowAction.Close;
            await f.Main.ExitAsync();
            requestDecisions.Should().Be(1, "the New request composer has no session to save into");
            closed.Should().Be(discardNewRequest);
            var saved = await f.Interactions.ReadConversationDraftAsync(topic.Authority.SessionId, CancellationToken.None);
            if (discardNewRequest) { saved.Draft.Body.Should().Be("topic input retained while unselected"); }
            else
            {
                saved.Draft.Body.Should().BeNull("Kora stayed open, so nothing needed saving yet");
                state.HasUnsentMessages.Should().BeTrue();
            }
            f.Main.BindConversationShutdown(null);
        });
    }

    private sealed class ShutdownAccess(ISessionWorkspaceAccess inner, MainViewModel main) : ISessionWorkspaceAccess
    {
        public bool CanInspect => inner.CanInspect && main.CanRevealPrivatePresentation;
        public bool CanControl => CanInspect && inner.CanControl;
        public bool CanReviewApplicationExit => inner.CanInspect && inner.CanControl && main.CanReviewApplicationExit;
        public long ControlRevision => inner.ControlRevision;
    }
}
