using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceDiagnosticStatementsTests
{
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
            .Should().Contain("message details are unavailable").And.NotContain("session is locked");
        ActivityDisplay.Statement(observation with { EventId = 999, Text = "{Private}" })
            .Should().Contain("message details are unavailable").And.NotContain("session is locked");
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
        ActivityDisplay.Statement(future).Should().Contain("read the next conversation page")
            .And.Contain("does not establish the cause").And.NotContain("private-exception-message");
        ActivityDisplay.Statement(future with { Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) })
            .Should().Contain("unspecified stage").And.NotContain("next");
        var records = FailureReports();
        ActivityDisplay.Statement(records[0]).Should().Contain("validation check was interrupted").And.NotContain("timed out");
        ActivityDisplay.Statement(records[1]).Should().Contain("automatic retry was not eligible");
        ActivityDisplay.Statement(records[2]).Should().Contain("A complete result was not confirmed");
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
