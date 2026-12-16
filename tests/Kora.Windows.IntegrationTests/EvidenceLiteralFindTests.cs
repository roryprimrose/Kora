using System.Diagnostics;
using System.Text;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Diagnostics;
using Kora.Controls;
using Kora.Core.Auditing;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class EvidenceLiteralFindTests
{
    [WindowsFact]
    public async Task LogsBlankSearchUsesSelectedLevelOnTheLiveSegmentedStore()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var paths = new OwnedStorageFixture();
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            using var store = new WindowsSegmentedEvidenceSink(paths);
            store.Initialize();
            using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Request))
            {
                void Write(string level) => store.WriteDiagnostic(new(1, new(Guid.NewGuid()), DateTimeOffset.UtcNow,
                    123, "Connection", level, "synthetic", "Connection status", new Dictionary<string, EvidenceValue>(StringComparer.Ordinal),
                    [], TraceSnapshot.Capture(producer.Activity), producer.Request, null, producer.CorrelationId));
                Write("Trace");
                Write("Debug");
                Write("Information");
                Write("Warning");
                Write("Error");
                Write("Critical");
            }
            var service = WindowsDailyEvidenceReaderTests.Service(new WindowsEvidenceReader(
                new WindowsSegmentedEvidenceReader(store), new WindowsDailyEvidenceReader(paths)));
            var log = new Logger<EvidenceViewModel>();
            var viewer = new EvidenceViewModel(service, () => true, log, initialSource: EvidenceSource.AuthorityAudit);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                window.FindControl<TabControl>("HistoryTabs")!.SelectedIndex = 1;
                window.UpdateLayout();
                window.FindControl<ScrollViewer>("ExactFilters").Should().BeNull();
                window.FindControl<ComboBox>("TimePeriod")!.SelectedItem.Should().Be("Any time");
                window.FindControl<TextBox>("SearchText")!.Text.Should().BeNullOrEmpty();
                var level = window.FindControl<ComboBox>("Level")!;
                Avalonia.Automation.AutomationProperties.GetName(level).Should().Be("Minimum level");
                level.SelectedItem = EvidenceSeverity.Warning;
                await Search();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Warning", "Error", "Critical"]);
                level.SelectedItem = EvidenceSeverity.Error;
                await Search();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Error", "Critical"]);
                viewer.Select(viewer.Records[0]);
                viewer.SelectionDetails.Should().Contain("Connection status").And.NotContain("Information");
                level.SelectedItem = EvidenceSeverity.Critical;
                await Search();
                viewer.Records.Should().ContainSingle().Which.Level.Should().Be("Critical");
                level.SelectedItem = EvidenceSeverity.Trace;
                await Search();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Trace", "Debug", "Information", "Warning", "Error", "Critical"]);
                level.SelectedItem = EvidenceSeverity.Warning;
                viewer.SafeText = "not present";
                await Search();
                viewer.Records.Should().BeEmpty();
                viewer.ActivityStatus.Should().Contain("No matches");
                window.FindControl<Expander>("RawData")!.IsVisible.Should().BeFalse();
                Click(window, "ResetFilters");
                window.FindControl<TextBox>("SearchText")!.IsFocused.Should().BeTrue();
                level.SelectedItem.Should().BeNull();
                await Search();
                viewer.Records.Select(item => item.Level).Should().BeEquivalentTo(["Trace", "Debug", "Information", "Warning", "Error", "Critical"]);
                level.SelectedItem = EvidenceSeverity.Error;
                window.FindControl<TabControl>("HistoryTabs")!.SelectedIndex = 0;
                viewer.Severity.Should().BeNull();
                viewer.HasPage.Should().BeFalse();
                window.FindControl<ComboBox>("AuditResult")!.SelectedItem = SecurityAuditOutcome.Denied;
                window.FindControl<TabControl>("HistoryTabs")!.SelectedIndex = 1;
                viewer.AuditOutcome.Should().BeNull();
                level.SelectedItem.Should().BeNull();
                await Search();
                viewer.Records.Should().HaveCount(6);
                log.Messages.Should().BeEmpty();
            }

            finally { window.Close(); }

            async Task Search()
            {
                var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName is nameof(EvidenceViewModel.CanQuery) && viewer.CanQuery) { finished.TrySetResult(); }
                }
                viewer.PropertyChanged += Changed;
                try
                {
                    Click(window, "Search");
                    await finished.Task.WaitAsync(TestContext.Current.CancellationToken);
                    viewer.HasPage.Should().BeTrue("{0}: {1}", viewer.ActivityStatus, string.Join("; ", log.Messages));
                }
                finally { viewer.PropertyChanged -= Changed; }
            }
        });
    }

    [Fact]
    public async Task Invalid_input_and_storage_failure_are_distinct_without_leaking_exception_or_search_text()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var log = new Logger<EvidenceViewModel>();
        var reader = new Reader { Read = () => throw new IOException("private path") };
        var viewer = Viewer(reader, logger: log);
        viewer.Source = EvidenceSource.Log;
        viewer.Severity = EvidenceSeverity.Error;
        viewer.SafeText = new string('a', 257);
        await viewer.SearchAsync();
        reader.Queries.Should().BeEmpty();
        viewer.ActivityStatus.Should().Contain("256").And.NotContain("GUID");
        viewer.SafeText = "private search";
        await viewer.SearchAsync();
        viewer.HasPage.Should().BeFalse();
        viewer.ActivityStatus.Should().Contain("activity store").And.NotContain("GUID").And.NotContain("private")
            .And.NotContain("No matches");
        log.Messages.Should().Contain(message => message.Contains("Filters", StringComparison.Ordinal))
            .And.Contain(message => message.Contains("Read", StringComparison.Ordinal))
            .And.NotContain(message => message.Contains("private", StringComparison.Ordinal));
        viewer.Close();
    }

    [Fact]
    public async Task Display_failure_is_not_a_filter_error_or_an_empty_search()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var log = new Logger<EvidenceViewModel>();
        var viewer = Viewer(reader, logger: log);
        viewer.PropertyChanged += FailDisplay;
        await viewer.SearchAsync();
        reader.Queries.Should().BeEmpty();
        viewer.HasPage.Should().BeFalse();
        viewer.ActivityStatus.Should().Contain("Displaying").And.NotContain("GUID").And.NotContain("private");
        log.Messages.Should().ContainSingle().Which.Should().Contain("Display").And.NotContain("private");
        viewer.Close();

        void FailDisplay(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is not nameof(EvidenceViewModel.ActivityStatus)
                || !viewer.ActivityStatus.StartsWith("Searching", StringComparison.Ordinal)) { return; }
            viewer.PropertyChanged -= FailDisplay;
            throw new InvalidOperationException("private display content");
        }
    }

    [Fact]
    public async Task FindUsesOnlyExactSerializedPageWithoutChangingQueryCursorRecordsOrDiagnostics()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var logger = new Logger<EvidenceViewModel>();
        var serviceLogger = new Logger<DurableEvidenceQuery>();
        var viewer = Viewer(reader, logger: logger, serviceLogger: serviceLogger);
        await viewer.SearchAsync();
        var text = viewer.ResultText;
        var records = viewer.Records;
        var query = reader.Queries.Single();
        var expected = new EvidencePage(EvidencePageStatus.Available, [reader.Record], null, [], EvidencePage.StorageDisclosure);
        // The cursor is host-issued; every other serialized byte is the admitted service projection.
        text.Should().Contain(Encoding.UTF8.GetString(DurableEvidenceQuery.Serialize(expected)).Split("\"Cursor\":null")[0]);
        Encoding.UTF8.GetByteCount(text).Should().BeLessThanOrEqualTo(EvidencePage.MaximumBytes);
        viewer.Select(records[0]);
        var logs = serviceLogger.Messages.ToArray();
        viewer.FindQuery = "aaa";
        viewer.FindLiteral(SnapshotFindDirection.First);
        var start = text.IndexOf("aaaaaaa", StringComparison.Ordinal);
        viewer.FindSelection.Should().Be(new SnapshotLiteralSpan(start, 3));
        viewer.FindLiteral(SnapshotFindDirection.Next);
        viewer.FindSelection.Should().Be(new SnapshotLiteralSpan(start + 3, 3));
        viewer.FindLiteral(SnapshotFindDirection.Next);
        viewer.FindSelection.Should().BeNull();
        viewer.FindStatus.Should().Contain("End of forward direction").And.Contain("no wrap");
        viewer.CanMoveFind.Should().BeTrue();
        viewer.FindLiteral(SnapshotFindDirection.Previous);
        viewer.FindSelection.Should().Be(new SnapshotLiteralSpan(start, 3));
        viewer.FindLiteral(SnapshotFindDirection.Previous);
        viewer.FindSelection.Should().BeNull();
        viewer.FindStatus.Should().Contain("End of backward direction");
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindSelection!.Start.Should().Be(start);
        viewer.FindQuery = "AAA";
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindMatchText.Should().Be("AAA");
        viewer.FindQuery = "secret-volatile-query-not-in-page";
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindStatus.Should().Contain("No literal match").And.Contain("not a retained-source or all-clear result");
        viewer.ClearFind();
        Retired(viewer);
        viewer.ResultText.Should().BeSameAs(text);
        viewer.Records.Should().BeSameAs(records);
        viewer.CanNext.Should().BeTrue();
        viewer.CanReadTrace.Should().BeTrue();
        reader.Queries.Should().ContainSingle().Which.Should().BeSameAs(query);
        serviceLogger.Messages.Should().Equal(logs);
        logger.Messages.Should().BeEmpty();
        await viewer.NextAsync();
        reader.Queries[1].Should().BeSameAs(query);
        reader.Checkpoints[1].Should().NotBeNull();
        viewer.Close();
    }

    [Theory]
    [InlineData("escaped-rune", "\\uD83D\\uDE42")]
    [InlineData("serialized-not-body", "\ud83d\ude42")]
    [InlineData("regex-literal", ".*?[a]")]
    [InlineData("spaces", " xyz ")]
    [InlineData("bound-characters", "characters")]
    [InlineData("bound-bytes", "bytes")]
    public async Task ValidQueriesPreserveExactSerializedEscapesCaseSpacesAndUtf16Locations(string kind, string literal)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var viewer = Viewer(reader);
        await viewer.SearchAsync();
        var query = kind switch
        {
            "bound-characters" => new string('a', 256),
            "bound-bytes" => new string('界', 170) + "é",
            _ => literal,
        };
        viewer.FindQuery = query;
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindQuery.Should().Be(query);
        var start = viewer.ResultText.IndexOf(query, StringComparison.Ordinal);
        viewer.FindSelection.Should().Be(start < 0 ? null : new SnapshotLiteralSpan(start, query.Length));
        if (start >= 0)
        {
            viewer.FindMatchText.Should().Be(query);
            viewer.FindStatus.Should().Contain($"UTF-16 [{start}, {start + query.Length})");
        }
        reader.Queries.Should().ContainSingle();
        viewer.Close();
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("characters")]
    [InlineData("bytes")]
    [InlineData("high-surrogate")]
    [InlineData("low-surrogate")]
    [InlineData("control")]
    [InlineData("newline")]
    [InlineData("format")]
    [InlineData("line-separator")]
    [InlineData("paragraph-separator")]
    public async Task InvalidQueriesAreRejectedWithoutTruncationContentLoggingOrExtraRead(string kind)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var logger = new Logger<EvidenceViewModel>();
        var viewer = Viewer(reader, logger: logger);
        await viewer.SearchAsync();
        var text = viewer.ResultText;
        var query = kind switch
        {
            "empty" => "",
            "characters" => new string('x', 257),
            "bytes" => new string('界', 171),
            "high-surrogate" => new string('\ud800', 1),
            "low-surrogate" => new string('\udc00', 1),
            "control" => "private\0literal",
            "newline" => "private\nliteral",
            "format" => "private\u202eliteral",
            "line-separator" => "private\u2028literal",
            _ => "private\u2029literal",
        };
        viewer.FindQuery = query;
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindQuery.Should().Be(query);
        viewer.FindSelection.Should().BeNull();
        viewer.CanMoveFind.Should().BeFalse();
        viewer.FindStatus.Should().Be("Find cannot use this query. Enter nonempty, valid text on one line within the displayed limits, without control or format characters. Nothing was shortened.");
        viewer.ResultText.Should().BeSameAs(text);
        logger.Messages.Should().ContainSingle().Which.Should().Contain(nameof(InvalidDataException)).And.NotContain("private");
        reader.Queries.Should().ContainSingle();
        viewer.Close();
        Retired(viewer);
    }

    [Theory]
    [InlineData("Source")]
    [InlineData("SafeText")]
    [InlineData("SessionFilter")]
    [InlineData("TaskFilter")]
    [InlineData("TraceFilter")]
    [InlineData("SpanFilter")]
    [InlineData("RequestFilter")]
    [InlineData("InvocationFilter")]
    [InlineData("ApprovalFilter")]
    [InlineData("CorrelationFilter")]
    [InlineData("FromFilter")]
    [InlineData("UntilFilter")]
    [InlineData("EventIdFilter")]
    [InlineData("CategoryFilter")]
    [InlineData("ActionIdFilter")]
    [InlineData("Severity")]
    [InlineData("AuditOutcome")]
    [InlineData("ClearAdvanced")]
    public async Task EveryFilterEditRetiresFindPageSelectionAndContinuationWithoutReading(string filter)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var viewer = Viewer(reader);
        if (string.Equals(filter, "ClearAdvanced", StringComparison.Ordinal)) { viewer.CategoryFilter = "old"; }
        await viewer.SearchAsync();
        Match(viewer);
        viewer.Select(viewer.Records[0]);
        switch (filter)
        {
            case "Source": viewer.Source = EvidenceSource.DailyLog; break;
            case "SafeText": viewer.SafeText = "new"; break;
            case "SessionFilter": viewer.SessionFilter = "new"; break;
            case "TaskFilter": viewer.TaskFilter = "new"; break;
            case "TraceFilter": viewer.TraceFilter = "new"; break;
            case "SpanFilter": viewer.SpanFilter = "new"; break;
            case "RequestFilter": viewer.RequestFilter = "new"; break;
            case "InvocationFilter": viewer.InvocationFilter = "new"; break;
            case "ApprovalFilter": viewer.ApprovalFilter = "new"; break;
            case "CorrelationFilter": viewer.CorrelationFilter = "new"; break;
            case "FromFilter": viewer.FromFilter = "new"; break;
            case "UntilFilter": viewer.UntilFilter = "new"; break;
            case "EventIdFilter": viewer.EventIdFilter = "0"; break;
            case "CategoryFilter": viewer.CategoryFilter = "new"; break;
            case "ActionIdFilter": viewer.ActionIdFilter = "new"; break;
            case "Severity": viewer.Severity = EvidenceSeverity.Warning; break;
            case "AuditOutcome": viewer.AuditOutcome = SecurityAuditOutcome.Denied; break;
            default: viewer.ClearAdvancedFilters(); break;
        }
        Retired(viewer);
        viewer.ResultText.Should().BeEmpty();
        viewer.CanFind.Should().BeFalse();
        viewer.CanNext.Should().BeFalse();
        viewer.CanReadTrace.Should().BeFalse();
        reader.Queries.Should().ContainSingle();
        viewer.Close();
    }

    [Theory]
    [InlineData("Search")]
    [InlineData("Next")]
    [InlineData("Trace")]
    [InlineData("Segment")]
    public async Task EachExplicitReadRetiresFindBeforeAwaitAndReplacesOnlyWithItsOwnPage(string operation)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var viewer = Viewer(reader);
        await viewer.SearchAsync();
        Match(viewer);
        viewer.Select(viewer.Records[0]);
        var segment = viewer.Segments[0];
        var held = new TaskCompletionSource<EvidenceReadBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = () => new(held.Task);
        var pending = operation switch
        {
            "Search" => viewer.SearchAsync(),
            "Next" => viewer.NextAsync(),
            "Trace" => viewer.ReadTraceAsync(),
            _ => viewer.NavigateAsync(segment),
        };
        Retired(viewer);
        viewer.CanFind.Should().BeFalse();
        viewer.ResultText.Should().BeEmpty();
        held.SetResult(reader.Batch());
        await pending;
        Retired(viewer);
        viewer.CanFind.Should().BeTrue();
        reader.Queries.Should().HaveCount(2);
        if (string.Equals(operation, "Next", StringComparison.Ordinal)) { reader.Queries[1].Should().BeSameAs(reader.Queries[0]); }
        if (string.Equals(operation, "Trace", StringComparison.Ordinal)) { reader.Queries[1].TraceId.Should().Be(reader.Record.Trace!.TraceId); }
        if (string.Equals(operation, "Segment", StringComparison.Ordinal)) { reader.Queries[1].Record.Should().Be(segment.Record); }
        viewer.Close();
    }

    [Theory]
    [InlineData("filter")]
    [InlineData("span")]
    [InlineData("source")]
    [InlineData("privacy")]
    [InlineData("close")]
    public async Task CancellationAndLateResultsCannotRestoreRetiredFindOrPage(string invalidation)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var access = new Access();
        var viewer = Viewer(reader, access);
        viewer.SpanFilter = reader.Record.Trace!.SpanId;
        await viewer.SearchAsync();
        Match(viewer);
        viewer.Select(viewer.Records[0]);
        viewer.CanReadTrace.Should().BeTrue();
        viewer.CanNext.Should().BeTrue();
        var held = new TaskCompletionSource<EvidenceReadBatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Read = () => new(held.Task);
        var pending = viewer.SearchAsync();
        if (string.Equals(invalidation, "filter", StringComparison.Ordinal)) { viewer.CategoryFilter = "changed"; }
        if (string.Equals(invalidation, "span", StringComparison.Ordinal)) { viewer.SpanFilter = "0123456789abcdef"; }
        if (string.Equals(invalidation, "source", StringComparison.Ordinal)) { viewer.Source = EvidenceSource.DailyLog; }
        if (string.Equals(invalidation, "privacy", StringComparison.Ordinal)) { access.CanInspect = false; viewer.FindLiteral(SnapshotFindDirection.First); }
        if (string.Equals(invalidation, "close", StringComparison.Ordinal)) { viewer.Close(); }
        held.SetResult(reader.Batch());
        await pending;
        Retired(viewer);
        viewer.ResultText.Should().BeEmpty();
        viewer.Records.Should().BeEmpty();
        viewer.Segments.Should().BeEmpty();
        viewer.CanNext.Should().BeFalse();
        viewer.CanReadTrace.Should().BeFalse();
        viewer.CanReadRequest.Should().BeFalse();
        viewer.CanReadActivity.Should().BeFalse();
        viewer.CanFind.Should().BeFalse();
        viewer.Close();
    }

    [Theory]
    [InlineData(EvidencePageStatus.Unavailable)]
    [InlineData(EvidencePageStatus.ScanLimitReached)]
    [InlineData(EvidencePageStatus.MissingOrRemoved)]
    [InlineData(EvidencePageStatus.Partial)]
    [InlineData(EvidencePageStatus.Corrupt)]
    [InlineData(EvidencePageStatus.Truncated)]
    [InlineData(EvidencePageStatus.Changed)]
    [InlineData(EvidencePageStatus.SnapshotExpired)]
    [InlineData(EvidencePageStatus.TimedOut)]
    public async Task IncompleteSourceStatusNeverEnablesFindOrClaimsAllClear(EvidencePageStatus status)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var viewer = Viewer(reader);
        await viewer.SearchAsync();
        Match(viewer);
        reader.Read = () => new(reader.Batch() with { Status = status });
        await viewer.SearchAsync();
        Retired(viewer);
        viewer.CanFind.Should().BeFalse();
        viewer.Status.Should().StartWith(status.ToString());
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindStatus.Should().Contain("unavailable").And.NotContain("No literal match");
        viewer.FindSelection.Should().BeNull();
        viewer.Close();
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    [InlineData("missing-store")]
    [InlineData("included-source")]
    [InlineData("omitted")]
    [InlineData("unavailable-history")]
    public async Task FailureUnsupportedUnavailableOrOmittedContentRetiresFindWithoutSourceFallback(string kind)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var viewer = Viewer(reader);
        await viewer.SearchAsync();
        Match(viewer);
        reader.Read = kind switch
        {
            "unsupported" => () => throw new NotSupportedException(),
            "failed" => () => throw new InvalidDataException(),
            "cancelled" => () => throw new OperationCanceledException(),
            "missing-store" => () => throw new FileNotFoundException(),
            "included-source" => () => new(reader.Batch() with { UnavailableSources = [EvidenceSource.DailyLog] }),
            "omitted" => () => new(reader.Batch() with { Candidates = [new(new(1, EvidenceSource.Log, "one", 0), reader.Record with { ContentOmitted = true })] }),
            _ => reader.Read,
        };
        if (string.Equals(kind, "unavailable-history", StringComparison.Ordinal)) { viewer.Source = EvidenceSource.Conversation; }
        await viewer.SearchAsync();
        Retired(viewer);
        viewer.CanFind.Should().BeFalse();
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindSelection.Should().BeNull();
        viewer.FindStatus.Should().Contain("unavailable");
        reader.Queries.Should().HaveCount(string.Equals(kind, "unavailable-history", StringComparison.Ordinal) ? 1 : 2);
        viewer.Close();
    }

    [Fact]
    public async Task PrivacyRevocationAndReentrantPublicationRetireTheExactMatchWithoutNewReads()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var access = new Access();
        var viewer = Viewer(reader, access);
        await viewer.SearchAsync();
        viewer.FindQuery = "aaa";
        viewer.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.FindSelection), StringComparison.Ordinal) && viewer.FindSelection is not null)
            {
                viewer.Source = EvidenceSource.DailyLog;
            }
        };
        viewer.FindLiteral(SnapshotFindDirection.First);
        Retired(viewer);
        viewer.ResultText.Should().BeEmpty();
        await viewer.SearchAsync();
        Match(viewer);
        access.CanInspect = false;
        viewer.FindQuery = "must-not-survive";
        Retired(viewer);
        viewer.ResultText.Should().BeEmpty();
        viewer.CanFind.Should().BeFalse();
        viewer.Close();
        viewer.FindQuery = "closed";
        viewer.FindLiteral(SnapshotFindDirection.First);
        Retired(viewer);
        reader.Queries.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(EvidenceSource.All, true)]
    [InlineData(EvidenceSource.CombinedLog, false)]
    public async Task OnlyAllMayRetainItsExplicitUnavailableHistoryDisclosure(EvidenceSource source, bool admitted)
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        reader.Read = () => new(reader.Batch() with { UnavailableSources = [EvidenceSource.Session, EvidenceSource.Conversation] });
        var viewer = Viewer(reader);
        viewer.Source = source;
        await viewer.SearchAsync();
        viewer.CanFind.Should().Be(admitted);
        viewer.FindQuery = "aaa";
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.HasFindSelection.Should().Be(admitted);
        reader.Queries.Should().ContainSingle();
        viewer.Close();
    }

    [Fact]
    public async Task NativeSearchReportsAccessibleUnavailableStatusAndOnlyExplicitSearchRecovers()
    {
        await HeadlessSession.RunAsync(() =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader { Read = () => throw new FileNotFoundException() };
            var viewer = Viewer(reader);
            viewer.Source = EvidenceSource.Log;
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                var status = window.GetLogicalDescendants().OfType<NamedTextBlock>()
                    .Single(control => string.Equals(Avalonia.Automation.AutomationProperties.GetName(control),
                        "Search results", StringComparison.Ordinal));
                Click(window, "Search");
                viewer.Status.Should().StartWith("Unavailable: 0 records.").And.Contain("Verify source access")
                    .And.Contain("fresh search").And.NotContain("End of this filtered snapshot");
                status.Text.Should().Be(viewer.ActivityStatus).And.Contain("Unavailable");
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Contain(viewer.ActivityStatus);
                window.FindControl<Expander>("RawData")!.IsVisible.Should().BeFalse();
                viewer.CanFind.Should().BeFalse();
                reader.Queries.Should().ContainSingle();
                reader.Read = () => new(reader.Batch());
                viewer.Status.Should().StartWith("Unavailable");
                reader.Queries.Should().ContainSingle();
                Click(window, "Search");
                viewer.Records.Should().ContainSingle().Which.Should().BeSameAs(reader.Record);
                viewer.Status.Should().StartWith("Available: 1 records.");
                status.Text.Should().Be(viewer.ActivityStatus);
                viewer.CanFind.Should().BeTrue();
                reader.Queries.Should().HaveCount(2);
            }
            finally { window.Close(); }
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task RealSerializerBudgetOmissionNeverExpandsContentForFind()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var oversized = reader.Record with { Text = new string('a', EvidencePage.MaximumBytes) };
        reader.Read = () => new(reader.Batch() with
        {
            Candidates = [new(new(1, EvidenceSource.Log, oversized.Reference.Id.Value.ToString("D"), 0), oversized)],
        });
        var viewer = Viewer(reader);
        await viewer.SearchAsync();
        Encoding.UTF8.GetByteCount(viewer.ResultText).Should().BeLessThanOrEqualTo(EvidencePage.MaximumBytes);
        viewer.Records.Should().ContainSingle().Which.ContentOmitted.Should().BeTrue();
        viewer.Records[0].Text.Should().BeNull();
        viewer.CanFind.Should().BeFalse();
        viewer.FindQuery = "aaa";
        viewer.FindQuery.Should().BeEmpty();
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindSelection.Should().BeNull();
        reader.Queries.Should().ContainSingle();
        viewer.Close();
    }

    [Fact]
    public async Task SpanValuesAreNeverIncludedInDiagnosticMessagesOnSuccessOrFailure()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reader = new Reader();
        var logger = new Logger<EvidenceViewModel>();
        var serviceLogger = new Logger<DurableEvidenceQuery>();
        var viewer = Viewer(reader, logger: logger, serviceLogger: serviceLogger);
        viewer.SpanFilter = "0123456789abcdef";
        await viewer.SearchAsync();
        reader.Queries.Should().ContainSingle().Which.SpanId.Should().Be(viewer.SpanFilter);
        viewer.SpanFilter = "0123456789ABCDEF";
        await viewer.SearchAsync();
        reader.Queries.Should().ContainSingle();
        logger.Messages.Should().NotBeEmpty();
        serviceLogger.Messages.Should().NotBeEmpty();
        logger.Messages.Concat(serviceLogger.Messages).Should()
            .OnlyContain(message => !message.Contains("0123456789abcdef", StringComparison.OrdinalIgnoreCase));
        viewer.Close();
    }

    [Fact]
    public async Task InternalSpanScopeRevokesWithoutReadingAndClearFiltersDropsAllCorrelation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader();
            var viewer = Viewer(reader);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                await viewer.SearchAsync();
                viewer.Select(viewer.Records[0]);
                Match(viewer);
                window.UpdateLayout();
                window.FindControl<TextBox>("SpanId").Should().BeNull();
                window.FindControl<TextBox>("TraceId").Should().BeNull();
                window.FindControl<Button>("OpenTools").Should().BeNull();
                window.View.GetVisualDescendants().OfType<HyperlinkButton>().Should().Contain(link =>
                    string.Equals(link.Content as string, "Follow this trace", StringComparison.Ordinal) && link.IsEffectivelyVisible);
                viewer.SpanFilter = "0123456789abcdef";
                viewer.Records.Should().BeEmpty();
                viewer.Segments.Should().BeEmpty();
                viewer.ResultText.Should().BeEmpty();
                viewer.CanNext.Should().BeFalse();
                viewer.CanReadTrace.Should().BeFalse();
                Retired(viewer);
                reader.Queries.Should().ContainSingle();
                viewer.TraceFilter = new string('a', 32);
                viewer.EventIdFilter = "0";
                viewer.ClearAdvancedFilters();
                viewer.SpanFilter.Should().Be("0123456789abcdef");
                viewer.TraceFilter.Should().Be(new string('a', 32));
                viewer.EventIdFilter.Should().BeEmpty();
                reader.Queries.Should().ContainSingle();
                Click(window, "ResetFilters");
                viewer.TraceFilter.Should().BeEmpty();
                viewer.SpanFilter.Should().BeEmpty();
                reader.Queries.Should().ContainSingle();
                await viewer.SearchAsync();
                reader.Queries[^1].SpanId.Should().BeNull();
                reader.Queries[^1].TraceId.Should().BeNull();
                viewer.SpanFilter = "0123456789abcdef";
                window.Close();
                viewer.SpanFilter.Should().BeEmpty();
                window.View.DataContext.Should().BeNull();
                viewer.TraceFilter.Should().BeEmpty();
                viewer.CanQuery.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task NativeButtonsKeyboardFocusAutomationAndClipboardBlockingUseOnlyTheCurrentPage()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var reader = new Reader();
            var viewer = Viewer(reader);
            var window = new EvidenceWindow(viewer);
            window.Show();
            try
            {
                await viewer.SearchAsync();
                var query = window.FindControl<TextBox>("LiteralQuery")!;
                var match = window.FindControl<NamedTextBlock>("LiteralMatch")!;
                var status = window.FindControl<NamedTextBlock>("FindOutcome")!;
                var raw = window.FindControl<Expander>("RawData")!;
                raw.IsExpanded.Should().BeFalse();
                PressKey(window, Key.F, KeyModifiers.Control);
                raw.IsExpanded.Should().BeTrue();
                query.IsFocused.Should().BeTrue();
                query.Text = "aaa";
                PressKey(query, Key.Enter);
                match.Text.Should().Be("aaa");
                match.IsVisible.Should().BeTrue();
                match.IsFocused.Should().BeTrue();
                ControlAutomationPeer.CreatePeerForElement(match)!.GetName()
                    .Should().Contain("Exact inert Evidence literal selection").And.Contain("aaa");
                ControlAutomationPeer.CreatePeerForElement(status)!.GetName().Should().Contain("UTF-16");
                PressKey(window, Key.F3);
                viewer.FindSelection!.Start.Should().Be(viewer.ResultText.IndexOf("aaaaaaa", StringComparison.Ordinal) + 3);
                PressKey(window, Key.F3, KeyModifiers.Shift);
                viewer.FindSelection!.Start.Should().Be(viewer.ResultText.IndexOf("aaaaaaa", StringComparison.Ordinal));
                Click(window, "FindPrevious");
                match.IsVisible.Should().BeFalse();
                status.Text.Should().Contain("End of backward direction");
                Click(window, "FindFirst");
                match.IsFocused.Should().BeTrue();
                Click(window, "FindNext");
                viewer.FindSelection!.Start.Should().Be(viewer.ResultText.IndexOf("aaaaaaa", StringComparison.Ordinal) + 3);
                foreach (var routedEvent in new[] { TextBox.CopyingToClipboardEvent, TextBox.CuttingToClipboardEvent, TextBox.PastingFromClipboardEvent })
                {
                    var args = new RoutedEventArgs(routedEvent);
                    query.RaiseEvent(args);
                    args.Handled.Should().BeTrue();
                }
                foreach (var key in new[] { Key.C, Key.X, Key.V, Key.Insert })
                {
                    PressKey(query, key, KeyModifiers.Control).Should().BeTrue();
                }
                query.ContextMenu.Should().BeNull();
                query.ContextFlyout.Should().BeNull();
                raw.IsExpanded = false;
                viewer.RawPageText.Should().BeEmpty();
                viewer.FindQuery.Should().BeEmpty();
                Retired(viewer);
                PressKey(window, Key.F, KeyModifiers.Control);
                query.Text = "aaa";
                Click(window, "FindFirst");
                Click(window, "ClearLiteral");
                Retired(viewer);
                query.Text.Should().BeEmpty();
                match.Text.Should().BeEmpty();
                match.IsVisible.Should().BeFalse();
                query.Text = "aaa";
                Click(window, "FindFirst");
                viewer.CategoryFilter = "edited";
                Retired(viewer);
                match.IsVisible.Should().BeFalse();
                match.Text.Should().BeEmpty();
                reader.Queries.Should().ContainSingle();
                PressKey(window, Key.Escape);
                viewer.CanQuery.Should().BeFalse();
            }
            finally { window.Close(); }
        });
    }

    private static bool PressKey(Control control, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        (control is EvidenceWindow window ? window.View : control).RaiseEvent(args);
        return args.Handled;
    }

    private static void Click(EvidenceWindow window, string name) =>
        window.FindControl<Button>(name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Match(EvidenceViewModel viewer)
    {
        viewer.FindQuery = "aaa";
        viewer.FindLiteral(SnapshotFindDirection.First);
        viewer.FindSelection.Should().NotBeNull();
    }

    private static void Retired(EvidenceViewModel viewer)
    {
        viewer.FindQuery.Should().BeEmpty();
        viewer.FindSelection.Should().BeNull();
        viewer.FindMatchText.Should().BeEmpty();
        viewer.HasFindSelection.Should().BeFalse();
        viewer.CanMoveFind.Should().BeFalse();
    }

    private static EvidenceViewModel Viewer(Reader reader, Access? access = null,
        ILogger<EvidenceViewModel>? logger = null, ILogger<DurableEvidenceQuery>? serviceLogger = null)
    {
        access ??= new();
        return new(new(reader, access, TimeProvider.System, serviceLogger ?? NullLogger<DurableEvidenceQuery>.Instance),
            () => access.CanInspect, logger ?? NullLogger<EvidenceViewModel>.Instance);
    }

    private sealed class Access : IEvidenceQueryAccess { public bool CanInspect { get; set; } = true; }

    private sealed class Reader : IEvidenceReader
    {
        internal Reader() => Read = () => new(Batch());
        internal EvidenceRecord Record { get; } = new(new(EvidenceSource.Log, new(Guid.Parse("11111111-1111-1111-1111-111111111111"))),
            DateTimeOffset.UnixEpoch, null, EvidenceSegmentStatus.Present, null,
            new("0123456789abcdef0123456789abcdef", new string('b', 16), null, ActivityTraceFlags.Recorded,
                "Kora.Application", "1.0.0", "session.request", ActivityKind.Internal),
            null, null, "Information", "test", 0, "aaaaaaa AAA .*?[a]  xyz \ud83d\ude42",
            new Dictionary<string, EvidenceValue>(StringComparer.Ordinal) { ["SecurityAudit"] = new(EvidenceValueKind.Boolean, "true") },
            null, null, [new(new string('c', 32), new string('d', 16), EvidenceSegmentStatus.Present,
                new(EvidenceSource.Span, new(Guid.Parse("22222222-2222-2222-2222-222222222222"))))]);
        internal List<EvidenceQuery> Queries { get; } = [];
        internal List<EvidenceReadCheckpoint?> Checkpoints { get; } = [];
        internal Func<ValueTask<EvidenceReadBatch>> Read { get; set; }
        internal EvidenceReadBatch Batch() => new(new(1, 0, 0, 0),
            [new(new(1, EvidenceSource.Log, Record.Reference.Id.Value.ToString("D"), 0), Record)], null, true, false,
            UnavailableSources: []);
        public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
            HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            Checkpoints.Add(checkpoint);
            return Read();
        }
    }

    private sealed class Logger<T> : ILogger<T>
    {
        internal List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception));
    }
}
