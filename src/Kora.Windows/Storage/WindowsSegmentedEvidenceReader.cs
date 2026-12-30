using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceReader : IEvidenceReader
{
    private enum ReadPhase { Admission, Validation, ValidationAfterEarlierRetry, Snapshot, Execute, Advance, Project }
    private enum IntegrityRetryState { NotEligible, Unused, ThisSegment, EarlierSegment }
    internal enum Measurement { ScanStarted, MergeStarted, RelatedLookup }

    private readonly Func<Func<EvidenceSegmentReadSet, EvidenceReadBatch>, CancellationToken, EvidenceReadBatch> readSegments;
    private readonly TimeProvider queryClock;
    private readonly ILogger<WindowsSegmentedEvidenceReader> logger;
    private readonly Action<Measurement>? measure;

    public WindowsSegmentedEvidenceReader(WindowsSegmentedEvidenceSink sink)
        : this(sink, NullLogger<WindowsSegmentedEvidenceReader>.Instance) { }

    public WindowsSegmentedEvidenceReader(WindowsSegmentedEvidenceSink sink, ILogger<WindowsSegmentedEvidenceReader> logger)
        : this((read, token) => sink.ReadSegments(read, token), logger: logger)
    {
    }

    internal WindowsSegmentedEvidenceReader(
        Func<Func<EvidenceSegmentReadSet, EvidenceReadBatch>, CancellationToken, EvidenceReadBatch> readSegments,
        TimeProvider? queryClock = null, ILogger<WindowsSegmentedEvidenceReader>? logger = null,
        Action<Measurement>? measure = null)
    {
        this.readSegments = readSegments;
        this.queryClock = queryClock ?? TimeProvider.System;
        this.logger = logger ?? NullLogger<WindowsSegmentedEvidenceReader>.Instance;
        this.measure = measure;
    }

    public ValueTask<EvidenceReadBatch> ReadAsync(EvidenceQuery query, EvidenceReadCheckpoint? checkpoint,
        HostRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = HostActivity.RequireCurrent();
        if (current.Activity!.IsStopped || current.Request != request || !EvidenceReadAdmission.IsAllowed(request, query))
        {
            throw new InvalidOperationException("Evidence reads require the admitted live original user request; voice diagnostics require exact-session logs.");
        }
        return new(Task.Run(() =>
        {
            var phase = ReadPhase.Admission;
            // An operation's supporting diagnostics include spans and links, not only Log rows.
            var operationDiagnostics = query is { Source: EvidenceSource.All, SessionId: not null,
                TraceId: not null, SpanId: not null, Record: null };
            // One allowance shared by all segments, never a continuation or export comparison.
            var retry = checkpoint is null && (query.Source == EvidenceSource.Log || operationDiagnostics)
                ? new RestrictedSqliteDatabase.ReadIntegrityRetry() : null;
            try
            {
                return readSegments(set => Read(set, query, checkpoint, request, now, ref phase, retry,
                    cancellationToken), cancellationToken);
            }
            catch (Exception exception) when (cancellationToken.IsCancellationRequested
                && exception is SqliteException or InvalidDataException or StorageLeaseTimeoutException
                    or EvidenceValidationInterruptedException)
            {
                throw new OperationCanceledException("The evidence read was cancelled during admission or query.",
                    exception, cancellationToken);
            }
            catch (SqliteException exception)
            {
                ReadFailed(logger, phase, exception.SqliteErrorCode, exception.SqliteExtendedErrorCode);
                throw;
            }
            catch (EvidenceValidationInterruptedException)
            {
                ValidationInterrupted(logger, query.Source, retry switch
                {
                    null => IntegrityRetryState.NotEligible,
                    { Used: false } => IntegrityRetryState.Unused,
                    _ when phase == ReadPhase.ValidationAfterEarlierRetry => IntegrityRetryState.EarlierSegment,
                    _ => IntegrityRetryState.ThisSegment,
                });
                throw;
            }
            finally
            {
                // Logging can enqueue evidence writes. Keep it outside the store gate and segment leases.
                if (retry is { Used: true }) { ValidationRetried(logger); }
            }
        }, cancellationToken));
    }

    private EvidenceReadBatch Read(EvidenceSegmentReadSet set, EvidenceQuery query,
        EvidenceReadCheckpoint? checkpoint, HostRequest request, DateTimeOffset now, ref ReadPhase phase,
        RestrictedSqliteDatabase.ReadIntegrityRetry? retry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var prior = checkpoint?.Snapshot.Segmented;
        if (checkpoint is not null && (prior is null
            || prior.Version != SegmentedEvidenceSnapshot.CurrentVersion
            || !string.Equals(prior.StoreIdentity, set.StoreIdentity, StringComparison.Ordinal)
            || prior.InventoryGeneration > set.InventoryGeneration
            || prior.Segments.Count is 0 or > WindowsSegmentedEvidenceSink.MaximumSegments
            || prior.Segments.Select(segment => segment.Id).Distinct(StringComparer.Ordinal).Count() != prior.Segments.Count))
        {
            throw new InvalidDataException("The segmented evidence snapshot does not identify this retained store.");
        }
        var views = prior is null ? set.Segments : prior.Segments.Select(segment =>
            set.Segments.SingleOrDefault(view => string.Equals(view.Id, segment.Id, StringComparison.Ordinal)
                && view.AuditBase == segment.AuditBase)
            ?? throw new InvalidDataException("An evidence snapshot segment is no longer retained.")).ToArray();
        if (views.Count == 0 || views.Count > WindowsSegmentedEvidenceSink.MaximumSegments
            || views.Select(view => view.Id).Distinct(StringComparer.Ordinal).Count() != views.Count)
        {
            throw new InvalidDataException("The evidence segment inventory is empty or ambiguous.");
        }
        var readers = new SegmentReader[views.Count];
        try
        {
            var phases = new ReadPhase[views.Count];
            var failedIndex = 0;
            try
            {
                EvidenceSegmentReadSet.CheckSegments(views.Count, index =>
                {
                    var view = views[index];
                    var ceiling = prior?.Segments[index].Ceiling;
                    if (view.AuditBase < 0 || ceiling?.Segmented is not null)
                    {
                        throw new InvalidDataException("The evidence segment offset or ceiling is invalid.");
                    }
                    readers[index] = new(view, ceiling, query, checkpoint?.After, request, ref phases[index],
                        retry is null ? null : new(retry), EvidenceSegmentReadSet.ParallelChecks(views.Count), token);
                }, out failedIndex, token);
            }
            catch
            {
                phase = phases[failedIndex];
                throw;
            }
            var snapshot = checkpoint?.Snapshot ?? new EvidenceSnapshot(0, 0, 0, 0,
                Segmented: new(SegmentedEvidenceSnapshot.CurrentVersion, set.StoreIdentity, set.InventoryGeneration,
                    readers.Select(reader => new EvidenceSegmentSnapshot(reader.View.Id, reader.View.AuditBase,
                        reader.Ceiling)).ToArray()));
            var comparer = query.Order == EvidenceOrder.NewestFirst
                ? Comparer<EvidencePosition>.Create((left, right) => EvidencePositionComparer.Instance.Compare(right, left))
                : (IComparer<EvidencePosition>)EvidencePositionComparer.Instance;
            var queue = new PriorityQueue<SegmentReader, EvidencePosition>(comparer);
            measure?.Invoke(Measurement.ScanStarted);
            // Validation of a later segment must not spend an earlier segment's scan budget.
            // Arm every connection before the first SELECT; never renew during the merge.
            foreach (var reader in readers)
            {
                RestrictedSqliteDatabase.ResetProgressBudget(reader.Connection, queryClock, token);
            }
            foreach (var reader in readers)
            {
                phase = ReadPhase.Execute;
                reader.Execute(token);
                phase = ReadPhase.Advance;
                if (reader.MoveNext(token)) { queue.Enqueue(reader, reader.Position!); }
            }
            measure?.Invoke(Measurement.MergeStarted);
            var candidates = new List<EvidenceCandidate>();
            var scannedThrough = checkpoint?.After;
            var scanned = 0;
            EvidenceSegment Resolve(string trace, string span) =>
                ResolveSegment(readers, trace, span, query.SessionId, query.ApplicationOnly, now, token);
            while (queue.TryDequeue(out var reader, out var position))
            {
                token.ThrowIfCancellationRequested();
                if (scanned == WindowsSqliteEvidenceReader.MaximumScannedRows)
                {
                    return new(snapshot, candidates, scannedThrough, HasMore: true, ScanLimitReached: true);
                }
                scanned++;
                phase = ReadPhase.Project;
                scannedThrough = position;
                var record = WindowsSqliteEvidenceReader.ProjectMatchingLevel(reader.Connection, reader.Rows, position,
                    query, reader.Ceiling, now, Resolve, reader.View.AuditBase);
                if (record is not null && WindowsSqliteEvidenceReader.Matches(record, query))
                {
                    candidates.Add(new(position, record));
                    if (candidates.Count == query.Limit + 1)
                    {
                        return new(snapshot, candidates, scannedThrough, HasMore: true, ScanLimitReached: false);
                    }
                }
                phase = ReadPhase.Advance;
                if (reader.MoveNext(token)) { queue.Enqueue(reader, reader.Position!); }
            }
            token.ThrowIfCancellationRequested();
            return new(snapshot, candidates, scannedThrough, HasMore: false, ScanLimitReached: false);
        }
        finally
        {
            foreach (var reader in readers) { reader?.Dispose(); }
        }
    }

    private EvidenceSegment ResolveSegment(IReadOnlyList<SegmentReader> readers, string trace, string span,
        HostId<SessionIdentity>? session, bool applicationOnly, DateTimeOffset now, CancellationToken token)
    {
        EvidencePosition? first = null;
        EvidenceSegment? found = null;
        foreach (var reader in readers)
        {
            token.ThrowIfCancellationRequested();
            using var command = reader.Connection.CreateCommand();
            command.CommandText = """
                SELECT evidence_id,due_utc,committed_utc FROM activity_spans
                WHERE trace_id=$trace AND span_id=$span AND rowid<=$ceiling
                    AND ($session IS NULL OR session_id=$session)
                    AND ($application=0 OR session_id IS NULL)
                ORDER BY committed_utc,evidence_id LIMIT 1;
                """;
            command.Parameters.AddWithValue("$trace", trace);
            command.Parameters.AddWithValue("$span", span);
            command.Parameters.AddWithValue("$ceiling", reader.Ceiling.Span);
            command.Parameters.AddWithValue("$session", session is { } identity ? identity.Value.ToString("D") : DBNull.Value);
            command.Parameters.AddWithValue("$application", applicationOnly ? 1 : 0);
            measure?.Invoke(Measurement.RelatedLookup);
            using var rows = command.ExecuteReader();
            if (!rows.Read()) { continue; }
            var position = new EvidencePosition(rows.GetInt64(2), EvidenceSource.Span, rows.GetString(0), -1);
            if (first is not null && EvidencePositionComparer.Instance.Compare(first, position) <= 0) { continue; }
            first = position;
            found = new(trace, span,
                rows.GetInt64(1) <= now.UtcTicks ? EvidenceSegmentStatus.ExpiredButPresent : EvidenceSegmentStatus.Present,
                new(EvidenceSource.Span, new(Guid.ParseExact(position.Id, "D"))));
        }
        return found ?? new(trace, span, EvidenceSegmentStatus.MissingOrRemoved, null);
    }

    private sealed class SegmentReader : IDisposable
    {
        private readonly FileStream lease;
        private readonly SqliteCommand command;
        internal EvidenceSegmentReadView View { get; }
        internal SqliteConnection Connection { get; }
        internal EvidenceSnapshot Ceiling { get; }
        private SqliteDataReader? rows;
        internal SqliteDataReader Rows => rows ?? throw new InvalidOperationException("The segment scan has not started.");
        internal EvidencePosition? Position { get; private set; }

        internal SegmentReader(EvidenceSegmentReadView view, EvidenceSnapshot? ceiling, EvidenceQuery query,
            EvidencePosition? after, HostRequest request, ref ReadPhase phase,
            RestrictedSqliteDatabase.ReadIntegrityRetry.Attempt? retry, bool parallelSegments, CancellationToken token)
        {
            phase = ReadPhase.Admission;
            View = view;
            lease = view.Sink.AcquireReadLease(token);
            try
            {
                phase = ReadPhase.Validation;
                try { Connection = view.Sink.OpenReadOnly(initialAdmission: false, token, retry, view.VerifiedSeal, parallelizeRows: !parallelSegments); }
                catch (IOException exception) when (exception.InnerException is SqliteException sqlite
                    && sqlite.SqliteErrorCode == SQLitePCL.raw.SQLITE_INTERRUPT)
                {
                    token.ThrowIfCancellationRequested();
                    if (retry is { UsedByAnother: true }) { phase = ReadPhase.ValidationAfterEarlierRetry; }
                    throw new EvidenceValidationInterruptedException(exception);
                }
                try
                {
                    phase = ReadPhase.Snapshot;
                    Ceiling = ceiling ?? WindowsSqliteEvidenceReader.Snapshot(Connection);
                    if (ceiling is not null) { WindowsSqliteEvidenceReader.ValidateSnapshot(Connection, ceiling); }
                    command = WindowsSqliteEvidenceReader.CreateReadCommand(Connection, query, after, request, Ceiling);
                }
                catch
                {
                    Connection.Dispose();
                    throw;
                }
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }

        internal void Execute(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            rows = command.ExecuteReader();
        }

        internal bool MoveNext(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Rows.Read()) { Position = null; return false; }
            Position = WindowsSqliteEvidenceReader.Position(Rows);
            return true;
        }

        public void Dispose()
        {
            rows?.Dispose();
            command.Dispose();
            Connection.Dispose();
            lease.Dispose();
        }
    }
}
