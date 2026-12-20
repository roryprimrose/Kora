using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidencePresentationTests
{
    private static readonly string[] RetiredControls =
        ["RawData", "EvidenceBody", "LiteralQuery", "FindFirst", "FindNext", "FindPrevious",
            "FindOutcome", "LiteralMatch", "AskEvidence", "EvidenceAnswerPanel"];
    private static readonly string[] Levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

    [Theory]
    [InlineData(false, 310)]
    [InlineData(true, 310)]
    [InlineData(false, 768)]
    [InlineData(true, 768)]
    public Task LinkedLogsDistinguishProblemsOperationsAndAuditCopiesWithoutInventingImpactOrRecovery(bool dark, int width) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "window.publish", ActivityKind.Internal);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), DateTimeOffset.UtcNow, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Window", 1,
                "The window could not be shown.", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal)
                { ["Recovery"] = new(EvidenceValueKind.Text, "delete the activity store") }, null, null, [],
                EventName: "Publish window", ExceptionType: "System.InvalidOperationException");
            var operation = log with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())),
                Level = null, Text = null, Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                Outcome = HostOperationOutcome.Completed };
            var copy = log with { Reference = new(EvidenceSource.Audit, new(Guid.NewGuid())), Level = null, Text = null,
                Properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                Audit = new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval, "session.provider-profile",
                    SecurityAuditOutcome.Requested, SecurityAuditInitiator.TypedCommand, "conversation") };
            var reader = new Reader(EvidenceSource.Log, [log, operation, copy]);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(viewer) { Width = width, Height = 900,
                RequestedThemeVariant = dark ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light };
            window.Show();
            try
            {
                await viewer.SearchAsync();
                viewer.Select(log);
                await viewer.ReadActivityAsync();
                viewer.DestinationTitle.Should().Be("Application logs");
                viewer.Records.Should().HaveCount(3);
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = log;
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                foreach (var record in viewer.Records)
                {
                    var container = list.ContainerFromItem(record)!;
                    var source = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordSource", StringComparison.Ordinal));
                    source.Text.Should().Be(ActivityDisplay.SourceName(record.Reference.Source));
                    source.IsEffectivelyVisible.Should().BeTrue();
                    var stage = container.GetVisualDescendants().OfType<TextBlock>()
                        .Single(text => string.Equals(text.Name, "RecordStage", StringComparison.Ordinal));
                    stage.Text.Should().Be(record == log ? "Error" : record == operation ? "Completed" : "Requested");
                    stage.TextLayout.Width.Should().BeLessThanOrEqualTo(stage.Bounds.Width + 0.5);
                    stage.TextLayout.Height.Should().BeLessThanOrEqualTo(stage.Bounds.Height + 0.5);
                }
                viewer.SelectionDetails.Should().Be("The window could not be shown.").And.NotContain("delete")
                    .And.NotContain("impact").And.NotContain("approved");
                viewer.SelectionReferences.Should().Contain("System.InvalidOperationException").And.Contain("Recovery (Text)");
                window.FindControl<Expander>("DiagnosticReferences")!.IsExpanded.Should().BeFalse();
                window.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(text =>
                    text.IsEffectivelyVisible && text.Text != null && text.Text.Contains("delete the activity store", StringComparison.Ordinal));
                list.SelectedItem = operation;
                viewer.SelectionDetails.Should().Contain("Recorded operation: Completed").And.NotContain("settings")
                    .And.NotContain("approved");
                list.SelectedItem = copy;
                viewer.SelectedAudit!.Sections.Single(section => string.Equals(section.Heading, "Source", StringComparison.Ordinal))
                    .Text.Should().Contain("Diagnostic audit copy, not a committed interaction receipt");
                reader.Calls.Should().Be(2, "presentation and selection add no reads");
                window.FindControl<Button>("Back")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                viewer.SelectedRecord.Should().BeSameAs(log);
                viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(log);
            }
            finally { window.Close(); }
        });
    [Theory]
    [InlineData(EvidenceSource.Log)]
    [InlineData(EvidenceSource.AuthorityAudit)]
    public Task ActivityShowsSelectedRecordsWithoutRawPageFindOrModelControls(EvidenceSource source) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader(source);
            var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: source);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                await viewer.SearchAsync();
                var list = window.FindControl<ListBox>("Records")!;
                list.SelectedItem = viewer.Records.Single();
                window.UpdateLayout();
                foreach (var name in RetiredControls)
                { window.FindControl<Control>(name).Should().BeNull(); }
                window.GetVisualDescendants().OfType<TextBlock>().Should()
                    .NotContain(block => string.Equals(block.Text, viewer.ResultText, StringComparison.Ordinal));
                if (source == EvidenceSource.AuthorityAudit)
                { window.FindControl<StackPanel>("AuditDetails")!.IsEffectivelyVisible.Should().BeTrue(); }
                else { viewer.SelectionDetails.Should().Contain("Synthetic record"); }
                var count = reader.Calls;
                var search = window.FindControl<TextBox>("SearchText")!;
                search.Focus(NavigationMethod.Tab).Should().BeTrue();
                foreach (var key in new[] { Key.F, Key.F3 })
                {
                    var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key,
                        KeyModifiers = key == Key.F ? KeyModifiers.Control : KeyModifiers.None };
                    window.View.RaiseEvent(args);
                    args.Handled.Should().BeFalse("retired Find shortcuts are not intercepted");
                }
                reader.Calls.Should().Be(count);
                search.IsFocused.Should().BeTrue();
                var transfer = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C,
                    KeyModifiers = KeyModifiers.Control };
                window.View.RaiseEvent(transfer);
                transfer.Handled.Should().BeTrue("removing Find must not remove private clipboard protection");
                viewer.EnsurePresentationAdmission().Should().BeTrue();
            }
            finally { window.Close(); }
            viewer.Records.Should().BeEmpty();
            viewer.SelectedRecord.Should().BeNull();
        });

    [WindowsFact]
    public Task BlankLogsSearchPreservesSeverityAndClearDoesNotReadOrResetIt() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var paths = new OwnedStorageFixture();
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            using var store = new WindowsSegmentedEvidenceSink(paths);
            store.Initialize();
            using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                foreach (var level in Levels)
                {
                    store.WriteDiagnostic(new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow, 123, "Connection",
                        level, "synthetic", "Connection status", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                        [], TraceSnapshot.Capture(producer.Activity), producer.Request, null, producer.CorrelationId));
                }
            }
            var service = WindowsDailyEvidenceReaderTests.Service(new WindowsEvidenceReader(
                new WindowsSegmentedEvidenceReader(store), new WindowsDailyEvidenceReader(paths)));
            var viewer = new EvidenceViewModel(service, () => true, NullLogger<EvidenceViewModel>.Instance,
                initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                var level = window.FindControl<ComboBox>("Level")!;
                level.SelectedItem = EvidenceSeverity.Warning;
                await viewer.SearchAsync();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Warning", "Error", "Critical"]);
                viewer.Select(viewer.Records[0]);
                viewer.SelectionDetails.Should().Contain("Connection status");
                viewer.SafeText = "not present";
                await viewer.SearchAsync();
                viewer.Records.Should().BeEmpty();
                viewer.ActivityStatus.Should().Contain("No matches");
                window.FindControl<Button>("ResetFilters")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                viewer.SafeText.Should().BeEmpty();
                level.SelectedItem.Should().Be(EvidenceSeverity.Warning);
                viewer.HasPage.Should().BeFalse("clearing only retires the page; it does not read");
                window.FindControl<TextBox>("SearchText")!.IsFocused.Should().BeTrue();
                await viewer.SearchAsync();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Warning", "Error", "Critical"]);
                viewer.ResetSearch(EvidenceSource.AuthorityAudit);
                viewer.Severity.Should().BeNull();
                viewer.ResetSearch(EvidenceSource.Log);
                level.SelectedItem.Should().Be(EvidenceSeverity.Information);
                await viewer.SearchAsync();
                viewer.Records.Should().HaveCount(4);
            }
            finally { window.Close(); }
        });

    private sealed class Reader(EvidenceSource source, IReadOnlyList<EvidenceRecord>? records = null) : IEvidenceReader
    {
        internal int Calls { get; private set; }
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls++;
            var audit = source == EvidenceSource.AuthorityAudit
                ? new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                    "host.query.version", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.TypedCommand, "application.current")
                : null;
            var record = new EvidenceRecord(new(source, new(Guid.NewGuid())), now, null,
                EvidenceSegmentStatus.Present, request, null, null, null, "Information", "Test", 1, "Synthetic record",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, []);
            var actual = records ?? [record];
            var matches = actual.Where(item => query.Source == EvidenceSource.All || query.Source == item.Reference.Source);
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                matches.Select((item, index) => new EvidenceCandidate(
                    new(index + 1, item.Reference.Source, item.Reference.Id.Value.ToString("D"), -1), item)).ToArray(),
                null, false, false));
        }
    }
}
