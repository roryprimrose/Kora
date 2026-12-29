using System.Diagnostics;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Communication;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.NativeUxFixture;
using Kora.Testing;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceIssueNavigationTests
{
    [WindowsFact]
    public Task Explicit_manual_open_reads_defaults_but_passive_restore_never_restores_retired_results() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var reader = new Reader();
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            using var diagnostics = new EvidenceWindowController(native.Main, query, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            EvidenceView? shown = null;
            diagnostics.BindWorkbench(responses.PrepareWorkbenchOwner, view =>
            {
                shown = view;
                responses.ShowHostedView(WorkbenchActivity.Audit, view);
            });
            HostRequestRunner.Run(RequestOrigin.LocalUi, diagnostics.Open);
            await diagnostics.OpeningOperation;
            var owner = responses.PrepareWorkbenchOwner();
            try
            {
                shown!.IsNativePresented.Should().BeTrue();
                var model = (EvidenceViewModel)shown.DataContext!;
                reader.Queries.Should().ContainSingle();
                reader.Queries[0].Source.Should().Be(EvidenceSource.AuthorityAudit);
                reader.Queries[0].Order.Should().Be(EvidenceOrder.NewestFirst);
                (reader.Queries[0].UntilUtc - reader.Queries[0].FromUtc).Should().Be(TimeSpan.FromHours(24));
                owner.Hide();
                owner.Show();
                owner.UpdateLayout();
                shown.RefreshPresentation();
                shown.IsNativePresented.Should().BeTrue();
                model.Records.Should().BeEmpty();
                reader.Queries.Should().ContainSingle();
                HostRequestRunner.Run(RequestOrigin.LocalUi, diagnostics.OpenLogs);
                await diagnostics.OpeningOperation;
                model.Source.Should().Be(EvidenceSource.Log);
                reader.Queries.Should().HaveCount(2);
                reader.Queries[1].Severity.Should().Be(EvidenceSeverity.Information);
                (reader.Queries[1].UntilUtc - reader.Queries[1].FromUtc).Should().Be(TimeSpan.FromHours(1));
            }
            finally { owner.Close(); }
        });

    [WindowsFact]
    public Task Actual_wake_cog_reads_child_failure_then_root_errors_with_separate_bounded_pages() =>
        ReadWakeFailureRecordsAsync(inline: false);

    [WindowsFact]
    public Task Actual_wake_inline_link_reads_current_issue_with_body_typography_and_native_retirement() =>
        ReadWakeFailureRecordsAsync(inline: true);

    private static Task ReadWakeFailureRecordsAsync(bool inline) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            var data = new SpeechComponentSetupFixture();
            await using var voice = new HandsFreeVoiceRecognitionService(native.Voice, new RefusingStage(),
                NullLogger<HandsFreeVoiceRecognitionService>.Instance);
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            var call = new FixtureBoundaries.FixtureCallState(CallState.Clear);
            using var policy = new CallCommunicationPolicy(call);
            await using var configuration = new SpeechInputConfigurationService(new InputPreferences(), voice, admission,
                native.Audit, native.Loggers.CreateLogger<SpeechInputConfigurationService>());
            var setup = new SpeechComponentSetupService(new([data.Component]), data.Store, data.RuntimeAdapter,
                native.Audit, native.Loggers.CreateLogger<SpeechComponentSetupService>(), data.Time);
            native.MainLogger = native.Loggers.CreateLogger<MainViewModel>();
            await native.InitializeAsync(null, callState: call, speechComponentSetup: setup,
                voiceRecognition: voice, speechInputConfiguration: configuration);
            var sink = new WindowsSqliteEvidenceSink(native);
            data.RuntimeAdapter.BeforeCheck = () =>
            {
                for (var index = 0; index < 55; index++) { WriteFixtureLog(sink, 900); }
            };
            using (var foreign = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            { WriteFixtureLog(sink, 999); }
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            using var settings = new SettingsWindowController(native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(responses.PrepareWorkbenchOwner,
                view => responses.ShowHostedView(WorkbenchActivity.Settings, view));
            using var diagnostics = new EvidenceWindowController(native.Main, native.Evidence, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            EvidenceView? shown = null;
            diagnostics.BindWorkbench(responses.PrepareWorkbenchOwner, view =>
            {
                shown = view;
                responses.ShowHostedView(WorkbenchActivity.Audit, view);
            });
            diagnostics.Bind();
            settings.ShowFilter("settings.speech-audio.input.automatic-listening", static () => true);
            var owner = responses.PrepareWorkbenchOwner();
            owner.Activate();
            owner.UpdateLayout();
            try
            {
                var automatic = settings.CurrentView!.FindControl<CheckBox>("AutomaticListeningToggle")!;
                await ((AsyncCommand)SettingApply.GetOnCommand(automatic)!).ExecuteAsync();
                native.Main.HasWakeWordFailure.Should().BeTrue();
                native.Main.WakeWordStatus.Should().Contain("Speech data passed its checks").And.NotContain("download");
                native.Main.IsWakeWordOn.Should().BeFalse();
                data.Store.Prepares.Should().Be(1);
                var settingsView = settings.CurrentView
                    ?? throw new InvalidOperationException("The owning Settings view is missing after the wake-word operation.");
                if (inline)
                {
                    HeadlessSession.SetActivation(owner, true);
                    owner.UpdateLayout();
                    var status = settingsView.FindControl<TextBlock>("WakeWordFailureStatus")
                        ?? throw new InvalidOperationException("The current wake failure is not presented.");
                    var feedback = settingsView.FindControl<FeedbackActionsView>("WakeWordStatusActions")
                        ?? throw new InvalidOperationException("The inline wake failure actions are missing.");
                    status.IsEffectivelyVisible.Should().BeTrue();
                    feedback.IsEffectivelyVisible.Should().BeTrue();
                    var frame = feedback.Feedback
                        ?? throw new InvalidOperationException("The current wake failure has no diagnostic action frame.");
                    frame.IsCurrent.Should().BeTrue();
                    var link = feedback.Children.Should().ContainSingle().Which.Should().BeOfType<HyperlinkButton>().Which;
                    link.IsEnabled.Should().BeTrue();
                    link.Focusable.Should().BeTrue();
                    link.Focus().Should().BeTrue();
                    AutomationProperties.GetName(link).Should().Be("Open diagnostics");
                    link.FontSize.Should().Be(status.FontSize);
                    var label = link.Content.Should().BeOfType<TextBlock>().Which;
                    label.FontSize.Should().Be(status.FontSize);
                    label.LineHeight.Should().Be(status.LineHeight);
                    native.Main.WakeWordStatus.Should().NotContain("actions menu");
                    link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await feedback.WhenIdleAsync();
                }
                else
                {
                    var cog = settingsView.GetVisualDescendants().OfType<SettingActionsButton>()
                        .Single(button => string.Equals(button.SettingName, "Listen for Kora", StringComparison.Ordinal));
                    var flyout = cog.Flyout as MenuFlyout
                        ?? throw new InvalidOperationException("The automatic-listening cog has no native action menu.");
                    AsyncCommand command;
                    try
                    {
                        flyout.ShowAt(cog);
                        owner.UpdateLayout();
                        flyout.IsOpen.Should().BeTrue();
                        var item = flyout.Items.OfType<MenuItem>()
                            .Single(entry => Equals(entry.Header, "View diagnostic records"));
                        item.DataContext.Should().BeSameAs(native.Main);
                        item.IsEnabled.Should().BeTrue();
                        item.Command.Should().BeSameAs(native.Main.ViewWakeWordDiagnosticsCommand);
                        command = item.Command as AsyncCommand
                            ?? throw new InvalidOperationException("The opened diagnostic action has no bound asynchronous command.");
                        command.CanExecute(null).Should().BeTrue();
                    }
                    finally { flyout.Hide(); }
                    await command.ExecuteAsync();
                }
                shown.Should().NotBeNull();
                shown!.IsNativePresented.Should().BeTrue();
                owner.PresentedHostedView.Should().BeSameAs(shown);
                var model = (EvidenceViewModel)shown.DataContext!;
                model.Source.Should().Be(EvidenceSource.Audit);
                model.Records.Should().HaveCount(2);
                model.Records.Should().Contain(record => record.Audit!.ReasonCode == "profile-retirement-unconfirmed");
                model.Records.Should().OnlyContain(record => record.Audit!.ActionId == "configuration.speech-input-profile");
                model.IssueScopeDescription.Should().Contain("typed diagnostic audit projection")
                    .And.Contain("not a committed interaction receipt");
                var choiceTrace = model.TraceFilter;
                var choiceRequest = model.Records[0].Host!;
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.SwitchIssueAsync);
                model.Source.Should().Be(EvidenceSource.Log);
                model.TraceFilter.Should().NotBe(choiceTrace);
                var setupRecords = model.Records.ToList();
                AssertPageBounds(model);
                model.CanNext.Should().BeTrue();
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.NextAsync);
                AssertPageBounds(model);
                setupRecords.AddRange(model.Records);
                setupRecords.Select(record => record.EventId).Should().Contain([2, 5803, 102]).And.NotContain(999);
                setupRecords.Should().OnlyContain(record => record.Host!.RequestId != choiceRequest.RequestId);
                setupRecords.Select(record => record.Host!.RequestId).Distinct().Should().ContainSingle();
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.SwitchIssueAsync);
                model.Source.Should().Be(EvidenceSource.Audit);
                model.TraceFilter.Should().Be(choiceTrace);
                model.CanNext.Should().BeFalse();
                model.Source = EvidenceSource.DailyLog;
                model.HasIssueChoice.Should().BeFalse();
                model.Records.Should().BeEmpty();
                model.CanNext.Should().BeFalse();
                native.Voice.StartCalls.Should().Be(0);
                native.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { owner.Close(); }
        });

    [Theory]
    [InlineData("source")]
    [InlineData("privacy")]
    [InlineData("hidden")]
    public Task Attached_response_link_hands_off_scope_and_pagination_until_real_target_retirement(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var current = true;
            var issue = CreateIssue(() => current);
            var reader = new Reader { More = true };
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            var sessions = new SessionsViewModel(native.Sessions, native.Evidence, native.Access,
                NullLogger<SessionsViewModel>.Instance);
            var presentation = new SessionsPresentationOwner(sessions, native.Main);
            var owner = responses.PrepareSessions(sessions, presentation);
            using var diagnostics = new EvidenceWindowController(native.Main, query, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            EvidenceView? shown = null;
            diagnostics.BindWorkbench(responses.PrepareWorkbenchOwner, view =>
            {
                shown = view;
                responses.ShowHostedView(WorkbenchActivity.Audit, view);
            });
            diagnostics.Bind();
            owner.ShowResponse();
            await owner.SessionView.AutomaticSelection;
            owner.Activate();
            owner.UpdateLayout();
            Task? pending = null;
            TaskCompletionSource<EvidenceReadBatch>? held = null;
            try
            {
                native.Main.ReportHostInteractionFailure("Speech setup", "The listening choice was not confirmed.",
                    [ResponseAction.Diagnostics(issue)], () => issue.IsCurrent);
                var source = owner.GetVisualDescendants().OfType<FeedbackActionsView>()
                    .Single(view => ReferenceEquals(view.Feedback, native.Main.ResponseFeedback));
                source.GetVisualAncestors().Should().Contain(owner.SessionView);
                await ClickResponseLinkAsync(owner, native.Main);
                await source.WhenIdleAsync();
                source.IsEffectivelyVisible.Should().BeFalse("Audit hides the actual attached source workspace");
                owner.IsSessionWorkspacePresented.Should().BeFalse();
                issue.IsCurrent.Should().BeTrue();
                var model = (EvidenceViewModel)shown!.DataContext!;
                model.CanSwitchIssue.Should().BeTrue("EndNavigation cancellation belongs to the completed opening, not the retained page");
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.SwitchIssueAsync);
                reader.Queries.Should().Equal(issue.ChoiceQuery!, issue.SetupQuery);
                model.CanNext.Should().BeTrue();
                await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.NextAsync);
                reader.Queries.Should().Equal(issue.ChoiceQuery!, issue.SetupQuery, issue.SetupQuery);
                reader.Checkpoints[0].Should().BeNull();
                reader.Checkpoints[1].Should().BeNull();
                reader.Checkpoints[2].Should().NotBeNull();
                reader.Requests.Should().OnlyContain(request => request.Origin == RequestOrigin.LocalUi && request.InvocationId == null);
                reader.Requests.Select(request => request.RequestId).Distinct().Should().HaveCount(3);
                AssertPageBounds(model);
                var displayed = model.Records;
                var pageCurrent = model.CaptureVoicePage();
                native.Main.CommandText = "Unrelated main notification";
                model.Records.Should().BeSameAs(displayed);
                pageCurrent().Should().BeTrue();
                model.CanSwitchIssue.Should().BeTrue();
                issue.IsCurrent.Should().BeTrue();
                held = new(TaskCreationOptions.RunContinuationsAsynchronously);
                reader.Held = held;
                pending = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, model.NextAsync);
                reader.Queries.Should().HaveCount(4);
                if (boundary is "hidden") { owner.Hide(); }
                else
                {
                    if (boundary is "source") { current = false; }
                    else { native.Access.SetOpen(false); }
                    native.Main.CommandText = "Actual source or private access retirement";
                }
                reader.LastToken.IsCancellationRequested.Should().BeTrue();
                pending.IsCompleted.Should().BeFalse("target retirement must still join the noncooperative retained-page read");
                held.SetResult(reader.Page());
                await pending;
                model.LoadedPageStatus.Should().BeNull();
                model.Records.Should().BeEmpty();
                model.HasIssueChoice.Should().BeFalse();
                model.CanNext.Should().BeFalse();
                reader.Queries.Should().HaveCount(4);
            }
            finally
            {
                try
                {
                    if (held is not null) { held.TrySetResult(reader.Page()); }
                    if (pending is not null) { await pending; }
                }
                finally
                {
                    if (boundary is "privacy") { native.Access.SetOpen(true); }
                    owner.Close();
                    await presentation.CloseOperation;
                }
            }
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Actual_recovery_link_keeps_original_issue_and_does_not_repeat_a_failed_reopening(bool recover) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var context = CreateIssue(static () => true);
            var reader = new Reader();
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            using var diagnostics = new EvidenceWindowController(native.Main, query, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            var present = false;
            EvidenceView? shown = null;
            diagnostics.BindWorkbench(responses.PrepareWorkbenchOwner, view =>
            {
                shown = view;
                if (present) { responses.ShowHostedView(WorkbenchActivity.Audit, view); }
            });
            diagnostics.Bind();
            var owner = responses.PrepareWorkbenchOwner();
            owner.ShowResponse();
            owner.Activate();
            owner.UpdateLayout();
            try
            {
                native.Main.ReportHostInteractionFailure("Original speech issue", "Automatic listening was not confirmed.",
                    [ResponseAction.Diagnostics(context, offerRecovery: true)], () => context.IsCurrent);
                await ClickResponseLinkAsync(owner, native.Main);
                reader.Queries.Should().BeEmpty();
                native.Main.ResponseTitle.Should().Be("Activity history");
                native.Main.ResponseActions.Should().ContainSingle().Which.DiagnosticIssue.Should().BeSameAs(context);
                present = recover;
                await ClickResponseLinkAsync(owner, native.Main);
                if (recover)
                {
                    shown!.IsNativePresented.Should().BeTrue();
                    reader.Queries.Should().Equal(context.ChoiceQuery!);
                    var model = (EvidenceViewModel)shown.DataContext!;
                    model.Status.Should().Contain("Listening-choice records").And.NotContain("retired");
                    await FluentActions.Awaiting(() => HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice, model.NextAsync))
                        .Should().ThrowAsync<InvalidOperationException>();
                    reader.Queries.Should().ContainSingle();
                    reader.Requests.Should().OnlyContain(request => request.Origin == RequestOrigin.LocalUi
                        && request.InvocationId == null && request.RequestId != context.ChoiceQuery!.RequestId);
                }
                else
                {
                    native.Main.ResponseActions.Should().BeEmpty("a persistent native opening failure must not create another retry loop");
                    reader.Queries.Should().BeEmpty();
                }
                native.Voice.StartCalls.Should().Be(0);
            }
            finally { owner.Close(); }
        });

    [Theory]
    [InlineData("source")]
    [InlineData("filter")]
    [InlineData("hidden")]
    [InlineData("completed")]
    [InlineData("opening-token")]
    public Task Native_context_retirement_clears_and_joins_ignoring_reads_without_late_publication(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var current = true;
            var issue = CreateIssue(() => current);
            var held = new TaskCompletionSource<EvidenceReadBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
            var reader = new Reader { Held = held };
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            using var diagnostics = new EvidenceWindowController(native.Main, query, native.Access,
                NullLogger<EvidenceViewModel>.Instance, native.Access);
            EvidenceView? shown = null;
            var presentations = new List<EvidenceSource>();
            diagnostics.BindWorkbench(responses.PrepareWorkbenchOwner, view =>
            {
                presentations.Add(((EvidenceViewModel)view.DataContext!).Source);
                shown = view;
                responses.ShowHostedView(WorkbenchActivity.Audit, view);
            });
            diagnostics.Bind();
            var owner = responses.PrepareWorkbenchOwner();
            owner.ShowResponse();
            owner.Activate();
            owner.UpdateLayout();
            Task? opening = null;
            try
            {
                native.Main.ReportHostInteractionFailure("Speech setup", "The listening choice was not confirmed.",
                    [ResponseAction.Diagnostics(issue)], () => issue.IsCurrent);
                opening = ClickResponseLinkAsync(owner, native.Main);
                await reader.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), native.Token);
                presentations.Should().Equal(EvidenceSource.Audit);
                var model = (EvidenceViewModel)shown!.DataContext!;
                if (boundary is "completed")
                {
                    held.SetResult(reader.Page());
                    await opening;
                    model.Records.Should().ContainSingle();
                    current = false;
                    native.Main.CommandText = "source changed";
                }
                else
                {
                    if (boundary is "filter") { model.Source = EvidenceSource.Log; }
                    else if (boundary is "hidden") { owner.Hide(); }
                    else if (boundary is "opening-token")
                    {
                        native.Main.ReportHostInteractionFailure("Opening withdrawn", "The original opening request was withdrawn.", []);
                    }
                    else { current = false; native.Main.CommandText = "source changed"; }
                    reader.LastToken.IsCancellationRequested.Should().BeTrue();
                    opening.IsCompleted.Should().BeFalse("cancellation is not the physical reader join");
                    held.SetResult(reader.Page());
                    await opening;
                }
                model.Records.Should().BeEmpty();
                model.LoadedPageStatus.Should().BeNull();
                model.HasIssueChoice.Should().BeFalse();
                model.CanNext.Should().BeFalse();
                reader.Queries.Should().ContainSingle();
            }
            finally
            {
                try
                {
                    if (reader.Queries.Count > 0) { held.TrySetResult(reader.Page()); }
                    if (opening is not null) { await opening; }
                }
                finally { owner.Close(); }
            }
        });

    [Theory]
    [InlineData(EvidencePageStatus.MissingOrRemoved)]
    [InlineData(EvidencePageStatus.Partial)]
    [InlineData(EvidencePageStatus.Unavailable)]
    public Task Missing_issue_records_never_expand_to_a_different_scope(EvidencePageStatus status) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true);
            await native.InitializeAsync();
            var issue = CreateIssue(static () => true);
            var reader = new Reader { Status = status };
            var query = new DurableEvidenceQuery(reader, native.Access, TimeProvider.System, NullLogger<DurableEvidenceQuery>.Instance);
            var model = new EvidenceViewModel(query, static () => true, NullLogger<EvidenceViewModel>.Instance);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => model.ReadIssueAsync(issue, static () => true));
            reader.Queries.Should().Equal(issue.ChoiceQuery!);
            model.Records.Should().BeEmpty();
            model.Status.Should().Contain("No related records were returned").And.Contain(status.ToString())
                .And.Contain("a complete outcome is not confirmed").And.NotContain("End of");
            model.Close();
        });

    private static async Task ClickResponseLinkAsync(ResponseWindow owner, MainViewModel main)
    {
        HeadlessSession.SetActivation(owner, true);
        owner.UpdateLayout();
        owner.IsActive.Should().BeTrue("the headless native activation must be acknowledged before clicking");
        owner.IsVisible.Should().BeTrue("the original response window must be visible");
        var frame = main.ResponseFeedback
            ?? throw new InvalidOperationException("The current response feedback frame is missing before the native click.");
        var feedback = owner.GetVisualDescendants().OfType<FeedbackActionsView>()
            .Single(view => ReferenceEquals(view.Feedback, frame));
        feedback.IsEffectivelyVisible.Should().BeTrue("the original feedback controls must actually be presented");
        frame.IsCurrent.Should().BeTrue("the original response feedback must still be current");
        var link = feedback.Children.OfType<HyperlinkButton>().Single();
        link.IsEnabled.Should().BeTrue();
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await feedback.WhenIdleAsync();
    }

    private static void AssertPageBounds(EvidenceViewModel model)
    {
        model.Records.Count.Should().BeLessThanOrEqualTo(EvidencePage.MaximumRecords);
        model.LoadedPageStatus.Should().NotBeNull();
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(model.Records).Length.Should().BeLessThanOrEqualTo(EvidencePage.MaximumBytes);
    }

    private static DiagnosticIssueContext CreateIssue(Func<bool> current)
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var setup = DiagnosticIssueContext.Scope.Capture()!;
        using var child = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request, [new(root.Activity!.Context)]);
        return new(setup, DiagnosticIssueContext.Scope.Capture(), preferChoice: true, current);
    }

    private static void WriteFixtureLog(WindowsSqliteEvidenceSink sink, int eventId)
    {
        var host = HostActivity.RequireCurrent();
        sink.WriteDiagnostic(new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow, eventId, null, "Information",
            "fixture.issue", "Fixture issue observation", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
            [], TraceSnapshot.Capture(host.Activity), host.Request, null));
    }

    private sealed class RefusingStage : IHandsFreeAudioStage
    {
        public bool IsAvailable => true;
        public bool SupportsProfile(string assistantName, SpeechInputSelection selection) =>
            string.Equals(assistantName, "Kora", StringComparison.Ordinal)
                && selection == SpeechInputProfileCatalogue.NativeWakeSelection;
        public Task<IAsyncDisposable> PrepareProfileAsync(string assistantName, SpeechInputSelection selection,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Fixture profile selection refused.");
        public Task<IHandsFreeAudioSession> OpenAsync(HandsFreeAudioBinding binding, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No capture is admitted by this fixture.");
    }

    private sealed class InputPreferences : ISpeechInputPreferences
    {
        public SpeechInputSelection? Load() => null;
        public SpeechInputSelection? ReadBack() => null;
        public void BeginWrite() => throw new InvalidOperationException("The refused profile cannot reach preference writes.");
        public void Save(SpeechInputSelection selection) => throw new InvalidOperationException("No preference write admitted.");
        public void ConfirmWrite() => throw new InvalidOperationException("No preference write admitted.");
    }

    private sealed class Reader : IEvidenceReader
    {
        internal List<EvidenceQuery> Queries { get; } = [];
        internal List<HostRequest> Requests { get; } = [];
        internal List<EvidenceReadCheckpoint?> Checkpoints { get; } = [];
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<EvidenceReadBatch>? Held { get; set; }
        internal CancellationToken LastToken { get; private set; }
        internal EvidencePageStatus? Status { get; init; }
        internal bool More { get; init; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            Requests.Add(request);
            Checkpoints.Add(checkpoint);
            LastToken = cancellationToken;
            Started.TrySetResult();
            return Held is null ? ValueTask.FromResult(Page()) : new(Held.Task);
        }
        internal EvidenceReadBatch Page()
        {
            var query = Queries.Last();
            var record = new EvidenceRecord(new(query.Source, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, null, null, null, null, "Error", "fixture.issue", 102,
                "Fixture issue failure", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, []);
            EvidenceCandidate[] candidates = Status is null
                ? [new(new(1, query.Source, record.Reference.Id.Value.ToString("D"), -1), record)] : [];
            return new(new(1, 1, 1, 1), candidates, candidates.LastOrDefault()?.Position, More, false, Status);
        }
    }
}
