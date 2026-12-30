using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceDiagnosticStatementsTests
{
    [Theory]
    [InlineData(128, "ExitSubmittedWorkRetrying", "retrying the stop request")]
    [InlineData(129, "ExitClosingThroughHostShutdown", "couldn't stop current requests")]
    [InlineData(130, "ExitStopAttemptOutlastedLimit", "time limit while waiting")]
    [InlineData(131, "ExitLateStopAttemptFailed", "failed after the time limit")]
    [InlineData(4314, "ExitPastUnconfirmedEarlierWork", "earlier work unconfirmed")]
    [InlineData(4315, "ExitWithUnconfirmedOutcome", "couldn't confirm the result")]
    public void ShutdownWarningsExplainWhatWasStillUnconfirmedEvenWithoutTimingOrExceptionFields(int id, string name, string expected)
    {
        var record = Record(id < 200 ? "Kora.Application.ViewModels.MainViewModel" : "Kora.Application.Hosting.SessionConversationService",
            id, ("ExceptionType", "private-value"), ("ExitPhase", "private-value")) with { EventName = name, Level = "Warning", Text = null };
        var statement = ActivityDisplay.Statement(record);
        statement.Should().Contain(expected).And.NotContain("private").And.NotContain("exited").And.NotContain("unavailable");
        ActivityDisplay.CopyDetails(record, statement).Should().Contain("Statement: " + statement).And.Contain("Result: Warning")
            .And.NotContain("private-value").And.NotContain("ViewModel").And.NotContain("SessionConversationService");
        ActivityDisplay.Details(record with { EventName = null, Reference = new(EvidenceSource.DailyLog, new(Guid.NewGuid())) })
            .Should().Contain(statement);
        ActivityDisplay.Statement(record with { EventName = "FutureEvent" }).Should().NotContain(expected).And.NotContain("FutureEvent");
    }

    [Fact]
    public void AuditSummariesKeepMessageAcceptanceSeparateFromSendingAndKeepUnknownCodesInReferences()
    {
        static EvidenceRecord Receipt(string action, SecurityAuditOutcome outcome, string? reason = null) =>
            Record("Kora.Application.Auditing.LoggerSecurityAuditLog", 151) with
            {
                Reference = new(EvidenceSource.AuthorityAudit, new(Guid.NewGuid())),
                Audit = new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, action, outcome,
                    SecurityAuditInitiator.LocalUser, "message", reasonCode: reason),
            };
        var denied = Receipt("conversation.credential-rejected", SecurityAuditOutcome.Denied, "credential-like-content");
        ActivityDisplay.Statement(denied).Should().Be("The message was blocked. The message appeared to contain sign-in details.");
        ActivityDisplay.Statement(Receipt("conversation.submit", SecurityAuditOutcome.Succeeded))
            .Should().Be("Kora accepted a message for processing.");
        ActivityDisplay.Statement(Receipt("conversation.execution", SecurityAuditOutcome.Succeeded))
            .Should().Be("Kora prepared to send the message.");
        ActivityDisplay.Statement(Receipt("conversation.cancel-request", SecurityAuditOutcome.Succeeded))
            .Should().Contain("Work may still be running").And.NotContain("stopped");
        ActivityDisplay.Statement(Receipt("conversation.answer", SecurityAuditOutcome.Unknown, "invalidproviderresponse"))
            .Should().Contain("couldn't verify the AI reply").And.Contain("Check work").And.NotContain("was blocked");
        var unknown = Receipt("future.private-action", SecurityAuditOutcome.Denied, "credential-like-content");
        ActivityDisplay.Details(unknown).Should().Contain("not allowed").And.NotContain("private").And.NotContain("sign-in");
        AuditRecordDetails.Create(unknown).References.Should().Contain("future.private-action").And.Contain("credential-like-content");
    }

    [Fact]
    public void TimingAndPresenceUseOnlyTheRecordedPhaseAndBoundedMeasurements()
    {
        var timing = Record("Kora.Desktop", 304) with
        {
            EventName = "StartupPhaseTiming",
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["StartupPhase"] = new(EvidenceValueKind.Text, "InteractionStoreInitialization"),
                ["PhaseMilliseconds"] = new(EvidenceValueKind.Real, "4.12"),
                ["SinceManagedEntryMilliseconds"] = new(EvidenceValueKind.Real, "654"),
            },
        };
        ActivityDisplay.Statement(timing).Should().Be("Startup: Opening saved interactions (4.12 ms).");
        var speech = timing with
        {
            Category = "Kora.Windows.Audio.KokoroTextToSpeechProvider", EventId = 209, EventName = "PhaseFinished",
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["Phase"] = new(EvidenceValueKind.Text, "voice-loading"),
                ["ElapsedMilliseconds"] = new(EvidenceValueKind.Real, "NaN"),
                ["Succeeded"] = new(EvidenceValueKind.Boolean, "false"),
            },
        };
        ActivityDisplay.Statement(speech).Should().Be("Loading the Kokoro voice failed.");
        var presence = timing with
        {
            Category = "Kora.Application.Visuals.PresenceRenderWorker", EventId = 1, EventName = "RenderTransition",
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["State"] = new(EvidenceValueKind.Text, "private"),
                ["RequestedVisible"] = new(EvidenceValueKind.Boolean, "true"),
                ["PositiveOpacityPresented"] = new(EvidenceValueKind.Boolean, "false"),
            },
        };
        ActivityDisplay.Statement(presence).Should().Be("Presence display: no visible frame was presented.");
        var privacy = Record("Kora.Windows.Session.WindowsPrivacyObservationService", 209) with
        {
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["Reason"] = new(EvidenceValueKind.Text, "Polling"),
                ["QueryStartedTimestamp"] = new(EvidenceValueKind.WholeNumber, "200000"),
                ["QueryCompletedTimestamp"] = new(EvidenceValueKind.WholeNumber, "200050"),
                ["TimestampFrequency"] = new(EvidenceValueKind.WholeNumber, "10000"),
            },
        };
        ActivityDisplay.Statement(privacy).Should().Be("Scheduled Windows session and microphone permission check took 5 ms.");
    }

    [Fact]
    public void ModelAndScriptResultsDistinguishReviewFromExecutionAndIncludeSafeRecovery()
    {
        var model = Record("Kora.Application.Dependencies.ModelTurnHost", 1780,
            ("ModelTurnOutcome", "Unavailable"), ("ModelTurnReason", "SavedOptionUnavailable"));
        ActivityDisplay.Statement(model).Should().Contain("Choose an available model in the chat.").And.NotContain("SavedOptionUnavailable");
        var review = Record("Kora.Application.Dependencies.ModelProviderHandoffWorkflow", 1, ("Outcome", "Approved"))
            with { EventName = "Result" };
        ActivityDisplay.Statement(review).Should().Contain("approved, not yet confirmed sent").And.NotContain("succeeded");
        var script = Record("Kora.Windows.Scripts.WindowsScriptHost", 1, ("Outcome", "CompletedWithErrors"))
            with { EventName = "RunFinished" };
        ActivityDisplay.Statement(script).Should().Contain("finished with errors").And.Contain("Check the effects");
        var unknown = Record("Kora.Application.Configuration.PrivateCategory", 1, ("Reason", "private-reason")) with
        { EventName = "PrivateEvent", Level = "Warning", Text = "{Reason}" };
        ActivityDisplay.Statement(unknown).Should().Be("Diagnostic log: the message contains a value Kora can't show.");
        ActivityDisplay.Category(unknown).Should().BeNull();
        var linked = unknown with { Trace = FailureReports()[0].Trace, Text = null };
        ActivityDisplay.Statement(linked).Should().Be("Conversation request handling: no message is available on this page.");
        ActivityDisplay.Result(linked).Should().Be("Warning");
    }

    [Fact]
    public void WithheldFieldsKeepTheNamedOperationButDoNotConflateReusedIdsOrRevealPrivateProperties()
    {
        var item = Record("Kora.Application.ViewModels.MainViewModel", 115,
            ("FailureKind", "private-detail"), ("Recovery", "delete private data")) with
        {
            Level = "Error", EventName = "SessionRetentionPreviewFailed",
            Text = "Session-retention preview failed with {FailureKind}; refresh confirmed native settings and preview again.",
        };
        ActivityDisplay.Statement(item).Should().Contain("retention preview failed").And.NotContain("private");
        var other = item with
        {
            EventName = "CaptionPresentationFailed", Text = "Native speech-text presentation failed; exception type {ExceptionType}.",
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
            Reference = new(EvidenceSource.DailyLog, new(Guid.NewGuid())),
        };
        ActivityDisplay.Statement(other).Should().Contain("display the speech text").And.NotContain("retention");
        ActivityDisplay.Statement(item with { EventName = null }).Should().NotContain("retention").And.NotContain("speech text");
        ActivityDisplay.Statement(item with { Category = "Other" }).Should().NotContain("retention").And.NotContain("private");
        var database = Record("Kora.Core.Dependencies.SqliteDependencyProbe", 5, ("DatabasePath", "private-path")) with
        { Text = "Local SQLite storage is unavailable at {DatabasePath}.", EventName = "SqliteStorageUnavailable" };
        ActivityDisplay.Details(database).Should().Contain("local storage").And.NotContain("private-path").And.NotContain("DatabasePath");
        var change = Record("Kora.Application.Configuration.SpeechInputConfigurationService", 5805,
            ("Boundary", "ReviewRevalidation"), ("Rejection", "ProfileUnavailable"), ("ExceptionType", "private-error"));
        ActivityDisplay.Statement(change).Should().Contain("rechecking the reviewed choice")
            .And.Contain("profile was unavailable").And.NotContain("private-error");
        ActivityDisplay.Statement(change with { EventId = 5803, EventName = "SelectionFailed" })
            .Should().Contain("speech input change failed").And.NotContain("capture held");
        var preview = Record("Kora.Tools.Files.LocalFilePreview", 742, ("FileOutcome", "Granted")) with { EventName = "Report" };
        ActivityDisplay.Statement(preview).Should().Be("Local file preview: outcome unconfirmed.");
        var granted = Record("Kora.Application.Interaction.FileAccess.ScriptFileAccessService", 1, ("Outcome", "Granted"))
            with { EventName = "RequestCompleted" };
        ActivityDisplay.Statement(granted).Should().Contain("allowed").And.Contain("does not confirm execution");
    }

    [Fact]
    public void CopilotSetupFailureAndUnconfirmedProviderReplyCannotBeInferredFromRpcStageOrErrorCode()
    {
        var rpc = Record("Kora.Windows.Dependencies.CopilotSdkTurnRuntime", 7, ("Operation", "Send")) with
        {
            EventName = "RpcFailed", Level = "Warning",
            Text = "Copilot runtime request failed. Operation={Operation}; ErrorCode={ErrorCode}",
        };
        ActivityDisplay.Statement(rpc).Should().Contain("during the send step").And.NotContain("Not sent")
            .And.NotContain("reached the model");
        var unknown = rpc with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
        {
            ["Operation"] = new(EvidenceValueKind.Text, "private text"),
            ["ErrorCode"] = new(EvidenceValueKind.WholeNumber, "999999"),
        } };
        ActivityDisplay.Statement(unknown).Should().Contain("Copilot request failed").And.NotContain("private")
            .And.NotContain("999999").And.NotContain("Not sent");
        static EvidenceRecord Turn(string outcome, string reason) => Record("Kora.Application.Dependencies.ModelTurnHost", 1780,
            ("ModelProvider", "Copilot"), ("ModelTurnOutcome", outcome), ("ModelTurnReason", reason)) with { EventName = "Result" };
        ActivityDisplay.Statement(Turn("Unavailable", "CopilotSessionUnavailable")).Should().Be(ConversationMessageStatus.CopilotSessionUnavailable);
        ActivityDisplay.Statement(Turn("Unknown", "ProviderOutcome")).Should().Contain("may have reached the model").And.NotContain("Not sent");
        ActivityDisplay.Statement(Turn("Unknown", "CopilotSessionUnavailable")).Should().Contain("unknown").And.NotContain("Not sent");
        ActivityDisplay.Statement(Turn("DeniedEgress", "EgressNotAdmitted")).Should().Contain("was blocked").And.NotContain("Not sent");

        var decision = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "conversation.answer",
            SecurityAuditOutcome.Denied, SecurityAuditInitiator.System, "message", reasonCode: "copilotsessionunavailable");
        var receipt = rpc with { Reference = new(EvidenceSource.AuthorityAudit, new(decision.CorrelationId)), Audit = decision };
        ActivityDisplay.Statement(receipt).Should().Contain(ConversationMessageStatus.CopilotSessionUnavailable);
        ActivityDisplay.Statement(receipt with { Audit = decision.WithOutcome(SecurityAuditOutcome.Unknown, "copilotsessionunavailable") })
            .Should().Contain("not confirmed").And.NotContain("Not sent");
    }

    [Fact]
    public void AuditReasonsAreScopedToTheActionAndDetailsDoNotRepeatTheSummary()
    {
        var entry = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
            "configuration.speech-input-profile", SecurityAuditOutcome.Failed, SecurityAuditInitiator.LocalUser,
            "preferences.device-local", reasonCode: "profile-review-unconfirmed");
        var record = Record("Kora.Application.Auditing.LoggerSecurityAuditLog", 151) with
        { Reference = new(EvidenceSource.Audit, new(Guid.NewGuid())), Audit = entry, Level = "Warning" };
        var details = ActivityDisplay.Details(record);
        details.Should().Contain("couldn't confirm the review").And.Contain("not a committed interaction receipt")
            .And.NotContain("profile-review-unconfirmed").And.NotContain("microphone");
        details.Split("The speech input change failed.", StringSplitOptions.None).Should().HaveCount(2);
        ActivityDisplay.Statement(record with { Audit = entry.WithOutcome(SecurityAuditOutcome.Failed, "preference-write-unconfirmed") })
            .Should().Contain("couldn't confirm the saved value").And.NotContain("Nothing changed");
        ActivityDisplay.Statement(record with { Audit = entry.WithOutcome(SecurityAuditOutcome.Failed, "private-code") })
            .Should().Be("The speech input change failed.");
        ActivityDisplay.Statement(record with { Audit = new(entry.CorrelationId, entry.Category, "configuration.audio-output",
            entry.Outcome, entry.Initiator, entry.TargetId, reasonCode: entry.ReasonCode) })
            .Should().NotContain("speech input").And.NotContain("review");
    }

    [Fact]
    public void StepNamesAreBoundedAndDoNotClaimCompletionOfTheRequest()
    {
        var step = FailureReports()[0] with
        {
            Reference = new(EvidenceSource.Span, new(Guid.NewGuid())), Level = null, Outcome = HostOperationOutcome.Completed,
        };
        foreach (var (name, label) in new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["host.startup"] = "Kora startup", ["session.request"] = "Conversation request handling",
            ["runtime.request"] = "Service request handling", ["tool.invoke"] = "Tool call", ["storage.commit"] = "Storage access",
            ["presentation.update"] = "Window update", ["evidence.query"] = "Activity search", ["retention.run"] = "Retention check",
            ["recovery.reconcile"] = "Recovery check", ["unknown.private"] = "Application step",
        })
        {
            var record = step with { Trace = step.Trace! with { Name = name } };
            ActivityDisplay.Statement(record).Should().Be(label + " finished.");
            ActivityDisplay.Statement(record with { Reference = new(EvidenceSource.Link, record.Reference.Id, 0) })
                .Should().StartWith("Related ").And.NotContain("finished").And.NotContain("unknown.private")
                .And.NotContain("succeeded").And.NotContain("does not confirm");
        }
        ActivityDisplay.Statement(step with { Outcome = HostOperationOutcome.Cancelled }).Should().Contain("cancelled");
        ActivityDisplay.Statement(step with { Outcome = HostOperationOutcome.Failed }).Should().Contain("failed");
        ActivityDisplay.Statement(step with { Outcome = HostOperationOutcome.Unknown }).Should().Contain("not confirmed");
    }

    [Fact]
    public void PrivacyMessagesUseOnlyKnownTypedFactsWithoutTreatingObservationAsRecording()
    {
        var observation = Record("Kora.Windows.Session.WindowsPrivacyObservationService", 208,
            ("SessionState", "Locked"), ("PermissionState", "Denied"), ("PrivacyObservationId", "private-identifier"));
        ActivityDisplay.Statement(observation).Should().Contain("Windows session is locked")
            .And.Contain("microphone permission is denied").And.NotContain("private-identifier");
        ActivityDisplay.Category(observation).Should().Be("Windows privacy");
        var query = Record(observation.Category!, 209, ("Reason", "MicrophonePermission"));
        ActivityDisplay.Statement(query).Should().Contain("after a microphone permission change")
            .And.Contain("does not include the result");
        var cleanup = Record("Kora.Windows.Audio.WindowsVoiceRecognitionService", 210) with
        {
            Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            {
                ["WasRecording"] = new(EvidenceValueKind.Boolean, "false"),
                ["ReleaseConfirmed"] = new(EvidenceValueKind.Boolean, "false"),
                ["Path"] = new(EvidenceValueKind.Text, "private-path"),
            },
        };
        ActivityDisplay.Statement(cleanup).Should().Contain("Recording was not active")
            .And.Contain("release was not confirmed").And.NotContain("private-path");
        var confirmed = cleanup with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
        {
            ["WasRecording"] = new(EvidenceValueKind.Boolean, "true"),
            ["ReleaseConfirmed"] = new(EvidenceValueKind.Boolean, "true"),
        } };
        ActivityDisplay.Statement(confirmed).Should().Contain("Recording was active").And.Contain("release was confirmed");
        foreach (var unavailable in new[] { new EvidenceValue(EvidenceValueKind.Text, "[redacted]"),
            new(EvidenceValueKind.Identifier, "private-identifier"), new(EvidenceValueKind.Text, "private-response") })
        {
            var withheld = observation with { Text = null, ContentOmitted = true,
                Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["SessionState"] = unavailable, ["PermissionState"] = unavailable } };
            ActivityDisplay.Statement(withheld).Should().Contain("session state is unknown")
                .And.Contain("permission is unknown").And.NotContain("private-").And.NotContain("[redacted]");
            ActivityDisplay.Statement(cleanup with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["WasRecording"] = unavailable, ["ReleaseConfirmed"] = unavailable } })
                .Should().Contain("recording state is unknown").And.Contain("does not confirm")
                .And.NotContain("private-").And.NotContain("[redacted]");
        }
        ActivityDisplay.Statement(query with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
            { ["Reason"] = new(EvidenceValueKind.Text, "Session, Power") } }).Should().Contain("reason not included");
        ActivityDisplay.Statement(observation with { Category = "Other", Text = "{Private}" })
            .Should().Be("Diagnostic log: a field needed to show the message is missing.");
        ActivityDisplay.Statement(observation with { EventId = 999, Text = "{Private}" })
            .Should().Be("Windows privacy: a field needed to show the message is missing.");
    }

    [Fact]
    public void HistoricalFailuresDoNotInventAnOperationAndFutureFailuresUseOnlyClosedOperationFacts()
    {
        var historical = Record("Kora.SessionsViewModel", 313, ("ExceptionType", "InvalidOperationException")) with
        { Level = "Error", Text = "Native Sessions workspace failed; exception type {ExceptionType}." };
        ActivityDisplay.Statement(historical).Should().Contain("does not identify which operation or why").And.NotContain("load")
            .And.NotContain("older", "current code still records this message, so its age is not a known cause");
        var future = Record(historical.Category!, 316, ("SessionOperation", "NextPage"),
            ("Stage", "Operation"), ("Reason", "Unknown"), ("ExceptionType", "private-exception-message"));
        ActivityDisplay.Statement(future).Should().Be("Kora couldn't read the next conversation page.");
        ActivityDisplay.Statement(future with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) })
            .Should().Be("A conversation operation failed.");
        var records = FailureReports();
        ActivityDisplay.Statement(records[0]).Should().Contain("validation check was interrupted").And.NotContain("timed out");
        ActivityDisplay.Statement(records[1]).Should().Contain("couldn't retry automatically");
        ActivityDisplay.Statement(records[2]).Should().Contain("Results may be incomplete");
        var independent = Enumerable.Range(0, 8).Select(_ => historical with
        { Reference = new(EvidenceSource.Log, new(Guid.NewGuid())), Host = HostRequest.Create(RequestOrigin.LocalUi) }).ToArray();
        independent.Should().OnlyContain(record => ActivityDisplay.SupportingFailureReports(record, independent).Count == 0);
    }

    [Theory]
    [InlineData("request")]
    [InlineData("session")]
    [InlineData("task")]
    [InlineData("trace")]
    [InlineData("parent")]
    [InlineData("span")]
    [InlineData("layer")]
    [InlineData("source")]
    [InlineData("continuation")]
    [InlineData("omitted")]
    [InlineData("ambiguous")]
    [InlineData("missing")]
    public void IncompleteOrAmbiguousFailureReportsAreNeverGrouped(string mismatch)
    {
        var records = FailureReports().ToList();
        var parent = records[0];
        var child = records[1];
        switch (mismatch)
        {
            case "request": records[1] = child with { Host = new(new(Guid.NewGuid()), child.Host!.SessionId, child.Host.TaskId, child.Host.Origin) }; break;
            case "session": records[1] = child with { Host = new(child.Host!.RequestId, new(Guid.NewGuid()), child.Host.TaskId, child.Host.Origin) }; break;
            case "task": records[1] = child with { Host = new(child.Host!.RequestId, child.Host.SessionId, new(Guid.NewGuid()), child.Host.Origin) }; break;
            case "trace": records[1] = child with { Trace = child.Trace! with { TraceId = new string('d', 32) } }; break;
            case "parent": records[1] = child with { Trace = child.Trace! with { ParentSpanId = new string('d', 16) } }; break;
            case "span": records[1] = child with { Trace = child.Trace! with { SpanId = new string('d', 16) } }; break;
            case "layer": records[1] = child with { Trace = child.Trace! with { Source = "Kora.Desktop" } }; break;
            case "source": records[1] = child with { Reference = new(EvidenceSource.DailyLog, child.Reference.Id) }; break;
            case "continuation":
                records[0] = parent with { Properties = parent.Properties.ToDictionary(pair => pair.Key,
                    pair => pair.Key is "Continuation" ? new EvidenceValue(EvidenceValueKind.Boolean, "true") : pair.Value,
                    StringComparer.Ordinal) };
                break;
            case "omitted": records[1] = child with { ContentOmitted = true }; break;
            case "ambiguous": records.Add(parent with { Reference = new(EvidenceSource.Log, new(Guid.NewGuid())) }); break;
            case "missing": records.RemoveAt(2); break;
        }
        ActivityDisplay.SupportingFailureReports(records[0], records).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ExactFailureReportsRemainIndividuallyAccessibleWithTruthfulCountsAndProtectedCopy(bool dark) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var records = FailureReports();
            var reader = new Reader(records);
            var admitted = true;
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => admitted,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var copies = new List<string>();
            var window = new EvidenceWindow(model, writeRecordDetails: text => { copies.Add(text); return Task.CompletedTask; })
            { Height = 1000, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Show();
            try
            {
                await model.SearchAsync();
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                model.Records.Should().Equal(records);
                var list = window.FindControl<ListBox>("Records")!;
                list.ContainerFromItem(records[1])!.IsVisible.Should().BeFalse();
                list.ContainerFromItem(records[2])!.IsVisible.Should().BeFalse();
                window.FindControl<TextBlock>("VisibleRecords")!.Text.Should().Contain("1 of 3 loaded records")
                    .And.Contain("2 supporting reports are grouped").And.NotContain("Scroll to see the rest");
                var disclosure = list.ContainerFromItem(records[0])!.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, "SupportingFailureReports", StringComparison.Ordinal));
                model.Select(records[0]);
                list.ContainerFromItem(records[0])!.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                model.SelectedRecord.Should().BeSameAs(records[0], "collapsed supporting reports are not row-navigation targets");
                disclosure.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.UpdateLayout();
                list.ContainerFromItem(records[1])!.IsVisible.Should().BeTrue();
                list.ContainerFromItem(records[2])!.IsVisible.Should().BeTrue();
                disclosure.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                list.ContainerFromItem(records[1])!.IsVisible.Should().BeFalse();
                model.Select(records[1]);
                window.UpdateLayout();
                var supporting = list.ContainerFromItem(records[1])!;
                supporting.IsVisible.Should().BeTrue("exact record navigation reveals the existing report");
                disclosure.Content.Should().Be("Hide supporting reports (2)");
                supporting.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
                window.KeyRelease(Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                supporting.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await window.View.RecordActionOperation;
                copies.Should().BeEmpty("the supporting report retains native disclosure");
                window.FindControl<Button>("ConfirmRecordCopy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.RecordActionOperation;
                copies.Should().ContainSingle().Which.Should().Contain(records[1].Reference.Id.Value.ToString("D"))
                    .And.NotContain(records[0].Reference.Id.Value.ToString("D"));
                model.Records.Should().HaveCount(3);
                reader.Calls.Should().Be(1);
                admitted = false;
                model.EnsurePresentationAdmission();
                window.UpdateLayout();
                model.Records.Should().BeEmpty();
                window.FindControl<TextBlock>("VisibleRecords")!.Text.Should().NotContain("supporting reports");
            }
            finally { window.Close(); }
        });

    private static EvidenceRecord Record(string category, int id, params (string Key, string Value)[] properties) =>
        new(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null, EvidenceSegmentStatus.Present,
            null, null, null, null, "Information", category, id, "{PrivacyObservationId}",
            properties.ToDictionary(pair => pair.Key, pair => new EvidenceValue(EvidenceValueKind.Text, pair.Value), StringComparer.Ordinal),
            null, null, []);

    private static EvidenceRecord[] FailureReports()
    {
        var host = HostRequest.Create(RequestOrigin.LocalUi);
        var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
            ActivityTraceFlags.Recorded, "Kora.Desktop", "1", "session.request", ActivityKind.Internal);
        var parent = Record("Kora.EvidenceViewModel", 314, ("Stage", "Read"), ("Source", "All"),
            ("ExceptionType", "EvidenceValidationInterruptedException"));
        parent = parent with { Host = host, Trace = trace, Level = "Error",
            Properties = parent.Properties.Concat([new KeyValuePair<string, EvidenceValue>("Continuation", new(EvidenceValueKind.Boolean, "false"))])
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal) };
        var childTrace = trace with { Source = "Kora.Application", ParentSpanId = trace.SpanId, SpanId = new string('c', 16), Name = "evidence.query" };
        return [parent,
            Record("Kora.Windows.Storage.WindowsSegmentedEvidenceReader", 218, ("Source", "All"), ("RetryState", "NotEligible"))
                with { Host = host, Trace = childTrace, Level = "Error" },
            Record("Kora.Application.Diagnostics.DurableEvidenceQuery", 181, ("ExceptionType", "EvidenceValidationInterruptedException"))
                with { Host = host, Trace = childTrace, Level = "Error" }];
    }

    private sealed class Reader(IReadOnlyList<EvidenceRecord> records) : IEvidenceReader
    {
        internal int Calls { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls++;
            var candidates = records.Select((record, index) => new EvidenceCandidate(
                new(index + 1, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray();
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0), candidates,
                candidates.LastOrDefault()?.Position, false, false));
        }
    }
}
