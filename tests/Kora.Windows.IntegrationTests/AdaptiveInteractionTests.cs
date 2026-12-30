using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Visuals;
using Kora.Controls;
using Kora.Core;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class AdaptiveInteractionTests
{
    private static readonly bool[] ComposerLayoutModes = [true, false];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothComposerLayoutsKeepTheWholePresenceBorderAcrossFocusAndWorkChanges(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var feed = new ComposerPresenceFeed();
            f.Native.Main.BindPresenceActivity(feed);
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            f.Model.ComposerBody = "unsent message";
            var composer = window.SessionView.FindControl<TextBox>("SessionComposer")!;
            var border = composer.GetVisualAncestors().OfType<Border>().First();
            border.Should().BeOfType<PresenceBorder>();
            var presence = (PresenceBorder)border;
            var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi);
            var turn = new ConversationCancellationTarget(Guid.NewGuid(), request, new(1), new(1),
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5));

            foreach (var expanded in ComposerLayoutModes)
            {
                if (!expanded) { await f.Run("collapse conversation"); }
                window.UpdateLayout();
                window.IsExpanded.Should().Be(expanded);
                composer.GetVisualAncestors().OfType<Border>().First().Should().BeSameAs(border);
                HeadlessSession.SetActivation(window, true);
                composer.Focus().Should().BeTrue();
                feed.Raise(new(turn, ConversationExecutionPhase.Running));
                Dispatcher.UIThread.RunJobs();
                presence.State.Should().Be(AssistantState.Executing);
                window.FindControl<Button>("CloseWorkbench")!.Focus().Should().BeTrue();
                HeadlessSession.SetActivation(window, false);
                feed.Raise(new(turn, ConversationExecutionPhase.Terminal));
                Dispatcher.UIThread.RunJobs();
                presence.State.Should().Be(f.Native.Main.PresenceState).And.NotBe(AssistantState.Executing);
                border.BorderThickness.Should().Be(new Thickness(1));
                border.CornerRadius.Should().Be(new CornerRadius(8));
                border.IsEffectivelyVisible.Should().BeTrue();
                var send = window.SessionView.FindControl<Button>("SubmitMessage")!;
                send.GetVisualAncestors().Should().Contain(border);
                var sendOrigin = send.TranslatePoint(default, border)!.Value;
                (sendOrigin.X + send.Bounds.Width).Should().BeLessThan(border.Bounds.Width);
                (sendOrigin.Y + send.Bounds.Height).Should().BeLessThan(border.Bounds.Height);
                composer.Text.Should().Be("unsent message");
                AutomationProperties.GetName(composer).Should().Be("Unsent message for the selected conversation");
            }
            f.Admission.Calls.Should().Be(0);
            f.Native.Voice.StartCalls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ExpandedWorkspaceHasNoOrdinaryInactivityTimerAndHideKeepsUnsentInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            f.Model.ComposerBody = "kept while hidden";
            var window = f.Window!;
            await f.Native.Main.SetEscapeHidesKoraAsync(Kora.Core.Configuration.EscapeHidesKoraMode.Both);
            // The legacy response timer has no injected clock; inspect its scheduling state, not wall time.
            var inactivity = (PresentationInactivityTimeout)typeof(ResponseWindow).GetField("responseInactivity",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            inactivity.IsScheduled.Should().BeFalse();
            await f.Run("what power action is pending");
            inactivity.IsScheduled.Should().BeFalse();
            window.IsSessionListPresented.Should().BeTrue();
            window.Activate();
            window.Focus();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.IsVisible.Should().BeFalse();
            f.Model.ComposerBody.Should().Be("kept while hidden");
            await f.Run("show sessions");
            f.Window.Should().BeSameAs(window);
            f.Model.ComposerBody.Should().Be("kept while hidden");
        });
    }

    [Fact]
    public async Task DisposalReentrantWithNativeOpeningRetiresTheOriginalSessionOwner()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var retired = false;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((_, _) =>
            {
                if (retired) { return; }
                retired = true;
                f.Sessions.Dispose();
            });
            await f.Run("show sessions");
            f.Window!.IsVisible.Should().BeFalse();
            f.Model.CanRead.Should().BeFalse();
            f.Model.Sessions.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task TrayVoiceAndButtonsReuseResponseWindowAndPreservePerSessionBuffers()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<ResponseWindow>((_, _) => opens++);
            await f.Run("what power action is pending");
            await f.Settle();
            await f.Run("show me the current sessions");
            await f.Settle();
            var window = f.Window!;
            var model = f.Model;
            opens.Should().Be(1, "ordinary feedback and expanded sessions use the same native window");
            window.IsExpanded.Should().BeTrue();
            window.CanResize.Should().BeTrue();
            model.SelectedSessionRecord.Should().NotBeNull("the compact window opened the most recently active session");
            model.ConversationMessages.Should().BeEmpty();
            model.SessionFilter.Should().Be(SessionListFilter.All);
            model.Sessions.Count(row => row.Authority.IsActive).Should().BeGreaterThanOrEqualTo(3);
            var first = model.Sessions[0];
            var last = model.Sessions[^1];
            last.Authority.SessionId.Should().Be(f.Done!.Authority.SessionId);
            await f.Run("select the top session");
            model.SelectedSessionRecord.Should().Be(first);
            model.Status.Should().BeEmpty("selecting a session is routine");
            model.ConversationMessages.Should().BeEmpty();
            model.ComposerBody = "first conversation unsent";
            await f.Run("select the last session");
            model.SelectedSessionRecord.Should().Be(last);
            model.ComposerBody.Should().BeEmpty();
            model.CanCompose.Should().BeFalse("the last session is in Done");
            await f.Run("select the third session");
            model.SelectedSessionRecord.Should().Be(model.Sessions[2]);
            model.CanCompose.Should().BeTrue();
            model.ComposerBody = "third conversation unsent";
            await f.Run("select the first session");
            model.ComposerBody.Should().Be("first conversation unsent");
            var authority = model.SelectedSessionRecord!.Authority;

            window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.IsExpanded.Should().BeFalse();
            window.CanResize.Should().BeTrue();
            model.ComposerBody.Should().Be("first conversation unsent");
            f.Native.Main.ShowSessions();
            await f.Sessions.InteractionOperation;
            opens.Should().Be(1);
            window.IsExpanded.Should().BeTrue();
            window.SessionView.FindControl<TextBox>("SessionComposer")!.Text.Should().Be(model.ComposerBody);
            var rows = model.Sessions.ToArray();
            await model.RefreshWorkAsync();
            model.Sessions.Should().Equal(rows, "background work refresh must not reorder the presented page");
            (await f.Native.Interactions.ReadMetadataAsync(authority.SessionId, f.Native.Token)).Authority.Should().Be(authority);

            window.FindControl<Button>("ShowCurrentInteraction").Should().BeNull("the session replaces the separate response surface");
            window.FindControl<Button>("CurrentInteractionActivity").Should().BeNull();
            window.FindControl<Button>("SessionsActivity")!.Classes.Should().Contain("active");
            model.ComposerBody.Should().Be("first conversation unsent");
            await f.Run("show sessions");
            window.IsSessionListPresented.Should().BeTrue();
            opens.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("filter")]
    [InlineData("collapse")]
    [InlineData("collapse-return")]
    [InlineData("hide-return")]
    [InlineData("owner")]
    [InlineData("privacy")]
    [InlineData("dispose")]
    public async Task CapturedOrdinalCannotSelectAReplacementAfterItsSourceChanges(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var model = f.Model;
            var captured = f.Sessions.CaptureSessionSelection(3, static () => true);
            switch (boundary)
            {
                case "refresh": await model.RefreshAsync(); break;
                case "filter": model.SessionFilter = SessionListFilter.Done; break;
                case "collapse": await f.Run("collapse conversation"); break;
                case "collapse-return":
                    await f.Run("collapse conversation");
                    await f.Run("show sessions");
                    break;
                case "hide-return":
                    await f.Native.Main.SetEscapeHidesKoraAsync(Kora.Core.Configuration.EscapeHidesKoraMode.Both);
                    var window = f.Window!;
                    window.Activate();
                    window.Focus();
                    window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                    await f.Run("show sessions");
                    break;
                case "owner": f.Native.Access.SetOpen(false); f.Native.Access.SetOpen(true); break;
                case "privacy":
                    f.Native.Main.CloseForObservedPrivacyEvent("Synthetic adaptive privacy closure", hidePresentation: true);
                    await f.Native.Main.PrivacyClosureTask;
                    break;
                case "dispose": f.Sessions.Dispose(); break;
            }
            // Collapsing opens the most recent chat; a captured ordinal must still never change the selection.
            var current = model.SelectedSessionRecord;
            await captured();
            model.SelectedSessionRecord.Should().Be(current);
            if (current is null)
            {
                model.ConversationMessages.Should().BeEmpty();
                model.ComposerBody.Should().BeEmpty();
            }
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task OutOfRangeOrUnpresentedOrdinalsNeverCreateOrSelectTargetsAndDoneReadsNeverResume()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("select the third session");
            f.Native.Main.ResponseBody.Should().Contain("Show your sessions first");
            await f.Run("show sessions");
            var current = f.Model.SelectedSessionRecord;
            await f.Run("select the twenty-fifth session");
            f.Model.SelectedSessionRecord.Should().Be(current, "an out-of-range ordinal never changes the session");
            f.Native.Main.ResponseBody.Should().Contain("couldn't find that session in the list");
            f.Model.SessionFilter = SessionListFilter.Done;
            // The filter change replaced the presented list; join the chat it opened before reading again.
            await f.Window!.SessionView.AutomaticSelection;
            await f.Model.RefreshAsync();
            var target = f.Model.Sessions.Single(row => row.Authority.SessionId == f.Done!.Authority.SessionId);
            var rows = f.Model.Sessions.ToArray();
            await f.Sessions.CaptureSessionSelection(Array.IndexOf(rows, target) + 1, static () => true)();
            f.Model.SelectedSessionRecord.Should().Be(target);
            f.Model.CanCompose.Should().BeFalse();
            f.Window!.SessionView.FindControl<Button>("ReadActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Window.SessionView.Operation;
            f.Model.HistoryRecords.Should().NotBeEmpty();
            (await f.Native.Interactions.ReadMetadataAsync(target.Authority.SessionId, f.Native.Token))
                .Authority.Should().Be(target.Authority);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task PrivacyRevokesBothModesAndClearsPrivateInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var original = f.Model;
            original.ComposerBody = "private memory";
            var window = f.Window!;
            f.Native.Access.SetOpen(false);
            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic adaptive privacy closure", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            window.IsVisible.Should().BeFalse();
            original.ComposerBody.Should().BeEmpty();
            original.CanRead.Should().BeFalse();
            original.ConversationMessages.Should().BeEmpty();
        });
    }

    private sealed class Fixture(bool voice = false, bool screenshots = false) : IDisposable
    {
        internal NativeUxFixtureSession Native { get; } = new(ScratchParent(), silentCaption: !voice, syntheticVoice: voice);
        internal NoAdmission Admission { get; } = new();
        internal SessionsWindowController Sessions { get; private set; } = null!;
        private ResponseWindowController? responses;
        private WorkspaceSurfaceCommandController? commands;
        private SettingsWindowController? settings;
        private EvidenceWindowController? history;
        private DetailWindowController? details;
        internal ResponseWindow? Window { get; private set; }
        internal SessionsPresentationOwner? Owner { get; private set; }
        internal DetailWindowController Details => details!;
        internal WorkspaceSurfaceCommandController Commands => commands!;
        private TaskCompletionSource? navigationStarted;
        private readonly HashSet<SessionsViewModel> presentedModels = new(ReferenceEqualityComparer.Instance);
        internal SessionsViewModel Model => (SessionsViewModel)Window!.SessionView.DataContext!;
        internal SessionWorkspaceEntry Conversation { get; private set; } = null!;
        internal SessionWorkspaceEntry? Done { get; private set; }

        internal async Task Initialize(Kora.Application.Diagnostics.DurableEvidenceQuery? evidence = null,
            ISetupDependencyProbe? readinessProbe = null, Kora.Core.Communication.ICallStateService? callState = null,
            bool firstLaunch = false)
        {
            await Native.InitializeAsync(null, callState: callState, modelProbe: readinessProbe, firstLaunch: firstLaunch);
            // Conversation cases use the synthetic admission owner below, not an installed model.
            Native.Main.HostedModelsEnabled = true;
            await Native.Main.PreferenceUpdate;
            Conversation = await Native.Sessions.CreateAsync(new("First topic"), RequestOrigin.LocalUi, Native.Token);
            foreach (var name in new[] { "Second topic", "Third topic" })
            { await Native.Sessions.CreateAsync(new(name), RequestOrigin.LocalUi, Native.Token); }
            Done = await Native.Sessions.CreateAsync(new("Completed topic"), RequestOrigin.LocalUi, Native.Token);
            await Native.Sessions.ChangeLifecycleAsync(Done.Authority.SessionId, Done.Authority.Generation,
                false, RequestOrigin.LocalUi, Native.Token);
            var conversation = new SessionConversationService(Native.Interactions, Native.Interactions,
                Native.Sessions, Native.Access, Admission, TimeProvider.System, NullLogger<SessionConversationService>.Instance);
            details = new(Native.Documents, Native.Main, NullLogger<DetailWindowController>.Instance,
                NullLogger<NativeDetailRenderer>.Instance, NullLogger<StaticHtmlDetailRenderer>.Instance);
            details.BindHistoryAccess(() => Native.Access.CanInspect);
            responses = new(Native.Main, NullLogger<ResponseWindowController>.Instance, details);
            Sessions = new(Native.Main, Native.Sessions, evidence ?? Native.Evidence, Native.Access,
                NullLogger<SessionsViewModel>.Instance, details: details, conversation: conversation,
                screenshots: screenshots ? new SessionScreenshotReader(Native.Interactions) : null);
            Sessions.CreateInteraction = (model, owner) =>
            {
                presentedModels.Add(model);
                Owner = owner;
                return Window = responses.PrepareSessions(model, owner);
            };
            Sessions.Bind();
            responses.PrepareDetailsHost = Sessions.PrepareDetailsHost;
            commands = new(Native.Main, Native.Access, Sessions);
            Native.Main.WorkspaceSurfaceRequested += _ => { navigationStarted?.TrySetResult(); return Task.CompletedTask; };
            commands.Bind();
        }

        internal Task SelectConversation() =>
            Model.SelectAsync(Model.Sessions.Single(row => row.Authority == Conversation.Authority));

        internal void BindHistory(Kora.Application.Diagnostics.DurableEvidenceQuery query)
        {
            var window = Window!;
            settings = new(Native.Main, NullLogger<SettingsWindowController>.Instance);
            history = new(Native.Main, query, Native.Access, NullLogger<EvidenceViewModel>.Instance, Native.Access);
            history.Bind();
            history.BindWorkbench(() => window, view => window.ShowHostedView(
                ((EvidenceViewModel)view.DataContext!).IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            Commands.BindManagement(settings, evidenceController: history);
        }

        internal EvidenceViewModel History => (EvidenceViewModel)Window!.PresentedHostedView
            .Should().BeOfType<EvidenceView>(Native.Main.ResponseBody).Which.DataContext!;

        internal async Task Run(string phrase)
        {
            var earlier = Window?.SessionView.Operation;
            Native.Main.CommandText = phrase;
            await Native.Main.RunTypedCommand.ExecuteAsync();
            // Navigation and the compact window's most-recent-chat opening can start from dispatcher jobs after the
            // command returns. Join only operations this command started, never one a test is deliberately holding.
            for (var round = 0; round < 4; round++)
            {
                var interaction = Sessions.InteractionOperation;
                await interaction;
                Dispatcher.UIThread.RunJobs();
                var view = Window?.SessionView.Operation;
                var viewStarted = view is not null && !ReferenceEquals(view, earlier);
                if (viewStarted) { earlier = view; await view!; Dispatcher.UIThread.RunJobs(); }
                if (!viewStarted && ReferenceEquals(interaction, Sessions.InteractionOperation)) { return; }
            }
        }

        // Re-presenting an already open chat re-reads it in the background; wait (bounded) until it settles.
        internal async Task Settle()
        {
            for (var spin = 0; !Model.CanRead && spin < 200; spin++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }
            Model.CanRead.Should().BeTrue("the background re-read settles");
        }

        internal async Task RunVoice(string phrase)
        {
            Native.Main.BindVoiceOwnershipGate(static () => true);
            await Native.Main.SetVoiceConsentAsync(true);
            await Native.Main.BeginPushToTalkAsync();
            await Native.Main.EndPushToTalkAsync();
            navigationStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Native.Voice.PublishTranscript(Native.Main.AssistantName + ", " + phrase);
            await navigationStarted.Task.WaitAsync(Native.Token);
#pragma warning disable VSTHRD003 // Join the exact navigation started by this fixture's published transcript.
            await Commands.NavigationOperation;
#pragma warning restore VSTHRD003
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            commands?.Dispose();
            history?.Dispose();
            settings?.Dispose();
            Sessions?.Dispose();
            foreach (var model in presentedModels) { CloseAndJoinStoreWork(model); }
            responses?.Dispose();
            details?.Dispose();
            Native.Dispose();
        }

        private static string ScratchParent()
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            return parent;
        }

        // The controller drops presented models without closing them, so their list reloads and close saves can
        // still hold the interaction store when the native fixture deletes it. Callers dispose synchronously on the
        // UI thread and the join resumes there, so run dispatcher jobs instead of blocking.
        private static void CloseAndJoinStoreWork(SessionsViewModel model)
        {
            model.Close();
            var join = model.JoinStoreWorkAsync();
            var deadline = Environment.TickCount64 + 30_000;
            while (!join.IsCompleted)
            {
                if (Environment.TickCount64 > deadline)
                { throw new TimeoutException("Presented sessions store work did not finish before fixture disposal."); }
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(1);
            }
#pragma warning disable VSTHRD002 // The join already completed; this only observes its outcome.
            join.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        }
    }

    private sealed class ComposerPresenceFeed : IConversationExecutionFeed
    {
        public event Action<ConversationExecutionStatus>? RunningConversationChanged;
        public bool IsExecutionProgressCurrent(ConversationExecutionStatus observation) => true;
        internal void Raise(ConversationExecutionStatus observation) => RunningConversationChanged?.Invoke(observation);
    }

    private sealed class NoAdmission : IModelTurnAdmission
    {
        internal int Calls { get; private set; }
        internal bool AllowUnavailable { get; set; }
        public bool IsQuiescent => true;
        public Task<ModelTurnAdmission> AdmitAsync(ModelTurnChoice choice, ModelContextEnvelope context,
            ModelHandoffReview? review, CancellationToken token)
        {
            Calls++;
            if (AllowUnavailable) { return Task.FromResult(new ModelTurnAdmission(
                new(ModelTurnOutcome.Unavailable, ModelTurnReason.GenerationNotEnabled))); }
            throw new InvalidOperationException("Navigation must never admit model execution.");
        }
    }
}
