using Avalonia.Controls;
using AwesomeAssertions;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Storage;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ConversationShutdownGuardTests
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
                access, new UnavailableModelAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            sessions.Bind();
            ConversationShutdownGuard.Bind(f.Main, sessions);
            using var questions = new NativeQuestionHost(f.Interactions, TimeProvider.System, NullLogger<NativeQuestionViewModel>.Instance);
            using var lifecycle = new ApplicationLifecycleController(f.Main, conversation, f.Queue, questions, new(f.Tasks),
                new(NullLogger<NativeDetailRenderer>.Instance),
                () => throw new InvalidOperationException("Private work must not be shown during quarantined Exit."));
            ResponseWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => window = view);
            if (loaded)
            {
                sessions.Open();
                var model = (SessionsViewModel)window!.SessionView.DataContext!;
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
                f.Main.TrayInputStatus.Should().Be("The requests review did not confirm that closing can continue. Review the current closing notice.");
            }
            f.Main.BindConversationShutdown(null);
        });
    }

    [Fact]
    public async Task ProductionShutdownSavesUnselectedConversationTextOnlyOnExitWithoutAsking()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            var access = new ShutdownAccess(f.Access, f.Main);
            await using var conversation = new SessionConversationService(f.Interactions, f.Interactions, f.Sessions,
                access, new UnavailableModelAdmission(), TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            await using var sessions = new SessionsWindowController(f.Main, f.Sessions, f.Evidence, access,
                NullLogger<SessionsViewModel>.Instance, conversation: conversation);
            sessions.Bind();
            ConversationShutdownGuard.Bind(f.Main, sessions);
            ResponseWindow? workspace = null;
            using var sessionOpened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((view, _) => workspace = view);
            sessions.Open();
            var state = (SessionsViewModel)workspace!.SessionView.DataContext!;
            await state.RefreshAsync();
            var topic = state.Sessions.First(row => row.Authority.IsActive);
            await state.SelectAsync(topic);
            state.ComposerBody = "topic input retained while unselected";
            await state.SelectAsync(null);
            state.ComposerBody.Should().BeEmpty();
            state.HasUnsentMessages.Should().BeTrue();
            var beforeExit = await f.Interactions.ReadConversationDraftAsync(topic.Authority.SessionId, TestContext.Current.CancellationToken);
            beforeExit.Draft.Body.Should().BeNull("editing and switching conversations do not save unsent text");
            state.DecideComposerDraft = () => throw new InvalidOperationException("Saved topic text needs no discard review.");
            var closed = false;
            f.Main.WindowActionRequested += (_, action) => closed |= action == WindowAction.Close;
            await f.Main.ExitAsync();
            closed.Should().BeTrue();
            var saved = await f.Interactions.ReadConversationDraftAsync(topic.Authority.SessionId, TestContext.Current.CancellationToken);
            saved.Draft.Body.Should().Be("topic input retained while unselected");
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
