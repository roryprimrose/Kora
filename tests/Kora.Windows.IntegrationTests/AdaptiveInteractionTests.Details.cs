using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Controls;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Commands;
using Kora.Core.Dependencies;
using Kora.Windows.Storage;
using Kora.Core.Auditing;
using Kora.Core.Voice;
using Kora.Application.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    private static readonly string[] ExactDetailBodies = ["first exact result source", "second exact result source"];
    private static readonly string[] EvidenceDetailCommands = ["show session logs", "show session audit"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopeningExactWideResultRestoresItsUnwrappedReadingPositionWithoutResubmission(bool exactSource)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = new string('x', 240) + "\n" + string.Join('\n', Enumerable.Range(0, 40)
                .Select(index => $"Original line {index:D2}"));
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            var original = f.Model.ConversationMessages.Should().ContainSingle(f.Model.ConversationStatus).Which;
            f.Model.ComposerBody = "independent unsent conversation";
            await f.Model.OpenConversationDetailAsync(original);
            f.Window!.UpdateLayout();
            var view = f.Window.SessionView;
            var first = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            first.FindControl<CheckBox>("SourceToggle")!.IsChecked = exactSource;
            first.FindControl<CheckBox>("ReadingTextToggle")!.IsChecked = !exactSource;
            first.FindControl<CheckBox>("WrapTextToggle")!.IsChecked = false;
            var reader = first.FindControl<TextBox>("ContentReader")!;
            reader.CaretIndex = 320;
            f.Window.UpdateLayout();
            var viewport = reader.GetVisualDescendants().OfType<ScrollViewer>().Single();
            viewport.Offset = new(450, 180);
            f.Window.UpdateLayout();
            var offset = viewport.Offset;
            offset.X.Should().BeGreaterThan(0);
            offset.Y.Should().BeGreaterThan(0);
            var calls = f.Admission.Calls;

            view.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            reader.Text.Should().BeEmpty();
            reader.SelectedText.Should().BeEmpty();
            view.DetailsVisible.Should().BeFalse();
            await f.Run("show me the detailed results");
            Dispatcher.UIThread.RunJobs();
            f.Window.UpdateLayout();
            var restored = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            restored.Should().NotBeSameAs(first, "reopen re-admits the exact result instead of retaining hidden text");
            restored.FindControl<CheckBox>("SourceToggle")!.IsChecked.Should().Be(exactSource);
            restored.FindControl<CheckBox>("ReadingTextToggle")!.IsChecked.Should().Be(!exactSource);
            restored.FindControl<CheckBox>("WrapTextToggle")!.IsChecked.Should().BeFalse();
            var restoredReader = restored.FindControl<TextBox>("ContentReader")!;
            restoredReader.TextWrapping.Should().Be(TextWrapping.NoWrap);
            restoredReader.Text.Should().Be(original.Body);
            restoredReader.CaretIndex.Should().Be(320);
            var restoredViewport = restoredReader.GetVisualDescendants().OfType<ScrollViewer>().Single();
            restoredViewport.Offset.X.Should().BeApproximately(offset.X, 1);
            restoredViewport.Offset.Y.Should().BeApproximately(offset.Y, 1);
            f.Model.ComposerBody.Should().Be("independent unsent conversation");
            f.Model.ConversationMessages.Should().ContainSingle().Which.Should().Be(original);
            f.Admission.Calls.Should().Be(calls, "reopening is not a new conversation submission or model operation");

            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic reader-position retirement", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            restoredReader.Text.Should().BeEmpty();
            reader.Text.Should().BeEmpty();
            view.DetailsVisible.Should().BeFalse();
            await view.ShowAvailableDetailsAsync(f.Model);
            view.GetVisualDescendants().OfType<DetailContentView>().Should().BeEmpty();
            f.Admission.Calls.Should().Be(calls);
        });
    }

    [Fact]
    public async Task ExactMessageLinksShareOneResizablePaneAndHidePreservesTheComposer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var view = f.Window!.SessionView;
            view.FindControl<Button>("ShowSessionDetails").Should().BeNull("Details opens from each message, not the session header");
            f.Model.CanShowDetails.Should().BeFalse("metadata selection cannot claim unread message details");
            f.Admission.AllowUnavailable = true;
            var submitted = 0;
            foreach (var body in ExactDetailBodies)
            {
                f.Model.ComposerBody = body;
                await f.Model.SubmitConversationAsync();
                submitted++;
                f.Model.ConversationMessages.Should().HaveCount(submitted, "every completed turn stays visible");
                var retained = f.Model.ConversationMessages[^1];
                retained.Body.Should().Be(body);
                retained.Outcome.Should().Be(ModelTurnOutcome.Unavailable);
            }
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            f.Model.ConversationMessages.Should().HaveCount(2, f.Model.ConversationStatus);
            f.Model.CanShowDetails.Should().BeTrue(f.Model.DetailsAvailability);
            f.Model.ComposerBody = "keep this unsent";
            var messages = f.Model.ConversationMessages.ToArray();
            var detailWindows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<DetailWindow>((_, _) => detailWindows++);
            await f.Model.OpenConversationDetailAsync(messages[0]);
            f.Window.IsExpanded.Should().BeTrue();
            view.DetailsVisible.Should().BeTrue();
            f.Window.MinWidth.Should().Be(320, "narrow workbench layouts switch between session and Details");
            f.Window.UpdateLayout();
            var firstReader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            firstReader.FindControl<TextBox>("ContentReader")!.Text.Should().Be(messages[0].Body);
            view.FindControl<TextBox>("SessionComposer")!.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<GridSplitter>("DetailsDivider")!.IsVisible.Should().BeTrue();

            await f.Model.OpenConversationDetailAsync(messages[1]);
            f.Window.UpdateLayout();
            firstReader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            var secondReader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            secondReader.FindControl<TextBox>("ContentReader")!.Text.Should().Be(messages[1].Body);
            detailWindows.Should().Be(0, "session details must not create another native window");
            f.Model.ComposerBody.Should().Be("keep this unsent");
            var sourceToggle = secondReader.FindControl<CheckBox>("SourceToggle")!;
            sourceToggle.IsChecked = true;
            var readerText = secondReader.FindControl<TextBox>("ContentReader")!;
            readerText.CaretIndex = 5;
            var split = view.FindControl<Grid>("ReadingPanes")!;
            split.ColumnDefinitions[0].Width = new(2, GridUnitType.Star);
            split.ColumnDefinitions[2].Width = new(1, GridUnitType.Star);
            view.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            secondReader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            view.DetailsVisible.Should().BeFalse();
            f.Model.CanShowDetails.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("keep this unsent");

            await f.Run("collapse conversation");
            await f.Run("show me the detailed results");
            f.Window.UpdateLayout();
            f.Window.IsExpanded.Should().BeTrue();
            view.DetailsVisible.Should().BeTrue();
            view.GetVisualDescendants().OfType<DetailContentView>().Single()
                .FindControl<TextBox>("ContentReader")!.Text.Should().Be(messages[1].Body);
            var restored = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            restored.FindControl<CheckBox>("SourceToggle")!.IsChecked.Should().BeTrue();
            restored.FindControl<TextBox>("ContentReader")!.CaretIndex.Should().Be(5);
            split.ColumnDefinitions[0].Width.Value.Should().Be(2);
            f.Model.ComposerBody.Should().Be("keep this unsent");
        });
    }

    [Fact]
    public async Task SessionSwitchAndPrivacyRevokeContentWithoutRetargetingThePreviousResult()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "private original";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            f.Model.ConversationMessages.Should().ContainSingle(f.Model.ConversationStatus);
            await f.Model.OpenConversationDetailAsync(f.Model.ConversationMessages.Single());
            f.Window!.SessionView.DetailsVisible.Should().BeTrue(f.Model.ConversationStatus);
            f.Window.UpdateLayout();
            var reader = f.Window!.SessionView.GetVisualDescendants().OfType<DetailContentView>().Single();
            await f.Model.SelectAsync(f.Model.Sessions.First(row => row.Authority != f.Conversation.Authority));
            f.Window.SessionView.DetailsVisible.Should().BeFalse();
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            f.Model.CanShowDetails.Should().BeFalse();
            f.Native.Main.CloseForObservedPrivacyEvent("Synthetic Details retirement", hidePresentation: true);
            await f.Native.Main.PrivacyClosureTask;
            f.Window.IsVisible.Should().BeFalse();
            f.Model.ConversationMessages.Should().BeEmpty();
        });
    }

    [Fact]
    public async Task SessionLogAndAuditCommandsReuseTheirMatchingWorkbenchPaneWithoutModelDispatch()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            var selected = f.Model.SelectedSessionRecord!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(
                ((EvidenceViewModel)view.DataContext!).IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            EvidenceView? original = null;
            foreach (var command in EvidenceDetailCommands)
            {
                await f.Run(command);
                var view = window.PresentedHostedView.Should().BeOfType<EvidenceView>(f.Native.Main.ResponseBody).Which;
                original ??= view;
                view.Should().BeSameAs(original);
                var model = (EvidenceViewModel)view.DataContext!;
                model.HasPage.Should().BeTrue(f.Native.Main.ResponseBody);
                model.SessionFilter.Should().Be(selected.Authority.SessionId.Value.ToString("D"));
                model.Source.Should().Be(command.Contains("logs", StringComparison.Ordinal)
                    ? EvidenceSource.Log : EvidenceSource.AuthorityAudit);
                model.Period.Should().Be("Any time");
                model.Severity.Should().BeNull();
                window.ActiveActivity.Should().Be(model.IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit);
                window.ShowSessions(false, activate: false);
                model.HasPage.Should().BeFalse("leaving the destination releases its private page");
            }
            f.Admission.Calls.Should().Be(0);
            Dispatcher.UIThread.RunJobs();
        });
    }

    [Fact]
    public async Task CurrentResponseDetailsNameTheirOwnSourceAndDoNotRetargetTheSelectedComposer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var selected = f.Model.SelectedSessionRecord;
            f.Model.ComposerBody = "do not submit or move";
            await f.Run("what version are you running");
            await f.Native.Main.OpenCurrentResponseDetailsAsync();
            f.Window!.SessionView.DetailsVisible.Should().BeTrue(f.Native.Main.Transcript);
            f.Window.SessionView.FindControl<TextBlock>("DetailsHeading")!.Text.Should().Contain("not the selected conversation");
            f.Model.SelectedSessionRecord.Should().BeSameAs(selected);
            f.Model.ComposerBody.Should().Be("do not submit or move");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task LateEvidenceValidationCannotClearAReplacementAndSourceLossClearsTheExactDisplayedBuffer()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var view = f.Window!.SessionView;
            var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken retired = default;
            var first = new SessionEvidenceDetail(EvidenceSource.Log,
                new(EvidencePageStatus.Available, [], null, [], "first private evidence"));
            view.ShowEvidence(first, () => true, token =>
            { retired = token; return pending.Task; }).Should().BeTrue();
            var firstBody = EvidenceText(view);
            var validation = view.RevalidateEvidenceAsync();
            view.HideDetails();
            retired.IsCancellationRequested.Should().BeTrue();
            var second = new SessionEvidenceDetail(EvidenceSource.AuthorityAudit,
                new(EvidencePageStatus.Available, [], null, [], "second private evidence"));
            view.ShowEvidence(second, () => true, _ => Task.FromResult(false)).Should().BeTrue();
            var secondBody = EvidenceText(view);
            firstBody.Text.Should().BeNull();
            pending.SetResult(false);
            await validation;
            view.DetailsVisible.Should().BeTrue();
            secondBody.Text.Should().Contain("second private evidence").And.NotContain("first private evidence");
            await view.RevalidateEvidenceAsync();
            view.DetailsVisible.Should().BeFalse();
            secondBody.Text.Should().BeNull();
            f.Admission.Calls.Should().Be(0);
        });
    }

    private static NamedTextBlock EvidenceText(SessionInteractionView view) =>
        view.FindControl<ContentControl>("DetailsContent")!.Content.Should().BeOfType<ScrollViewer>()
            .Which.Content.Should().BeOfType<NamedTextBlock>().Which;

    [Fact]
    public async Task VoiceSessionLogsReadBackTheExactTargetAndDisplayOnlyItsBoundedLogs()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice: true);
            var speech = new LogReadbackSpeech();
            f.Native.SpeechOverride = speech;
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var target = f.Model.SelectedSessionRecord!;
            var sink = new WindowsSqliteEvidenceSink(f.Native);
            sink.Initialize();
            SeedLog(sink, target.Authority.SessionId, "private selected log body");
            SeedLog(sink, new(Guid.NewGuid()), "other session log body");
            f.Model.ComposerBody = "unsent text stays here";
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var evidence = new EvidenceWindowController(f.Native.Main, f.Native.Evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            evidence.Bind();
            evidence.BindWorkbench(() => window, view => window.ShowHostedView(
                ((EvidenceViewModel)view.DataContext!).IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: evidence);
            await f.RunVoice("show session logs");
            var view = window.PresentedHostedView.Should().BeOfType<EvidenceView>(f.Native.Main.ResponseBody).Which;
            var logs = (EvidenceViewModel)view.DataContext!;
            logs.HasPage.Should().BeTrue(f.Native.Main.ResponseBody);
            logs.Source.Should().Be(EvidenceSource.Log);
            logs.SessionFilter.Should().Be(target.Authority.SessionId.Value.ToString("D"));
            window.ActiveActivity.Should().Be(WorkbenchActivity.Logs);
            logs.Records.Should().Contain(record => string.Equals(record.Text, "private selected log body", StringComparison.Ordinal));
            logs.Records.Should().OnlyContain(record => record.Host!.SessionId == target.Authority.SessionId);
            logs.Records.Should().NotContain(record => string.Equals(record.Text, "other session log body", StringComparison.Ordinal));
            speech.Texts.Should().ContainSingle().Which.Should().Be(
                "Show diagnostic logs for the selected session: " + (target.Metadata?.Name.Value ?? "Unnamed conversation")
                + ". Display only. Log contents will not be spoken.");
            speech.Texts.Should().NotContain(text => text.Contains("private selected log body", StringComparison.Ordinal));
            f.Model.ComposerBody.Should().Be("unsent text stays here");
            using var inspection = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            var audits = await f.Native.Evidence.QueryAsync(new()
            { Source = EvidenceSource.Audit, ActionId = "session.logs.read" }, null, f.Native.Token);
            audits.Records.Should().Contain(record => record.Audit!.Outcome == SecurityAuditOutcome.Succeeded
                && record.Audit.Initiator == SecurityAuditInitiator.VoiceCommand
                && record.Audit.TargetId == target.Authority.SessionId.Value.ToString("D")
                && record.Host!.Origin == RequestOrigin.ActivatedVoice);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoiceLogInputRetirementAcrossTheAwaitedReadCannotDiscloseLateContent(bool changeSelection)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture(voice: true);
            f.Native.SpeechOverride = new LogReadbackSpeech();
            var sink = new WindowsSqliteEvidenceSink(f.Native);
            sink.Initialize();
            var reader = new HeldLogReader(new WindowsSqliteEvidenceReader(sink));
            var evidence = new DurableEvidenceQuery(reader, f.Native.Access, TimeProvider.System,
                NullLogger<DurableEvidenceQuery>.Instance);
            await f.Initialize(evidence);
            await f.Run("show sessions");
            await f.Run("select the first session");
            var original = f.Model.SelectedSessionRecord!;
            SeedLog(sink, original.Authority.SessionId, "late private log body");
            var window = f.Window!;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            using var controller = new EvidenceWindowController(f.Native.Main, evidence, f.Native.Access,
                NullLogger<EvidenceViewModel>.Instance, f.Native.Access);
            controller.Bind();
            controller.BindWorkbench(() => window, view => window.ShowHostedView(
                ((EvidenceViewModel)view.DataContext!).IsLogs ? WorkbenchActivity.Logs : WorkbenchActivity.Audit, view));
            f.Commands.BindManagement(settings, evidenceController: controller);
            var operation = f.RunVoice("show session logs");
            await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), f.Native.Token);
            reader.Request!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            if (changeSelection)
            {
                await f.Model.SelectAsync(f.Model.Sessions.First(row => row.Authority != original.Authority));
            }
            else { f.Native.Main.CommandText = "replacement private input"; }
            reader.Release.SetResult();
            await operation;
            var logs = (EvidenceViewModel)window.PresentedHostedView.Should().BeOfType<EvidenceView>().Which.DataContext!;
            logs.Records.Should().BeEmpty();
            logs.HasPage.Should().BeFalse();
            f.Model.EvidenceDetails.Should().BeEmpty();
            window.SessionView.DetailsVisible.Should().BeFalse();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothDiagnosticReadersPreserveVoiceOriginAndRejectUnscopedOrInvokedVoice(bool segmented)
    {
        using var f = new Fixture();
        var sink = new WindowsSqliteEvidenceSink(f.Native);
        sink.Initialize();
        var session = new HostId<SessionIdentity>(Guid.NewGuid());
        SeedLog(sink, session, "original scoped log");
        SeedLog(sink, new(Guid.NewGuid()), "foreign log");
        IEvidenceReader reader = segmented
            ? new WindowsSegmentedEvidenceReader((read, token) =>
            { token.ThrowIfCancellationRequested(); return read(new("voice-logs", 1, [new("active", 0, sink)])); })
            : new WindowsSqliteEvidenceReader(sink);
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Desktop, HostOperation.Request);
        var query = new EvidenceQuery { Source = EvidenceSource.Log, SessionId = session };
        var page = await reader.ReadAsync(query, null, voice.Request, DateTimeOffset.UtcNow, f.Native.Token);
        page.Candidates.Should().ContainSingle().Which.Record.Text.Should().Be("original scoped log");
        foreach (var refused in new[] { query with { SessionId = null }, query with { Source = EvidenceSource.All },
            query with { Source = EvidenceSource.Audit }, query with { Source = EvidenceSource.DailyLog } })
        {
            var read = async () => await reader.ReadAsync(refused, null, voice.Request, DateTimeOffset.UtcNow, f.Native.Token);
            await read.Should().ThrowAsync<InvalidOperationException>();
        }
        using var invoked = HostActivity.BeginRoot(new(voice.Request.RequestId, voice.Request.SessionId,
            voice.Request.TaskId, RequestOrigin.ActivatedVoice, new(Guid.NewGuid())),
            HostActivityLayer.Desktop, HostOperation.Request);
        var invocationRead = async () => await reader.ReadAsync(query, null, invoked.Request, DateTimeOffset.UtcNow, f.Native.Token);
        await invocationRead.Should().ThrowAsync<InvalidOperationException>();
    }

    private static void SeedLog(WindowsSqliteEvidenceSink sink, HostId<SessionIdentity> session, string text)
    {
        using var producer = HostActivity.BeginRoot(new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        sink.WriteDiagnostic(new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow, 12345, "Observed", "Information",
            "session.logs.test", text, new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), [],
            TraceSnapshot.Capture(producer.Activity), producer.Request, null, producer.CorrelationId));
    }

    private sealed class HeldLogReader(IEvidenceReader source) : IEvidenceReader
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal HostRequest? Request { get; private set; }
        public async ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken token)
        {
            Request = request;
            Started.TrySetResult();
            await Release.Task.WaitAsync(token);
            return await source.ReadAsync(query, checkpoint, request, now, token);
        }
    }

    private sealed class LogReadbackSpeech : ITextToSpeechService
    {
        private static readonly SpeechVoice Voice = new("fixture.logs", "Synthetic log readback", "en-US", SpeechVoiceGender.Female);
        private static readonly AudioOutputDevice Output = new("fixture.logs", "Synthetic output; no audio");
        internal List<string> Texts { get; } = [];
        public bool IsSpeaking => false;
        public SpeechPlaybackFrame PlaybackFrame => SpeechPlaybackFrame.Inactive;
        public void InvalidateOutput() { }
        public IReadOnlyList<SpeechProvider> GetProviders() =>
            [new(SpeechProviderIds.Windows, "Synthetic speech", "No native speech", true, true, null, Voice.Id)];
        public IReadOnlyList<SpeechVoice> GetVoices() => [Voice];
        public SpeechVoice GetDefaultVoice() => Voice;
        public IReadOnlyList<AudioOutputDevice> GetOutputDevices() => [Output];
        public AudioOutputDevice GetDefaultOutputDevice() => Output;
        public Task SpeakAsync(string text, SpeechVoice voice, AudioOutputDevice outputDevice, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); Texts.Add(text); return Task.CompletedTask; }
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InstallProviderAsync(string providerId, IProgress<SpeechProviderInstallProgress> progress, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No provider installation in this fixture.");
        public Task RemoveProviderAsync(string providerId, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No provider removal in this fixture.");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ExactEvidenceRevalidationDoesNotRetargetNewRowsAndSourceRemovalRetiresThePane()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var subject = f.Model.SelectedSessionRecord!.Authority.SessionId;
            var sink = new WindowsSqliteEvidenceSink(f.Native);
            sink.Initialize();
            var id = Guid.NewGuid();
            void Seed(Guid identity, string text)
            {
                using var producer = HostActivity.BeginRoot(
                    new(new(Guid.NewGuid()), subject, new(Guid.NewGuid()), RequestOrigin.LocalUi),
                    HostActivityLayer.Desktop, HostOperation.Request);
                sink.WriteDiagnostic(new(1, new(identity), DateTimeOffset.UtcNow, 12345, "Observed", "Information",
                    "session.details.test", text, new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), [],
                    TraceSnapshot.Capture(producer.Activity), producer.Request, null, producer.CorrelationId));
            }
            Seed(id, "first exact source record");
            // The seed's span arrives later under buffered delivery and would change the snapshot's related segment.
            await f.Native.FlushEvidenceAsync();
            // Session commands open the Logs workbench; the inline pane is read through its own Read session logs action.
            (await f.Model.ReadEvidenceDetailsAsync(EvidenceSource.Log)).Should().BeTrue(f.Model.Status);
            var snapshot = f.Model.EvidenceDetails.Single();
            snapshot.Page.Records.Should().ContainSingle(record => record.Reference.Id.Value == id);
            var view = f.Window!.SessionView;
            var body = EvidenceText(view);
            Seed(Guid.NewGuid(), "later result must not replace the first");
            await view.RevalidateEvidenceAsync();
            view.DetailsVisible.Should().BeTrue();
            body.Text.Should().Contain("first exact source record").And.NotContain("later result");
            sink.PruneOrdinaryDiagnostics(DateTimeOffset.MaxValue, f.Native.Token).Logs.Should().BeGreaterThan(0);
            await view.RevalidateEvidenceAsync();
            view.DetailsVisible.Should().BeFalse();
            body.Text.Should().BeNull();
            f.Model.EvidenceDetails.Should().BeEmpty();
            f.Model.Status.Should().Contain("changed or are no longer available");
            f.Admission.Calls.Should().Be(0);
        });
    }
}
