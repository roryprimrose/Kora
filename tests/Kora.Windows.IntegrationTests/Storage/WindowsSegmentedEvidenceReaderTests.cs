using System.Diagnostics;
using System.Text.Json;

using AwesomeAssertions;

using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Storage;

[Collection("Evidence query")]
public sealed class WindowsSegmentedEvidenceReaderTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [WindowsFact]
    public async Task Last_hour_error_search_resolves_only_the_matching_log_across_checked_segments()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new Clock();
        var legacy = new WindowsSqliteEvidenceSink(paths, timeProvider: clock);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(paths, Seed(legacy, 1)[0], 2048);
        DiagnosticEnvelope error;
        var span = new HostId<EvidenceIdentity>(Guid.NewGuid());
        using (var store = new WindowsSegmentedEvidenceSink(paths, timeProvider: clock))
        using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            store.Initialize();
            error = Diagnostic(producer) with { Level = "Error" };
            store.WriteDiagnostic(error);
            store.WriteActivity(new(span, error.Trace!, producer.Request, clock.Now, clock.Now,
                HostOperationOutcome.Completed, []));
        }
        using var reopened = new WindowsSegmentedEvidenceSink(paths, timeProvider: clock);
        reopened.Initialize();
        var query = new EvidenceQuery
        {
            Source = EvidenceSource.Log, Order = EvidenceOrder.NewestFirst,
            FromUtc = clock.Now.AddHours(-1), UntilUtc = clock.Now, Severity = EvidenceSeverity.Error,
        };
        var timer = new Stopwatch();
        TimeSpan worker = default, admitted = default, scan = default, merge = default, finished = default;
        var lookups = 0;
        var reader = new WindowsSegmentedEvidenceReader((read, token) =>
        {
            worker = timer.Elapsed;
            var batch = reopened.ReadSegments(set =>
            {
                admitted = timer.Elapsed;
                return read(set);
            }, token);
            finished = timer.Elapsed;
            return batch;
        }, measure: point =>
        {
            switch (point)
            {
                case WindowsSegmentedEvidenceReader.Measurement.ScanStarted: scan = timer.Elapsed; break;
                case WindowsSegmentedEvidenceReader.Measurement.MergeStarted: merge = timer.Elapsed; break;
                case WindowsSegmentedEvidenceReader.Measurement.RelatedLookup: lookups++; break;
            }
        });
        var service = WindowsDailyEvidenceReaderTests.Service(reader);
        for (var pass = 0; pass < 6; pass++)
        {
            using var inspection = Root();
            lookups = 0;
            timer.Restart();
            var page = await service.QueryAsync(query, null, Token);
            timer.Stop();
            output.WriteLine("Pass {0}: total={1:F2} workerStart={2:F2} admission={3:F2} openValidationSnapshot={4:F2} sqlStart={5:F2} mergeDispose={6:F2} finish={7:F2} ms lookups={8}",
                pass, timer.Elapsed.TotalMilliseconds, worker.TotalMilliseconds, (admitted - worker).TotalMilliseconds,
                (scan - admitted).TotalMilliseconds, (merge - scan).TotalMilliseconds, (finished - merge).TotalMilliseconds,
                (timer.Elapsed - finished).TotalMilliseconds, lookups);
            page.Status.Should().Be(EvidencePageStatus.Available);
            page.Cursor.Should().BeNull();
            var match = page.Records.Should().ContainSingle().Which;
            match.Reference.Id.Should().Be(error.EvidenceId);
            match.RelatedSegments.Should().ContainSingle().Which.Record.Should().Be(new EvidenceReference(EvidenceSource.Span, span));
            lookups.Should().Be(2, "only the matching Error needs one span lookup in each segment");
        }
        reopened.ReadSegments(set => set.Segments.Select(view => view.Sink.PersistedReadOnlyValidationCount).ToArray(), Token)
            .Should().Equal(6L, 6L);
        reopened.ReadSegments(set => set.Segments.Select(view => view.Sink.PinnedRowValidationCount).ToArray(), Token)
            .Should().Equal([1L, 0L], "only the unchanged, pinned history can reuse its full row validation");
    }

    [WindowsFact]
    public async Task Pinned_validation_keeps_links_with_their_owner_across_the_full_identity_range()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(paths);
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        using (var host = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            var parent = TraceSnapshot.Capture(host.Activity)!;
            var now = DateTimeOffset.UtcNow;
            foreach (var prefix in "0123456789abcdef")
            {
                using var child = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Evidence);
                var id = Guid.ParseExact($"{prefix}0000000-0000-0000-0000-000000000001", "D");
                legacy.WriteActivity(new(new(id), TraceSnapshot.Capture(child.Activity)!, request, now, now,
                    HostOperationOutcome.Completed, [new(parent.TraceId, parent.SpanId)]));
            }
        }
        using (var store = new WindowsSegmentedEvidenceSink(paths)) { store.Initialize(); }
        using var reopened = new WindowsSegmentedEvidenceSink(paths);
        reopened.Initialize();
        using var viewer = Root();
        var reader = new WindowsSegmentedEvidenceReader(reopened);
        var batch = await reader.ReadAsync(new() { Source = EvidenceSource.Link, SessionId = request.SessionId },
            null, viewer.Request, DateTimeOffset.UtcNow, Token);
        batch.Candidates.Select(item => item.Record.Reference.Id.Value.ToString("D")[0])
            .Should().BeEquivalentTo("0123456789abcdef".ToCharArray());
        batch.HasMore.Should().BeFalse();
    }

    [WindowsFact]
    public async Task Changed_pinned_history_is_fully_validated_even_when_the_requested_trace_excludes_it()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(paths);
        var seed = Seed(legacy, 1)[0];
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(paths, seed, 512);
        using (var store = new WindowsSegmentedEvidenceSink(paths)) { store.Initialize(); }
        using (var connection = WindowsSqliteEvidenceSinkTests.Open(paths))
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "UPDATE application_log_events SET event_name='changed' WHERE rowid=512;";
            (await command.ExecuteNonQueryAsync(Token)).Should().Be(1);
        }
        // Even a matching inventory digest is not proof of successful validation on a new admission.
        var manifest = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName, "inventory.json");
        var inventory = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(manifest, Token))!;
        var segment = inventory["Segments"]![0]!;
        segment["DatabaseDigest"] = Convert.ToHexString(legacy.SegmentDigest());
        var journal = await File.ReadAllBytesAsync(WindowsSqliteEvidenceSinkTests.DatabasePath(paths) + "-journal", Token);
        segment["JournalDigest"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(journal));
        await File.WriteAllTextAsync(manifest, inventory.ToJsonString(), Token);
        using var reopened = new WindowsSegmentedEvidenceSink(paths);
        reopened.Initialize();
        using var viewer = Root();
        var reader = new WindowsSegmentedEvidenceReader(reopened);
        var query = new EvidenceQuery { Source = EvidenceSource.Audit, SessionId = viewer.Request.SessionId,
            TraceId = viewer.Activity!.TraceId.ToHexString() };
        var prepare = () => reopened.TryPrepareNext(null, Token);
        prepare.Should().Throw<InvalidDataException>().WithMessage("*correlation disagrees*");
        var read = () => reader.ReadAsync(query, null, viewer.Request, DateTimeOffset.UtcNow, Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("*correlation disagrees*");
        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("*correlation disagrees*");
    }

    [WindowsFact]
    public async Task Minimum_level_keeps_the_scan_boundary_and_next_matching_identity_for_both_readers()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new Clock();
        var sink = new WindowsSqliteEvidenceSink(paths, timeProvider: clock);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(paths, Seed(sink, 1)[0], 4096);
        clock.Now = clock.Now.AddMinutes(1);
        DiagnosticEnvelope critical;
        using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            critical = Diagnostic(producer) with { Level = "Critical" };
            sink.WriteDiagnostic(critical);
        }
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Severity = EvidenceSeverity.Error };
        using var inspection = Root();
        var single = new WindowsSqliteEvidenceReader(sink);
        var segmented = Reader(new("store", 1, [new("legacy", 0, sink)]));
        EvidencePosition? boundary = null;
        foreach (var reader in new IEvidenceReader[] { single, segmented })
        {
            var first = await reader.ReadAsync(query, null, inspection.Request, clock.Now, Token);
            first.Candidates.Should().BeEmpty();
            first.ScanLimitReached.Should().BeTrue();
            first.HasMore.Should().BeTrue();
            first.ScannedThrough.Should().NotBeNull();
            boundary ??= first.ScannedThrough;
            first.ScannedThrough.Should().Be(boundary);
            var last = await reader.ReadAsync(query, new(first.Snapshot, first.ScannedThrough), inspection.Request, clock.Now, Token);
            last.Candidates.Should().ContainSingle().Which.Record.Reference.Id.Should().Be(critical.EvidenceId);
            last.HasMore.Should().BeFalse();
            last.ScanLimitReached.Should().BeFalse();
        }
    }

    [WindowsFact]
    public async Task Committed_audit_pivot_recovers_interrupted_validation_without_widening_the_operation()
    {
        using var fixture = new InteractionStorageFixture();
        await fixture.InitializeAsync();
        await fixture.GrantAsync("once");
        var clock = new IntegrityClock();
        var sink = LogsStore(fixture.Paths, clock);
        var log = new QueryLogger();
        var segmented = Reader(new("store", 1, [new("legacy", 0, sink)]), log);
        var reader = new WindowsEvidenceReader(segmented, new WindowsDailyEvidenceReader(fixture.Paths), fixture.Store);
        var viewer = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
            NullLogger<EvidenceViewModel>.Instance, fixture.Time, EvidenceSource.AuthorityAudit);
        await viewer.SearchAsync();
        var audit = viewer.Records.First(record => record.ApprovalId is not null);
        var provenance = audit.AuthorityProvenance!;
        var exact = new TraceSnapshot(provenance.TraceId, provenance.SpanId, null,
            ActivityTraceFlags.Recorded, "Kora.Application", "1", "session.request", ActivityKind.Internal);
        var expected = WriteSpan(exact, audit.Host!);
        WriteSpan(exact, HostRequest.Create(RequestOrigin.LocalUi));
        WriteSpan(exact with { TraceId = ActivityTraceId.CreateRandom().ToHexString() }, audit.Host!);
        WriteSpan(exact with { SpanId = ActivitySpanId.CreateRandom().ToHexString() }, audit.Host!);
        viewer.Select(audit);

        await viewer.ReadActivityAsync();

        viewer.Records.Should().ContainSingle().Which.Reference.Should().Be(new EvidenceReference(EvidenceSource.Span, expected));
        log.EventIds.Should().Equal(217);
        viewer.CanNext.Should().BeFalse();
        viewer.BackToResults().Should().BeSameAs(audit);
        clock.Persistent = true;
        await viewer.ReadActivityAsync();
        viewer.HasPage.Should().BeFalse();
        viewer.Records.Should().BeEmpty();
        viewer.CanNext.Should().BeFalse();
        log.EventIds.Should().Equal(217, 218, 217);
        log.Events[1].Keys.Should().BeEquivalentTo(["Source", "RetryState", "{OriginalFormat}"]);
        log.Events[1]["Source"]!.ToString().Should().Be("All");
        log.Events[1]["RetryState"]!.ToString().Should().Be("ThisSegment");
        viewer.BackToResults().Should().BeSameAs(audit);
        viewer.Close();

        HostId<EvidenceIdentity> WriteSpan(TraceSnapshot trace, HostRequest host)
        {
            var id = new HostId<EvidenceIdentity>(Guid.NewGuid());
            sink.WriteActivity(new(id, trace, host, fixture.Time.Now, fixture.Time.Now, HostOperationOutcome.Completed, []));
            return id;
        }
    }

    [WindowsFact]
    public async Task Linked_diagnostics_retry_only_the_exact_first_page_not_a_broader_search_or_continuation()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new IntegrityClock();
        var store = LogsStore(paths, clock, out var seed);
        var log = new QueryLogger();
        var service = WindowsDailyEvidenceReaderTests.Service(Reader(new("store", 1, [new("legacy", 0, store)]), log));
        using var inspection = Root();
        var query = OperationDiagnostics(seed) with { Limit = 1 };
        foreach (var broad in new[] { new EvidenceQuery(), query with { SessionId = null }, query with { TraceId = null },
            query with { SpanId = null }, query with { Record = new(EvidenceSource.Log, seed.EvidenceId) } })
        {
            clock.InterruptNext = true;
            var search = () => service.QueryAsync(broad, null, Token).AsTask();
            await search.Should().ThrowAsync<EvidenceValidationInterruptedException>();
            log.Events[^1]["RetryState"]!.ToString().Should().Be("NotEligible");
        }
        clock.InterruptNext = true;
        var first = await service.QueryAsync(query, null, Token);
        first.Records.Should().ContainSingle().Which.Reference.Source.Should().Be(EvidenceSource.Log);
        first.Cursor.Should().NotBeNull();
        clock.InterruptNext = true;
        var next = () => service.QueryAsync(query, first.Cursor, Token).AsTask();
        await next.Should().ThrowAsync<EvidenceValidationInterruptedException>();
        log.Events[^1]["RetryState"]!.ToString().Should().Be("NotEligible");
        var second = await next();
        second.Records.Should().ContainSingle().Which.Reference.Should().NotBe(first.Records.Single().Reference);
    }

    [WindowsFact]
    public async Task Logs_refresh_recovers_from_one_interrupted_integrity_check_without_skipping_history()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new IntegrityClock();
        var store = LogsStore(paths, clock);
        var viewer = LogsViewer(store);

        await viewer.SearchAsync();

        viewer.HasPage.Should().BeTrue(viewer.ActivityStatus);
        viewer.Records.Should().NotBeEmpty().And.OnlyContain(record => record.Level == "Information");
        var first = viewer.Records.Select(record => record.Reference).ToHashSet();
        viewer.CanNext.Should().BeTrue();
        store.PersistedReadOnlyValidationCount.Should().Be(1);
        await viewer.NextAsync();
        viewer.Records.Should().NotBeEmpty().And.NotContain(record => first.Contains(record.Reference));
        clock.InterruptNext = true;
        await viewer.NextAsync();
        viewer.HasPage.Should().BeFalse();
        viewer.CanNext.Should().BeFalse();
        viewer.ActivityStatus.Should().Contain("checking saved activity");
        viewer.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logs_refresh_shares_one_integrity_retry_across_all_segments_before_returning_any_rows(bool linked)
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = LogsStore(first, new IntegrityClock(), out var seed);
        var active = LogsStore(second, new IntegrityClock());
        var log = new QueryLogger();
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]), log);
        using var inspection = Root();
        var now = new Clock().Now;
        var query = linked ? OperationDiagnostics(seed) : new EvidenceQuery
        {
            Source = EvidenceSource.Log, Order = EvidenceOrder.NewestFirst, FromUtc = now.AddHours(-1),
            UntilUtc = now, Severity = EvidenceSeverity.Information,
        };

        var search = () => reader.ReadAsync(query, null, inspection.Request, now, Token).AsTask();
        await search.Should().ThrowAsync<EvidenceValidationInterruptedException>();
        legacy.PersistedReadOnlyValidationCount.Should().Be(1);
        active.PersistedReadOnlyValidationCount.Should().Be(0);
        log.EventIds.Should().Equal(218, 217);
        log.Events[0]["RetryState"]!.ToString().Should().Be("EarlierSegment");

        var fresh = await search();
        fresh.Candidates.Should().NotBeEmpty();
        fresh.Snapshot.Segmented!.Segments.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public async Task Cancellation_at_the_first_interrupt_or_during_retry_stops_validation_and_releases_the_lease(
        int cancelAt, bool linked)
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        using var cancellation = new CancellationTokenSource();
        var clock = new IntegrityClock(read => { if (read == cancelAt) { cancellation.Cancel(); } });
        var store = LogsStore(paths, clock, out var seed);
        var log = new QueryLogger();
        var reader = Reader(new("store", 1, [new("legacy", 0, store)]), log);
        using var inspection = Root();
        var query = linked ? OperationDiagnostics(seed) : new EvidenceQuery { Source = EvidenceSource.Log };
        var search = () => reader.ReadAsync(query, null,
            inspection.Request, new Clock().Now, cancellation.Token).AsTask();

        var cancelled = await search.Should().ThrowAsync<OperationCanceledException>();
        cancelled.Which.CancellationToken.Should().Be(cancellation.Token);
        log.EventIds.Should().NotContain(218);
        clock.Reads.Should().Be(cancelAt);
        store.PersistedReadOnlyValidationCount.Should().Be(0);
        using var released = store.AcquireReadLease(Token);
    }

    [WindowsFact]
    public async Task Concurrent_segment_checks_share_one_retry_and_release_every_lease_before_failing_the_pivot()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var third = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clocks = new[] { new IntegrityClock(), new IntegrityClock(), new IntegrityClock() };
        var legacy = LogsStore(first, clocks[0], out var seed);
        var sealedStore = LogsStore(second, clocks[1]);
        var active = LogsStore(third, clocks[2]);
        var log = new QueryLogger();
        var reader = Reader(new("store", 3,
            [new("legacy", 0, legacy), new("sealed", 0, sealedStore), new("active", 0, active)]), log);
        using var inspection = Root();
        var search = () => reader.ReadAsync(OperationDiagnostics(seed), null, inspection.Request, new Clock().Now, Token).AsTask();

        await search.Should().ThrowAsync<EvidenceValidationInterruptedException>();
        log.EventIds.Should().Equal(218, 217);
        log.Events[0]["RetryState"]!.ToString().Should().Be("EarlierSegment");
        foreach (var store in new[] { legacy, sealedStore, active })
        {
            using var released = store.AcquireReadLease(Token);
        }
        foreach (var clock in clocks) { clock.InterruptNext = false; }
        var result = await search();
        result.Snapshot.Segmented!.Segments.Select(segment => segment.Id).Should().Equal("legacy", "sealed", "active");
        result.Candidates.Should().NotBeEmpty().And.OnlyContain(candidate => candidate.Record.Host == seed.Host);
    }

    [WindowsFact]
    public async Task Logs_refresh_refuses_persistent_validation_interruption_and_releases_the_lease()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new IntegrityClock { Persistent = true };
        var store = LogsStore(paths, clock);
        var viewer = LogsViewer(store);

        await viewer.SearchAsync();

        viewer.HasPage.Should().BeFalse();
        viewer.CanNext.Should().BeFalse();
        viewer.ActivityStatus.Should().Contain("checking saved activity").And.Contain("Choose Refresh")
            .And.NotContain("SQLite").And.NotContain("Exception");
        clock.Persistent = false;
        await viewer.SearchAsync();
        viewer.Records.Should().NotBeEmpty();
        viewer.Close();
    }

    [WindowsFact]
    public async Task Logs_refresh_distinguishes_a_competing_lease_and_recovers_after_release()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var store = new WindowsSqliteEvidenceSink(paths, timeProvider: new Clock());
        var expected = Seed(store, 1).Single();
        var viewer = LogsViewer(store);
        using (store.AcquireReadLease(Token))
        {
            await viewer.SearchAsync();

            viewer.HasPage.Should().BeFalse();
            viewer.CanNext.Should().BeFalse();
            viewer.ActivityStatus.Should().Contain("in use").And.Contain("Choose Refresh")
                .And.NotContain("operation.lock").And.NotContain("Exception");
        }
        await viewer.SearchAsync();
        viewer.Records.Should().ContainSingle().Which.Reference.Id.Should().Be(expected.EvidenceId);
        viewer.Close();
    }

    private static EvidenceQuery OperationDiagnostics(DiagnosticEnvelope seed) => new()
    {
        Source = EvidenceSource.All, Order = EvidenceOrder.NewestFirst, SessionId = seed.Host!.SessionId,
        TraceId = seed.Trace!.TraceId, SpanId = seed.Trace.SpanId,
    };

    private static WindowsSqliteEvidenceSink LogsStore(OwnedStorageFixture paths, TimeProvider integrityClock) =>
        LogsStore(paths, integrityClock, out _);

    private static WindowsSqliteEvidenceSink LogsStore(OwnedStorageFixture paths, TimeProvider integrityClock,
        out DiagnosticEnvelope seed)
    {
        var sink = new WindowsSqliteEvidenceSink(paths, WindowsSqliteEvidenceSink.PartitionName,
            null, new Clock(), null, null, null, null, integrityClock);
        seed = Seed(sink, 1)[0];
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(paths, seed, 2048);
        return sink;
    }

    private static EvidenceViewModel LogsViewer(WindowsSqliteEvidenceSink store) =>
        new(WindowsDailyEvidenceReaderTests.Service(Reader(new("store", 1, [new("legacy", 0, store)]))),
            () => true, NullLogger<EvidenceViewModel>.Instance, new Clock(), EvidenceSource.Log);

    private sealed class IntegrityClock(Action<int>? onRead = null) : TimeProvider
    {
        private long ticks;
        internal int Reads { get; private set; }
        internal bool InterruptNext { get; set; } = true;
        internal bool Persistent { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp()
        {
            var current = ticks;
            Reads++;
            onRead?.Invoke(Reads);
            if (Persistent || InterruptNext)
            {
                ticks += TimeSpan.FromSeconds(6).Ticks;
                InterruptNext = false;
            }
            return current;
        }
    }

    [WindowsFact]
    public async Task Active_scan_deadline_refuses_the_page_and_releases_the_store_for_subsequent_writes()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(paths);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(paths, Seed(legacy, 1)[0], 512);
        using var store = new WindowsSegmentedEvidenceSink(paths);
        store.Initialize();
        var log = new QueryLogger();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Severity = EvidenceSeverity.Error };
        using (var inspection = Root())
        {
            var reader = new WindowsSegmentedEvidenceReader((read, token) => store.ReadSegments(read, token),
                new ScanDeadlineClock(), log);
            var search = async () => await reader.ReadAsync(query, null, inspection.Request, DateTimeOffset.UtcNow, Token);
            var failure = await search.Should().ThrowAsync<SqliteException>();
            failure.Which.SqliteErrorCode.Should().Be(SQLitePCL.raw.SQLITE_INTERRUPT);
            log.EventIds.Should().Equal(216);
            var fields = log.Events.Should().ContainSingle().Which;
            fields.Keys.Should().BeEquivalentTo(["Phase", "SqliteCode", "SqliteExtendedCode", "{OriginalFormat}"]);
            fields["Phase"]!.ToString().Should().Be("Execute");
            fields["SqliteCode"].Should().Be(failure.Which.SqliteErrorCode);
            fields["SqliteExtendedCode"].Should().Be(failure.Which.SqliteExtendedErrorCode);
        }
        using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            store.WriteDiagnostic(Diagnostic(producer) with { Level = "Critical" });
        }
        using var retry = Root();
        var result = await new WindowsSegmentedEvidenceReader(store, log)
            .ReadAsync(query, null, retry.Request, DateTimeOffset.UtcNow, Token);
        result.Candidates.Should().ContainSingle().Which.Record.Level.Should().Be("Critical");
        log.Events.Should().ContainSingle();
    }

    private sealed class ScanDeadlineClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks += TimeSpan.FromSeconds(5).Ticks;
    }

    private sealed class QueryLogger : ILogger<WindowsSegmentedEvidenceReader>
    {
        internal List<int> EventIds { get; } = [];
        internal List<Dictionary<string, object?>> Events { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            exception.Should().BeNull();
            EventIds.Add(eventId.Id);
            Events.Add(((IEnumerable<KeyValuePair<string, object?>>)(object)state!).ToDictionary(StringComparer.Ordinal));
        }
    }

    [WindowsFact]
    public async Task Later_segment_validation_does_not_consume_an_idle_readers_scan_budget()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(first, Seed(legacy, 1)[0], 512);
        var clock = new ProgressClock();
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new ValidationClock(clock));
        using (var writer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            active.WriteDiagnostic(Diagnostic(writer) with { Level = "Error" });
        }
        clock.Elapsed = TimeSpan.Zero;
        var reader = new WindowsSegmentedEvidenceReader((read, _) =>
            read(new("store", 2, [new("legacy", 0, legacy), new("active", 0, active)])), clock);
        using var inspection = Root();
        var page = await WindowsDailyEvidenceReaderTests.Service(reader).QueryAsync(
            new() { Source = EvidenceSource.Log, Severity = EvidenceSeverity.Error }, null, Token);
        clock.Elapsed.Should().BeGreaterThan(RestrictedSqliteDatabase.DefaultProgressTimeout);
        page.Records.Should().ContainSingle().Which.Level.Should().Be("Error");
        page.Cursor.Should().BeNull();
    }

    private sealed class ProgressClock : TimeProvider
    {
        public TimeSpan Elapsed { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
    }

    private sealed class ValidationClock(ProgressClock clock) : TimeProvider
    {
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp()
        {
            clock.Elapsed += TimeSpan.FromSeconds(1);
            return clock.GetTimestamp();
        }
    }

    [WindowsFact]
    public async Task Any_time_error_search_continues_past_an_empty_scan_across_saved_segments()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new Clock();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: clock);
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: clock);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(first, Seed(legacy, 1)[0], 2050);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(second, Seed(active, 1)[0], 2050);
        clock.Now = clock.Now.AddDays(1);
        DiagnosticEnvelope critical;
        using (var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            critical = Diagnostic(producer) with { Level = "Critical" };
            active.WriteDiagnostic(critical);
        }
        var reader = Reader(new("store", 2, [new("legacy", 0, legacy), new("active", 0, active)]));
        var service = WindowsDailyEvidenceReaderTests.Service(reader);
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Severity = EvidenceSeverity.Error };
        var initial = await service.QueryAsync(query, null, Token);
        initial.Status.Should().Be(EvidencePageStatus.ScanLimitReached);
        initial.Records.Should().BeEmpty();
        initial.Cursor.Should().NotBeNull();
        Seed(active, 1);
        var next = await service.QueryAsync(query, initial.Cursor, Token);
        next.Status.Should().Be(EvidencePageStatus.Available);
        next.Records.Should().ContainSingle().Which.Reference.Id.Should().Be(critical.EvidenceId);
        next.Cursor.Should().BeNull();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(50)]
    public async Task Legacy_and_rotated_rows_share_global_order_page_bounds_and_exact_citations(int limit)
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var clock = new Clock();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: clock);
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: clock);
        var expected = Seed(legacy, 27).Concat(Seed(active, 29)).OrderBy(row => row.EvidenceId.Value.ToString("D"),
            StringComparer.Ordinal).ToArray();
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        var service = WindowsDailyEvidenceReaderTests.Service(reader);
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Limit = limit };
        var actual = new List<EvidenceRecord>();
        string? cursor = null;
        do
        {
            var page = await service.QueryAsync(query, cursor, Token);
            page.Status.Should().Be(EvidencePageStatus.Available);
            page.Records.Count.Should().BeLessThanOrEqualTo(limit);
            Kora.Application.Diagnostics.DurableEvidenceQuery.Serialize(page).Length
                .Should().BeLessThanOrEqualTo(EvidencePage.MaximumBytes);
            actual.AddRange(page.Records);
            cursor = page.Cursor;
        } while (cursor is not null);
        actual.Select(row => row.Reference.Id).Should().Equal(expected.Select(row => row.EvidenceId));
        actual.Select(row => row.Reference.Citation).Distinct(StringComparer.Ordinal).Should().HaveCount(expected.Length);
        foreach (var record in new[] { actual[0], actual[^1] })
        {
            var exact = await service.QueryAsync(query with { Record = record.Reference }, null, Token);
            exact.Records.Single().Should().BeEquivalentTo(record);
        }
    }

    [WindowsFact]
    public async Task Append_does_not_extend_any_snapshot_ceiling()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        Seed(legacy, 2);
        Seed(active, 2);
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Limit = 1 };
        var initial = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
        var added = Seed(active, 3);
        var checkpoint = new EvidenceReadCheckpoint(initial.Snapshot, initial.Candidates[0].Position);
        var remaining = await reader.ReadAsync(query with { Limit = 50 }, checkpoint, inspection.Request, new Clock().Now, Token);
        remaining.Candidates.Should().HaveCount(3);
        remaining.Candidates.Should().NotContain(candidate => added.Any(row => row.EvidenceId == candidate.Record.Reference.Id));
        var roundTrip = JsonSerializer.Deserialize<EvidenceSnapshot>(JsonSerializer.Serialize(initial.Snapshot))!;
        var replay = await reader.ReadAsync(query with { Limit = 50 }, checkpoint with { Snapshot = roundTrip },
            inspection.Request, new Clock().Now, Token);
        replay.Should().BeEquivalentTo(remaining);
    }

    [Theory]
    [InlineData("regression")]
    [InlineData("maintenance")]
    [InlineData("identity")]
    [InlineData("removed")]
    [InlineData("base")]
    [InlineData("version")]
    public async Task Incompatible_snapshot_never_admits_a_changed_inventory(string change)
    {
        using var fixture = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var sink = new WindowsSqliteEvidenceSink(fixture, timeProvider: new Clock());
        Seed(sink, 3);
        var set = new EvidenceSegmentReadSet("store", 1, [new("legacy", 0, sink)]);
        var reader = new WindowsSegmentedEvidenceReader((read, token) =>
        {
            token.ThrowIfCancellationRequested();
            return read(set);
        });
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Limit = 1 };
        var initial = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
        var snapshot = initial.Snapshot;
        switch (change)
        {
            case "regression": set = set with { InventoryGeneration = 0 }; break;
            case "maintenance":
                set = set with { InventoryGeneration = 2 };
                using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(fixture.LocalRoot, WindowsSqliteEvidenceSink.PartitionName, "evidence.db"),
                    Mode = SqliteOpenMode.ReadWrite, Pooling = false,
                }.ToString()))
                {
                    connection.Open();
                    using var command = connection.CreateCommand();
                    command.CommandText = "PRAGMA journal_mode=PERSIST; DELETE FROM application_log_events WHERE rowid=(SELECT max(rowid) FROM application_log_events);";
                    command.ExecuteNonQuery();
                }
                break;
            case "identity": set = set with { StoreIdentity = "other" }; break;
            case "removed": set = set with { Segments = [new("new", 0, sink)] }; break;
            case "base": set = set with { Segments = [new("legacy", 8, sink)] }; break;
            case "version": snapshot = snapshot with { Segmented = snapshot.Segmented! with { Version = 99 } }; break;
        }
        var resume = async () => await reader.ReadAsync(query, new(snapshot, initial.Candidates[0].Position),
            inspection.Request, new Clock().Now, Token);
        await resume.Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task Compatible_rotation_preserves_original_ceilings_and_never_admits_the_new_segment()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        var original = Seed(legacy, 3);
        var added = Seed(active, 2);
        var set = new EvidenceSegmentReadSet("store", 1, [new("legacy", 0, legacy)]);
        var reader = new WindowsSegmentedEvidenceReader((read, token) =>
        {
            token.ThrowIfCancellationRequested();
            return read(set);
        });
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Limit = 1 };
        var initial = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
        set = set with { InventoryGeneration = 2, Segments = [new("legacy", 0, legacy), new("active", 0, active)] };
        var remaining = await reader.ReadAsync(query with { Limit = 50 },
            new(initial.Snapshot, initial.Candidates[0].Position), inspection.Request, new Clock().Now, Token);
        remaining.Candidates.Should().HaveCount(2).And.OnlyContain(candidate =>
            original.Any(row => row.EvidenceId == candidate.Record.Reference.Id));
        remaining.Candidates.Should().NotContain(candidate => added.Any(row => row.EvidenceId == candidate.Record.Reference.Id));
        remaining.Snapshot.Should().Be(initial.Snapshot);
    }

    [Theory]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(4100)]
    public async Task Scan_budget_is_global_not_per_segment_and_resumes_after_the_last_scanned_row(int total)
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        var seed1 = Seed(legacy, 1)[0];
        var seed2 = Seed(active, 1)[0];
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(first, seed1, total / 2);
        WindowsSqliteEvidenceSinkTests.SeedDiagnosticHistory(second, seed2, total - total / 2);
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        using var inspection = Root();
        var query = new EvidenceQuery { Source = EvidenceSource.Log, Text = "not present" };
        var capped = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
        capped.ScanLimitReached.Should().Be(total > WindowsSqliteEvidenceReader.MaximumScannedRows);
        capped.HasMore.Should().Be(total > WindowsSqliteEvidenceReader.MaximumScannedRows);
        capped.Candidates.Should().BeEmpty();
        capped.ScannedThrough.Should().NotBeNull();
        var remainder = await reader.ReadAsync(query, new(capped.Snapshot, capped.ScannedThrough),
            inspection.Request, new Clock().Now, Token);
        remainder.HasMore.Should().BeFalse();
        remainder.ScanLimitReached.Should().BeFalse();
        if (total > WindowsSqliteEvidenceReader.MaximumScannedRows)
        {
            remainder.ScannedThrough.Should().NotBe(capped.ScannedThrough);
        }
        var visible = await reader.ReadAsync(query with { Text = null },
            new(capped.Snapshot, capped.ScannedThrough), inspection.Request, new Clock().Now, Token);
        visible.Candidates.Should().HaveCount(total - WindowsSqliteEvidenceReader.MaximumScannedRows);
    }

    [WindowsFact]
    public async Task Audit_offsets_are_applied_before_sequence_filters_without_changing_citations()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        var oldId = WriteAudit(legacy);
        var newId = WriteAudit(active);
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 1, active)]));
        using var inspection = Root();
        var all = await reader.ReadAsync(new() { Source = EvidenceSource.Audit }, null,
            inspection.Request, new Clock().Now, Token);
        all.Candidates.Single(row => row.Record.Reference.Id == oldId).Record.AuditSequence.Should().Be(1);
        all.Candidates.Single(row => row.Record.Reference.Id == newId).Record.AuditSequence.Should().Be(2);
        var filtered = await reader.ReadAsync(new()
        {
            Source = EvidenceSource.Audit, FromAuditSequence = 2, UntilAuditSequence = 2,
        }, null, inspection.Request, new Clock().Now, Token);
        filtered.Candidates.Single().Record.Reference.Should().Be(new EvidenceReference(EvidenceSource.Audit, newId));
        var overflowing = Reader(new("store", 1, [new("active", long.MaxValue, active)]));
        var overflow = () => overflowing.ReadAsync(new() { Source = EvidenceSource.Audit }, null,
            inspection.Request, new Clock().Now, Token).AsTask();
        await overflow.Should().ThrowAsync<OverflowException>();
    }

    [WindowsFact]
    public async Task Cross_segment_spans_and_links_resolve_only_inside_the_selected_session_and_snapshot()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        CompletedActivityEnvelope parent;
        CompletedActivityEnvelope child;
        DiagnosticEnvelope diagnostic;
        using (var producer = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            var trace = TraceSnapshot.Capture(producer.Activity)!;
            parent = new(new(Guid.NewGuid()), trace, request, new Clock().Now, new Clock().Now,
                HostOperationOutcome.Completed, []);
            legacy.WriteActivity(parent);
            using (var nested = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Evidence))
            {
                var childTrace = TraceSnapshot.Capture(nested.Activity)!;
                child = new(new(Guid.NewGuid()), childTrace, request, new Clock().Now, new Clock().Now,
                    HostOperationOutcome.Completed, [new(trace.TraceId, trace.SpanId)]);
                active.WriteActivity(child);
            }
            diagnostic = Diagnostic(producer);
            active.WriteDiagnostic(diagnostic);
        }
        var foreignRequest = HostRequest.Create(RequestOrigin.LocalUi);
        using (var foreignProducer = HostActivity.BeginRoot(foreignRequest, HostActivityLayer.Application, HostOperation.Request))
        {
            active.WriteActivity(new(new(Guid.NewGuid()), TraceSnapshot.Capture(foreignProducer.Activity)!,
                foreignRequest, new Clock().Now, new Clock().Now, HostOperationOutcome.Completed,
                [new(parent.Trace.TraceId, parent.Trace.SpanId)]));
        }
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        using var inspection = Root();
        var query = new EvidenceQuery { SessionId = request.SessionId };
        var initial = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
        var parentReference = new EvidenceReference(EvidenceSource.Span, parent.EvidenceId);
        initial.Candidates.Single(row => row.Record.Reference.Id == diagnostic.EvidenceId)
            .Record.RelatedSegments.Single().Record.Should().Be(parentReference);
        initial.Candidates.Single(row => row.Record.Reference == new EvidenceReference(EvidenceSource.Span, child.EvidenceId))
            .Record.RelatedSegments.Should().HaveCount(2).And.OnlyContain(segment => segment.Record == parentReference);
        var link = initial.Candidates.Single(row => row.Record.Reference.Source == EvidenceSource.Link).Record;
        link.RelatedSegments.Single().Record.Should().Be(parentReference);
        var exactLink = await reader.ReadAsync(query with { Record = link.Reference }, null,
            inspection.Request, new Clock().Now, Token);
        exactLink.Candidates.Single().Record.Should().BeEquivalentTo(link);
        var foreign = await reader.ReadAsync(query with { SessionId = foreignRequest.SessionId },
            null, inspection.Request, new Clock().Now, Token);
        foreign.Candidates.Should().HaveCount(2).And.OnlyContain(candidate =>
            candidate.Record.Host!.SessionId == foreignRequest.SessionId);
        foreign.Candidates.SelectMany(candidate => candidate.Record.RelatedSegments).Should()
            .OnlyContain(segment => segment.Record == null && segment.Status == EvidenceSegmentStatus.MissingOrRemoved);
    }

    [WindowsFact]
    public async Task Appended_span_cannot_fill_a_missing_reference_in_an_existing_snapshot()
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        legacy.Initialize();
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        using var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var diagnostic = Diagnostic(producer);
        active.WriteDiagnostic(diagnostic);
        var query = new EvidenceQuery { Source = EvidenceSource.Log, SessionId = producer.Request.SessionId };
        EvidenceReadBatch initial;
        using (var inspection = Root())
        {
            initial = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
            initial.Candidates.Single().Record.RelatedSegments.Single().Status
                .Should().Be(EvidenceSegmentStatus.MissingOrRemoved);
        }
        var parentId = new HostId<EvidenceIdentity>(Guid.NewGuid());
        legacy.WriteActivity(new(parentId, diagnostic.Trace!, producer.Request,
            new Clock().Now, new Clock().Now, HostOperationOutcome.Completed, []));
        using (var inspection = Root())
        {
            var old = await reader.ReadAsync(query, new(initial.Snapshot, null), inspection.Request, new Clock().Now, Token);
            old.Candidates.Single().Record.RelatedSegments.Single().Status
                .Should().Be(EvidenceSegmentStatus.MissingOrRemoved);
            var fresh = await reader.ReadAsync(query, null, inspection.Request, new Clock().Now, Token);
            fresh.Candidates.Single().Record.RelatedSegments.Single().Record
                .Should().Be(new EvidenceReference(EvidenceSource.Span, parentId));
        }
    }

    [WindowsFact]
    public async Task Foreign_and_cancelled_requests_fail_before_opening_the_readset()
    {
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var reads = 0;
        var reader = new WindowsSegmentedEvidenceReader((_, _) =>
        {
            reads++;
            throw new InvalidOperationException("This test must not open a readset.");
        });
        using var inspection = Root();
        var foreign = () => reader.ReadAsync(new(), null, HostRequest.Create(RequestOrigin.LocalUi), new Clock().Now, Token);
        foreign.Should().Throw<InvalidOperationException>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var cancelled = async () => await reader.ReadAsync(new(), null, inspection.Request, new Clock().Now, cancellation.Token);
        await cancelled.Should().ThrowAsync<OperationCanceledException>();
        reads.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_history_in_any_child_refuses_the_entire_read_even_when_filters_exclude_it(bool corruptLegacy)
    {
        using var first = new OwnedStorageFixture();
        using var second = new OwnedStorageFixture();
        using var listener = WindowsDailyEvidenceReaderTests.Listen();
        var legacy = new WindowsSqliteEvidenceSink(first, timeProvider: new Clock());
        var active = new WindowsSqliteEvidenceSink(second, timeProvider: new Clock());
        Seed(legacy, 1);
        var expected = Seed(active, 1)[0];
        var fixture = corruptLegacy ? first : second;
        var path = Path.Combine(fixture.LocalRoot, WindowsSqliteEvidenceSink.PartitionName, "evidence.db");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false,
        }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=PERSIST; UPDATE application_log_events SET event_name='forged';";
            command.ExecuteNonQuery();
        }
        var bytes = File.ReadAllBytes(path);
        var reader = Reader(new("store", 1, [new("legacy", 0, legacy), new("active", 0, active)]));
        using var inspection = Root();
        var read = () => reader.ReadAsync(new() { Source = EvidenceSource.Log, SessionId = expected.Host!.SessionId },
            null, inspection.Request, new Clock().Now, Token).AsTask();
        await read.Should().ThrowAsync<InvalidDataException>();
        File.ReadAllBytes(path).Should().Equal(bytes);
    }

    private static WindowsSegmentedEvidenceReader Reader(EvidenceSegmentReadSet set, QueryLogger? logger = null) => new((read, token) =>
    {
        token.ThrowIfCancellationRequested();
        return read(set);
    }, logger: logger);

    private static DiagnosticEnvelope[] Seed(WindowsSqliteEvidenceSink sink, int count)
    {
        using var producer = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var records = Enumerable.Range(0, count).Select(_ => Diagnostic(producer)).ToArray();
        foreach (var record in records) { sink.WriteDiagnostic(record); }
        return records;
    }

    private static DiagnosticEnvelope Diagnostic(HostActivity producer) => new(1, new(Guid.NewGuid()), new Clock().Now,
        1, null, "Information", "segmented.test", "Retained diagnostic",
        new Dictionary<string, EvidenceValue>(StringComparer.Ordinal), [],
        TraceSnapshot.Capture(producer.Activity), producer.Request, null);

    private static HostId<EvidenceIdentity> WriteAudit(WindowsSqliteEvidenceSink sink)
    {
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
            "fixture.segmented", SecurityAuditOutcome.Succeeded, SecurityAuditInitiator.LocalUser, "fixture");
        using var host = HostActivity.BeginAudit(HostRequest.Create(RequestOrigin.LocalUi), audit);
        var diagnostic = Diagnostic(host) with { AuditCorrelationId = audit.CorrelationId, ApprovalId = audit.ApprovalId };
        sink.WriteAudit(new(diagnostic, audit));
        return diagnostic.EvidenceId;
    }

    private static HostActivity Root() => HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
        HostActivityLayer.Desktop, HostOperation.Evidence);

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 10, 7, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
