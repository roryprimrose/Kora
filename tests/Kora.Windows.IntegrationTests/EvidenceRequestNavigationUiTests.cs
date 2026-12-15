using System.Diagnostics;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class EvidenceRequestNavigationUiTests
{
    [WindowsFact]
    public async Task Linked_diagnostics_keep_the_origin_and_restore_the_exact_search_page_selection_and_focus_without_a_read()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = Storage.WindowsDailyEvidenceReaderTests.Listen();
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
            var now = DateTimeOffset.UnixEpoch.AddDays(20000);
            var log = new EvidenceRecord(new(EvidenceSource.Log, new(Guid.NewGuid())), now, null,
                EvidenceSegmentStatus.Present, host, trace, null, null, "Error", "Connection", 1, "Connection refused",
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), null, null, [], EventName: "Connect");
            var other = log with
            {
                Reference = new(EvidenceSource.Log, new(Guid.NewGuid())), Text = "Connection delayed",
                Host = HostRequest.Create(RequestOrigin.LocalUi), EventName = "Earlier",
            };
            var reader = new Reader(log, log with { Reference = new(EvidenceSource.Span, new(Guid.NewGuid())) })
            { Additional = other };
            long control = 1;
            var model = new EvidenceViewModel(Storage.WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log, accessRevision: () => control)
            { Severity = EvidenceSeverity.Error, SafeText = "Connection" };
            var window = new EvidenceWindow(model) { Width = 490 };
            window.Show();
            try
            {
                var list = window.FindControl<ListBox>("Records")!;
                var search = window.FindControl<StackPanel>("SearchArea")!;
                var back = window.FindControl<Button>("Back")!;
                await model.SearchAsync();
                await model.NextAsync();
                var page = model.Records;
                page.Should().HaveCount(2);
                list.SelectedItem = other;
                window.UpdateLayout();
                model.SelectionDetails.Should().Contain("Connection delayed");
                var originalLink = RowLink(window, log, "Supporting diagnostics");
                originalLink.Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                reader.Queries.Last().SessionId.Should().Be(host.SessionId);
                search.IsVisible.Should().BeFalse();
                model.Relationship.Should().Contain("Supporting diagnostics").And.Contain("Connect")
                    .And.Contain(LocalTimeDisplay.Format(now)).And.Contain("Same session");
                back.IsFocused.Should().BeTrue();
                model.Records.Single().Reference.Source.Should().Be(EvidenceSource.Span);
                window.View.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
                CheckReturn(3);
                originalLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                reader.Queries.Should().HaveCount(3, "a retired row must not follow the restored page");
                reader.FailRead = true;
                RowLink(window, log, "Supporting diagnostics").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.HasPage.Should().BeFalse();
                model.ActivityStatus.Should().Contain("Back to results").And.NotContain("private");
                Click("Back");
                CheckReturn(4);
                reader.FailRead = false;
                RowLink(window, log, "Supporting diagnostics").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                control++;
                Click("Back");
                model.Records.Should().BeEmpty();
                model.IsLinked.Should().BeFalse();
                model.Relationship.Should().BeEmpty();

                void CheckReturn(int reads)
                {
                    reader.Queries.Should().HaveCount(reads);
                    model.Records.Should().BeSameAs(page);
                    list.SelectedItem.Should().BeSameAs(log);
                    list.IsKeyboardFocusWithin.Should().BeTrue();
                    search.IsVisible.Should().BeTrue();
                    window.FindControl<TabControl>("HistoryTabs")!.SelectedIndex.Should().Be(1);
                    model.SelectionDetails.Should().Contain("Connection refused").And.NotContain("Connect:");
                    model.SafeText.Should().Be("Connection");
                    model.Severity.Should().Be(EvidenceSeverity.Error);
                    model.Source.Should().Be(EvidenceSource.Log);
                    model.CanNext.Should().BeTrue();
                }
            }
            finally { window.Close(); }

            void Click(string name) => window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
    }

    [WindowsFact]
    public async Task Native_selection_reads_request_outcome_and_opens_its_exact_causal_segment()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            };
            ActivitySource.AddActivityListener(listener);
            var host = HostRequest.Create(RequestOrigin.LocalUi);
            var trace = new TraceSnapshot(new string('a', 32), new string('b', 16), null,
                ActivityTraceFlags.Recorded, "Kora.Application", "1.0.0", "session.request", ActivityKind.Internal);
            var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ApplicationExecution,
                "host.query.version", SecurityAuditOutcome.Failed, SecurityAuditInitiator.LocalUser,
                "application.current", reasonCode: "provider.unavailable");
            var reference = new EvidenceReference(EvidenceSource.Span, new(Guid.NewGuid()));
            var segment = new EvidenceSegment(trace.TraceId, trace.SpanId, EvidenceSegmentStatus.Present, reference);
            var auditRecord = new EvidenceRecord(new(EvidenceSource.Audit, new(Guid.NewGuid())), null, null,
                EvidenceSegmentStatus.Present, host, trace, audit.CorrelationId, null, null, null, null, null,
                new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), audit, null, [segment]);
            var span = auditRecord with { Reference = reference, Audit = null };
            var reader = new Reader(auditRecord, span);
            var model = new EvidenceViewModel(new(reader, new Access(), TimeProvider.System,
                NullLogger<DurableEvidenceQuery>.Instance), () => true, NullLogger<EvidenceViewModel>.Instance)
            { Source = EvidenceSource.Audit };
            var window = new EvidenceWindow(model);
            window.Show();
            try
            {
                await model.SearchAsync();
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                model.RequestSummary.Should().Contain("Failed").And.Contain("provider.unavailable");
                RowLink(window, auditRecord, "Request outcomes").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.Records.Should().ContainSingle();
                model.RequestSummary.Should().Contain("Saved final outcomes: Failed.");
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                RowLink(window, auditRecord, "Supporting diagnostics").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.Records.Should().ContainSingle().Which.Should().Be(span);
                window.FindControl<ListBox>("Records")!.SelectedItem = model.Records.Single();
                model.CanReadRequest.Should().BeFalse();
                model.RequestSummary.Should().Contain("diagnostic correlation only, not an authoritative audit outcome");
                RowLink(window, span, "Linked record").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.Records.Should().ContainSingle().Which.Should().Be(span);
                reader.Queries.Should().HaveCount(4);
                reader.Queries[1].RequestId.Should().Be(host.RequestId);
                reader.Queries[2].SessionId.Should().Be(host.SessionId);
                reader.Queries[3].Record.Should().Be(reference);
                reader.Queries[3].SessionId.Should().Be(host.SessionId);
            }
            finally { window.Close(); }
            model.Records.Should().BeEmpty();
            model.CanReadRequest.Should().BeFalse();

        });
    }

    private static HyperlinkButton RowLink(EvidenceWindow window, EvidenceRecord record, string label)
    {
        window.UpdateLayout();
        var row = window.FindControl<ListBox>("Records")!.ContainerFromItem(record)!;
        var link = row.GetVisualDescendants().OfType<HyperlinkButton>().Single(item =>
            string.Equals(item.Content as string, label, StringComparison.Ordinal));
        link.NavigateUri.Should().BeNull();
        link.DataContext.Should().BeSameAs(record);
        return link;
    }

    private sealed class Access : IEvidenceQueryAccess { public bool CanInspect => true; }
    private sealed class Reader(EvidenceRecord audit, EvidenceRecord span) : IEvidenceReader
    {
        internal EvidenceRecord? Additional { get; init; }
        internal bool FailRead { get; set; }
        internal List<EvidenceQuery> Queries { get; } = [];
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            if (FailRead) { throw new IOException("private"); }
            if (Additional is { } extra && query.Source == EvidenceSource.Log)
            {
                var rows = checkpoint is null ? new[] { extra } : [extra, audit];
                return ValueTask.FromResult(new EvidenceReadBatch(new(5, 0, 0, 0),
                    rows.Select((record, index) => new EvidenceCandidate(
                        new(index + 1, EvidenceSource.Log, record.Reference.Id.Value.ToString("D"), -1), record)).ToArray(),
                    null, true, false));
            }
            var record = query.Source == EvidenceSource.All ? span : audit;
            return ValueTask.FromResult(new EvidenceReadBatch(new(0, 0, 0, 0),
                [new(new(0, record.Reference.Source, record.Reference.Id.Value.ToString("D"), -1), record)],
                null, false, false));
        }
    }
}
