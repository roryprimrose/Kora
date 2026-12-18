using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Application.Diagnostics;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task Protected_call_allows_manual_sidebar_read_but_typed_activity_opening_does_not_read()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var calls = new ActivityCalls();
            await f.Initialize(callState: calls);
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions);
            var ownership = new DesktopInstanceOwnershipBridge();
            var access = new DesktopEvidenceAccess(ownership, f.Native.Main);
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main,
                new DurableEvidenceQuery(reader, access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            window.BindEvidenceNavigation(evidence.Open);
            f.Commands.BindManagement(settings, evidenceController: evidence);
            calls.Start();
            await f.Native.Main.CallClosureTask;
            Dispatcher.UIThread.RunJobs();
            f.Native.Main.IsProtectedCall.Should().BeTrue();
            f.Native.Main.CanRevealPrivatePresentation.Should().BeTrue();
            var sidebar = window.FindControl<Button>("AuditActivity")!;
            sidebar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.PresentedHostedView.Should().BeNull();
            f.Native.Main.ResponseBody.Should().Contain("isn't ready").And.NotContain("call").And.NotContain("unlock");
            ownership.BindCallbacks(_ => Task.CompletedTask, _ => Task.FromResult(true));
            sidebar.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var view = window.PresentedHostedView.Should().BeOfType<EvidenceView>().Which;
            await evidence.OpeningOperation;
            reader.Queries.Should().ContainSingle();
            reader.Queries.Clear();
            window.ShowSessions(false, activate: false);
            await f.Settle();
            f.Model.ComposerBody = "Kora, open activity history";
            await f.Model.SubmitConversationAsync(null, voice: true);
            window.PresentedHostedView.Should().BeNull();
            f.Model.ComposerBody = "show today's denied actions";
            await f.Model.SubmitConversationAsync();
            window.PresentedHostedView.Should().BeNull();
            f.Model.ComposerBody = "open activity history";
            await f.Model.SubmitConversationAsync();
            window.PresentedHostedView.Should().BeSameAs(view);
            window.ActiveActivity.Should().Be(WorkbenchActivity.Audit);
            ((EvidenceViewModel)view.DataContext!).HasPage.Should().BeFalse();
            reader.Queries.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    private sealed class ActivityCalls : ICallStateService
    {
        public CallState CurrentState { get; private set; } = CallState.Clear;
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        internal void Start()
        {
            CurrentState = CallState.Active;
            StateChanged?.Invoke(this, new(CurrentState));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActivityHistoryAliasReadsAuditDefaultsThenSearchesTodaysCommittedDenialsFromChatOrVoice(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "test request with unavailable provider";
            await f.Model.SubmitConversationAsync();
            var window = f.Window!;
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions);
            var query = new DurableEvidenceQuery(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance);
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, query, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access, time: f.Native.Time);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            async Task Run(string phrase)
            {
                if (voice) { await f.RunVoice(phrase); }
                else
                {
                    f.Model.ComposerBody = phrase;
                    await f.Model.SubmitConversationAsync();
                }
            }

            await Run("open activity history");
            var view = window.PresentedHostedView.Should().BeOfType<EvidenceView>().Which;
            var model = (EvidenceViewModel)view.DataContext!;
            reader.Queries.Should().ContainSingle();
            model.HasPage.Should().BeTrue();
            model.Source.Should().Be(EvidenceSource.AuthorityAudit);
            window.ShowSessions(false, activate: false);
            await Run("show today's denied actions");
            reader.Queries.Should().HaveCount(2);
            var search = reader.Queries.Last();
            reader.Requests.Last().Origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            search.Source.Should().Be(EvidenceSource.AuthorityAudit);
            search.SessionId.Should().BeNull();
            search.AuditOutcome.Should().Be(SecurityAuditOutcome.Denied);
            search.FromUtc.Should().Be(new DateTimeOffset(search.UntilUtc!.Value.LocalDateTime.Date).ToUniversalTime());
            var result = (EvidenceViewModel)window.PresentedHostedView!.DataContext!;
            window.PresentedHostedView.FindControl<TabControl>("HistoryTabs").Should().BeNull();
            result.Records.Should().NotBeEmpty().And.OnlyContain(record => record.Audit!.Outcome == SecurityAuditOutcome.Denied);
            result.Select(result.Records[0]);
            ActivityDisplay.Summary(result.Records[0]).Should().Contain("Denied").And.Contain("Committed interaction audit")
                .And.NotContain("test request with unavailable provider").And.NotContain("kora-evidence:");
            result.SelectionDetails.Should().NotContain("test request with unavailable provider").And.NotContain("kora-evidence:");
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecentDiagnosticsFromChatOrVoiceShowInformationForOnlyTheSelectedConversation(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            var speech = new LogReadbackSpeech();
            f.Native.SpeechOverride = speech;
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var target = f.Model.SelectedSessionRecord!;
            var sink = new WindowsSqliteEvidenceSink(f.Native);
            sink.Initialize();
            SeedLog(sink, target.Authority.SessionId, "selected log");
            SeedLog(sink, new(Guid.NewGuid()), "other log");
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            if (voice) { await f.RunVoice("show recent diagnostics"); }
            else
            {
                f.Model.ComposerBody = "show recent diagnostics";
                await f.Model.SubmitConversationAsync();
            }
            var view = window.PresentedHostedView.Should().BeOfType<EvidenceView>().Which;
            var model = (EvidenceViewModel)view.DataContext!;
            model.Source.Should().Be(EvidenceSource.Log);
            model.Period.Should().Be("Last hour");
            view.FindControl<TabControl>("HistoryTabs").Should().BeNull();
            model.Records.Should().OnlyContain(record => record.Host!.SessionId == target.Authority.SessionId);
            var selectedLog = model.Records.Single(record => string.Equals(record.Text, "selected log", StringComparison.Ordinal));
            model.Select(selectedLog);
            ActivityDisplay.Summary(selectedLog).Should().Contain("Information");
            model.SelectionDetails.Should().Contain("selected log").And.NotContain("other log");
            if (voice) { speech.Texts.Should().ContainSingle().Which.Should().Contain("Display only").And.NotContain("selected log"); }
            else { speech.Texts.Should().BeEmpty(); }
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConversationHistoryPromptCompletesAnExactBoundedReadWithoutAnotherSubmission(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "retained exact history source";
            await f.Model.SubmitConversationAsync();
            var request = f.Model.ConversationMessages.Single().Request;
            f.Model.ComposerBody = "independent pending input";
            if (voice) { await f.RunVoice("show me the conversation history for this session"); }
            else { await f.Run("show me the conversation history for this session"); }
            f.Window!.IsExpanded.Should().BeTrue();
            f.Model.ConversationMessages.Should().ContainSingle().Which.Request.Should().Be(request);
            f.Model.ShowsConversationStatus.Should().BeFalse("reading a conversation is routine");
            f.Model.ComposerBody.Should().Be("independent pending input");
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PresenceSettingsPromptShowsAndFocusesTheExistingSubsectionWithoutChangingSettings(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            f.Commands.BindManagement(settings);
            f.Model.ComposerBody = "keep while inspecting presence";
            var display = f.Native.Main.IsPresenceDisplayEnabled;
            var timeout = f.Native.Main.PresenceTimeoutSeconds;
            if (voice) { await f.RunVoice("show me the settings for the Kora presence"); }
            else { await f.Run("show me the settings for the Kora presence"); }
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var view = (SettingsView)window.PresentedHostedView!;
            view.FindControl<Kora.Controls.SettingsBrowser>("SettingsTabs")!.SelectedItem.Should().Be(view.FindControl<Kora.Controls.SettingsPage>("AppearanceTab"));
            view.FindControl<TextBlock>("PresenceHeading")!.IsFocused.Should().BeTrue();
            f.Native.Main.IsPresenceDisplayEnabled.Should().Be(display);
            f.Native.Main.PresenceTimeoutSeconds.Should().Be(timeout);
            f.Model.ComposerBody.Should().Be("keep while inspecting presence");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task ThisSessionHistoryPromptRefusesMissingSelectionInsteadOfChoosingAnotherSession()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            // A name search without matches is the only presented state with no chat selected.
            f.Model.SessionNameQuery = "No matching conversation";
            await f.Model.SearchSessionNamesAsync();
            f.Model.Sessions.Should().BeEmpty();
            f.Model.SelectedSessionRecord.Should().BeNull();
            await f.Run("show me the conversation history for this session");
            f.Model.SelectedSessionRecord.Should().BeNull();
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Native.Main.ResponseBody.Should().Contain("Choose a session first");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuditHistoryPromptDisplaysBoundedCommittedAuditWithoutReadingDiagnosticsOrRetargetingChat(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            f.Model.ComposerBody = "independent audit inspection input";
            var speech = f.Native.Voice.StartCalls;
            if (voice) { await f.RunVoice("show me the audit history"); }
            else { await f.Run("show me the audit history"); }
            var view = (EvidenceView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            var model = (EvidenceViewModel)view.DataContext!;
            window.ActiveActivity.Should().Be(WorkbenchActivity.Audit);
            model.Source.Should().Be(EvidenceSource.AuthorityAudit);
            model.SessionFilter.Should().BeEmpty();
            model.Status.Should().Contain("Showing the application's committed authority audit, one native page at a time.");
            model.Records.Should().NotBeEmpty().And.OnlyContain(record => record.Reference.Source == EvidenceSource.AuthorityAudit);
            model.ResultText.Should().NotBeEmpty();
            f.Model.ComposerBody.Should().Be("independent audit inspection input");
            f.Model.SelectedSessionRecord!.Authority.Should().Be(f.Conversation.Authority);
            f.Admission.Calls.Should().Be(0);
            if (!voice) { f.Native.Voice.StartCalls.Should().Be(speech); }
        });
    }

    [Fact]
    public async Task ActivatedVoiceSessionAuditRetainsTheExactSelectedScopeWithoutNativeChannelRelabelling()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice: true);
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "one retained request for audit inspection";
            await f.Model.SubmitConversationAsync();
            var session = f.Model.SelectedSessionRecord!;
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(
                ((EvidenceViewModel)view.DataContext!).IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            await f.RunVoice("show session audit");
            var audit = (EvidenceViewModel)window.PresentedHostedView.Should().BeOfType<EvidenceView>(f.Native.Main.ResponseBody)
                .Which.DataContext!;
            window.ActiveActivity.Should().Be(WorkbenchActivity.Audit);
            audit.Source.Should().Be(EvidenceSource.AuthorityAudit);
            audit.SessionFilter.Should().Be(session.Authority.SessionId.Value.ToString("D"));
            audit.Records.Should().NotBeEmpty().And.OnlyContain(record => record.Reference.Source == EvidenceSource.AuthorityAudit);
            f.Model.SelectedSessionRecord!.Authority.Should().Be(session.Authority);
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(false, "input")]
    [InlineData(true, "input")]
    [InlineData(false, "hide-return")]
    [InlineData(true, "hide-return")]
    [InlineData(false, "minimize")]
    [InlineData(true, "minimize")]
    [InlineData(false, "privacy")]
    [InlineData(true, "privacy")]
    public async Task LateAuditPromptReadKeepsItsOriginalChannelAndCannotDiscloseAfterRetirement(bool voice, string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice);
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var reader = new RequestAuditReader((ICommittedAuthorityAuditReader)f.Native.Interactions) { Hold = true };
            var query = new DurableEvidenceQuery(reader, f.Native.Access, f.Native.Time, NullLogger<DurableEvidenceQuery>.Instance);
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, query, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            var command = voice ? f.RunVoice("show me the audit history") : f.Run("show me the audit history");
            await reader.Entered.Task;
            var view = (EvidenceView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            var model = (EvidenceViewModel)view.DataContext!;
            try
            {
                switch (boundary)
                {
                    case "input": f.Native.Main.CommandText = "different original request"; break;
                    case "hide-return": window.Hide(); f.Native.Main.ShowApplication(); break;
                    case "minimize": window.WindowState = WindowState.Minimized; break;
                    case "privacy": f.Native.Access.SetOpen(false); break;
                }
                command.IsCompleted.Should().BeFalse("withdrawn admission cannot release the original physical read");
                if (boundary is "input" or "hide-return" or "minimize")
                { reader.HeldCancellation.IsCancellationRequested.Should().BeTrue("known input or native withdrawal cancels the read but still joins it"); }
                model.Records.Should().BeEmpty();
                model.ResultText.Should().BeEmpty();
                reader.Requests.Should().ContainSingle().Which.Origin.Should().Be(
                    voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
                reader.Queries.Should().ContainSingle().Which.Source.Should().Be(EvidenceSource.AuthorityAudit);
            }
            finally { reader.Release.TrySetResult(); }
            await command;
            model.Records.Should().BeEmpty();
            model.ResultText.Should().BeEmpty();
            model.Status.Should().NotContain("Application-wide committed authority audit");
            f.Admission.Calls.Should().Be(0);
        });
    }
}
