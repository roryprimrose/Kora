using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using Kora.Core.Dependencies;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteEvidenceSink : IBatchedEvidenceSink
{
    internal const string PartitionName = "EvidenceStorageV1";
    internal const int MaximumEnvelopeBytes = 65536;
    internal const int MaximumCachedEnvelopeEntries = 65536;
    internal const int MaximumCachedEncodedPayloadBytes = 64 * 1024 * 1024;
    internal static readonly TimeSpan InitialIntegrityTimeout = TimeSpan.FromSeconds(30);
    private const int ApplicationId = 1263489586;
    private const string BootstrapProperty = "kora.bootstrap";
    private const string ContextGapProperty = "kora.evidence.gap";
    private const string CorrelationColumns = """
        request_id TEXT CHECK(length(request_id)=36), session_id TEXT CHECK(length(session_id)=36),
        task_id TEXT CHECK(length(task_id)=36), origin INTEGER CHECK(origin BETWEEN 0 AND 2),
        invocation_id TEXT CHECK(length(invocation_id)=36),
        trace_id TEXT CHECK(length(trace_id)=32), span_id TEXT CHECK(length(span_id)=16),
        parent_span_id TEXT CHECK(length(parent_span_id)=16), trace_flags INTEGER CHECK(trace_flags BETWEEN 0 AND 1),
        activity_source TEXT CHECK(length(activity_source)<=128),
        activity_version TEXT CHECK(length(activity_version)<=128), activity_name TEXT CHECK(length(activity_name)<=128),
        activity_kind INTEGER CHECK(activity_kind BETWEEN 0 AND 4),
        audit_correlation_id TEXT CHECK(length(audit_correlation_id)=36), approval_id TEXT CHECK(length(approval_id)=36)
        """;
    private const string PayloadColumns = """
        committed_utc INTEGER NOT NULL,
        due_utc INTEGER NOT NULL CHECK(due_utc>committed_utc),
        envelope TEXT NOT NULL CHECK(length(CAST(envelope AS BLOB)) BETWEEN 1 AND 65536)
        """;
    private static readonly string[] Schema = BuildSchema();
    private static readonly JsonSerializerOptions Serialization = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
    };
    private static readonly string[] RequiredDiagnosticFields =
    [
        "SchemaVersion", "EvidenceId", "ObservedUtc", "EventId", "EventName", "Level", "Category",
        "MessageTemplate", "Properties", "Scopes", "Trace", "Host", "ExceptionType",
        "AuditCorrelationId", "ApprovalId",
    ];
    private static readonly JsonSerializerOptions DiagnosticReadFormat = new(Serialization)
    {
        AllowDuplicateProperties = false,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { RequireDiagnosticFields } },
    };
    private readonly RestrictedSqliteDatabase database;
    private readonly EvidenceRetentionPolicy retentionPolicy;
    private readonly DiagnosticRetentionPolicy? diagnosticPolicy;
    private readonly AuditRetentionPolicy? auditPolicy;
    private readonly TimeProvider timeProvider;
    private readonly ISqliteTransactionCheckpoint? checkpoint;
    private readonly int? maximumPages;
    private readonly TimeProvider? integrityTimeProvider;
    private EnvelopeValidationCache validationCache = new();
    private byte[]? validatedDatabaseDigest;
    private string? validatedReadSeal;
    private long persistedReadOnlyValidationCount;

    internal long PersistedEnvelopeDecodeCount => validationCache.DecodeCount;
    internal int PersistedEnvelopeCacheEntryCount => validationCache.EntryCount;
    internal int PersistedEnvelopeCacheEncodedBytes => validationCache.EncodedPayloadBytes;
    internal long PersistedReadOnlyValidationCount => Interlocked.Read(ref persistedReadOnlyValidationCount);
    internal long PinnedRowValidationCount { get; private set; }

    public WindowsSqliteEvidenceSink(IApplicationDataPaths paths,
        EvidenceRetentionPolicy? retentionPolicy = null, TimeProvider? timeProvider = null,
        DiagnosticRetentionPolicy? diagnosticPolicy = null, AuditRetentionPolicy? auditPolicy = null)
        : this(paths, retentionPolicy, timeProvider, checkpoint: null, diagnosticPolicy, auditPolicy)
    {
    }

    internal WindowsSqliteEvidenceSink(IApplicationDataPaths paths,
        EvidenceRetentionPolicy? retentionPolicy, TimeProvider? timeProvider, ISqliteTransactionCheckpoint? checkpoint,
        DiagnosticRetentionPolicy? diagnosticPolicy = null, AuditRetentionPolicy? auditPolicy = null)
        : this(paths, PartitionName, retentionPolicy, timeProvider, checkpoint, diagnosticPolicy, auditPolicy, null)
    {
    }

    internal WindowsSqliteEvidenceSink(IApplicationDataPaths paths, string partition,
        EvidenceRetentionPolicy? retentionPolicy, TimeProvider? timeProvider, ISqliteTransactionCheckpoint? checkpoint,
        DiagnosticRetentionPolicy? diagnosticPolicy, AuditRetentionPolicy? auditPolicy, int? maximumPages,
        TimeProvider? integrityTimeProvider = null)
    {
        database = new RestrictedSqliteDatabase(paths, partition, "evidence.db", ApplicationId, Schema,
            new(1, 2, Schema, (connection, _, token) =>
            {
                token.ThrowIfCancellationRequested();
                ValidateDatabase(connection, legacy: true, cancellationToken: token, validationTime: timeProvider);
            }));
        this.retentionPolicy = retentionPolicy ?? new EvidenceRetentionPolicy();
        this.diagnosticPolicy = diagnosticPolicy;
        this.auditPolicy = auditPolicy;
        this.timeProvider = timeProvider ?? TimeProvider.System;
        this.checkpoint = checkpoint;
        this.maximumPages = maximumPages;
        this.integrityTimeProvider = integrityTimeProvider;
    }

    public string Name => "windows-sqlite";

    // Startup admission intentionally performs no activity/log emission and requires no encryption key.
    public void Initialize() => _ = InitializeSegment();

    // One fully validated writer open also supplies the active segment's audit count.
    internal long InitializeSegment()
    {
        using var lease = database.AcquireLease(out var created);
        using var connection = OpenDatabase(created, InitialIntegrityTimeout);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM security_audit_events;";
        return (long)command.ExecuteScalar()!;
    }

    public void WriteDiagnostic(DiagnosticEnvelope envelope) => PrepareDiagnostic(envelope)();

    public Action PrepareDiagnostic(DiagnosticEnvelope envelope) => PrepareDiagnosticWrite(envelope).Write;

    public IPreparedEvidenceWrite PrepareDiagnosticWrite(DiagnosticEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateDiagnostic(envelope);
        if (envelope.Host is { } host)
        {
            ValidateLiveContext(host, envelope.Trace, envelope.AuditCorrelationId, envelope.ApprovalId);
        }
        var values = DiagnosticProjection(envelope);
        var payload = Serialize(envelope);
        return new PreparedWrite(this, envelope.EvidenceId, "application_log_events", values, payload, null);
    }

    public void WriteAudit(AuditEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var timeAudit = PresenceSwitchTiming.IsRendererAudit(envelope.Audit);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditAdmissionStarted); }
        AdmitAudit(envelope);
        var values = AuditProjection(envelope);
        var payload = Serialize(envelope);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditAdmissionReturned); }
        CommitEvidence(() => Write("security_audit_events", values, payload, audit: true, timeAudit));
    }

    internal static void AdmitAudit(AuditEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateAudit(envelope);
        ValidateLiveContext(envelope.Diagnostic.Host!, envelope.Diagnostic.Trace,
            envelope.Audit.CorrelationId, envelope.Audit.ApprovalId);
    }

    public void WriteActivity(CompletedActivityEnvelope envelope) => PrepareActivity(envelope)();

    public Action PrepareActivity(CompletedActivityEnvelope envelope) => PrepareActivityWrite(envelope).Write;

    public IPreparedEvidenceWrite PrepareActivityWrite(CompletedActivityEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateActivity(envelope);
        var values = ActivityProjection(envelope);
        var payload = Serialize(envelope);
        var snapshot = envelope with { Links = envelope.Links.ToArray() };
        return new PreparedWrite(this, envelope.EvidenceId, "activity_spans", values, payload, snapshot);
    }

    private static void CommitEvidence(Action commit)
    {
        try
        {
            commit();
        }
        catch (Exception exception) when (exception is InvalidDataException or SqliteException)
        {
            throw new IOException("The private evidence database could not durably commit the admitted envelope.", exception);
        }
    }

    private void Write(string table, Dictionary<string, object> values, string payload, bool audit, bool timeAudit = false) =>
        CommitTransaction((connection, transaction, committed) =>
        {
            var due = audit ? AuditDue(committed) : DiagnosticDue(committed);
            Insert(connection, transaction, table, values, payload, committed.UtcTicks, due.UtcTicks);
        }, timeAudit);

    private void CommitTransaction(Action<SqliteConnection, SqliteTransaction, DateTimeOffset> insert, bool timeAudit = false)
    {
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditLeaseStarted); }
        using var lease = database.AcquireLease(out var created);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditLeaseReturned); }
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditOpenStarted); }
        using var connection = OpenDatabase(created, timeAudit: timeAudit);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditOpenReturned); }
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditBeginTransactionStarted); }
        using var transaction = connection.BeginTransaction();
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditBeginTransactionReturned); }
        checkpoint?.BeforeWrite(connection, transaction);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditInsertStarted); }
        insert(connection, transaction, timeProvider.GetUtcNow());
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditInsertReturned); }
        checkpoint?.BeforeCommit(connection, transaction);
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditFileCheckStarted); }
        database.VerifyFiles();
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditFileCheckReturned); }
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditCommitStarted); }
        transaction.Commit();
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditCommitReturned); }
        TrustCommittedDatabase(timeAudit);
    }

    private static void Insert(SqliteConnection connection, SqliteTransaction transaction, string table,
        Dictionary<string, object> values, string payload, long committed, long due)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        // All identifiers originate in private schema/projection definitions, never in envelope text.
        command.CommandText = $"INSERT INTO {table}({string.Join(',', values.Keys)},committed_utc,due_utc,envelope) "
            + $"VALUES({string.Join(',', values.Keys.Select(key => "$" + key))},$committed,$due,$envelope);";
        foreach (var pair in values)
        {
            command.Parameters.AddWithValue("$" + pair.Key, pair.Value);
        }
        command.Parameters.AddWithValue("$committed", committed);
        command.Parameters.AddWithValue("$due", due);
        command.Parameters.AddWithValue("$envelope", payload);
        command.ExecuteNonQuery();
    }

    private SqliteConnection OpenDatabase(bool created, TimeSpan? integrityTimeout = null, bool timeAudit = false,
        CancellationToken cancellationToken = default)
    {
        var connection = timeAudit ? database.OpenForRendererAudit(created, integrityTimeout)
            : database.OpenDeferringIntegrity(created, cancellationToken);
        try
        {
            if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditDigestBeforeStarted); }
            var observedDigest = database.ComputeDatabaseDigest(cancellationToken);
            if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditDigestBeforeReturned); }
            if (validatedDatabaseDigest is null
                || !CryptographicOperations.FixedTimeEquals(validatedDatabaseDigest, observedDigest))
            {
                // Only identical, fully checked bytes may reuse integrity and envelope validation.
                if (!timeAudit) { RestrictedSqliteDatabase.ValidateDeferredIntegrity(connection, cancellationToken, integrityTimeout); }
                if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditHistoryStarted); }
                ValidateDatabase(connection, cache: validationCache, validationTime: timeProvider,
                    cancellationToken: cancellationToken);
                var validatedDigest = database.ComputeDatabaseDigest(cancellationToken);
                if (!CryptographicOperations.FixedTimeEquals(observedDigest, validatedDigest))
                {
                    throw new InvalidDataException("The evidence database changed while its persisted envelopes were being validated.");
                }
                validatedDatabaseDigest = validatedDigest;
                if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditHistoryReturned); }
            }
            RestrictedSqliteDatabase.ResetProgressBudget(connection, cancellationToken);
            if (maximumPages is { } limit)
            {
                using var capacity = connection.CreateCommand();
                capacity.CommandText = "PRAGMA page_size;";
                if ((long)capacity.ExecuteScalar()! != 4096)
                {
                    throw new InvalidDataException("The bounded evidence segment has an unrecognized page size.");
                }
                capacity.CommandText = $"PRAGMA max_page_count={limit};";
                if ((long)capacity.ExecuteScalar()! != limit)
                {
                    throw new InvalidDataException("The bounded evidence segment exceeds its admitted page capacity.");
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private void TrustCommittedDatabase(bool timeAudit = false)
    {
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditDigestAfterStarted); }
        validatedDatabaseDigest = database.ComputeDatabaseDigest();
        if (timeAudit) { PresenceSwitchTiming.Mark(PresenceSwitchPhase.SqliteAuditDigestAfterReturned); }
    }

    internal FileStream AcquireReadLease(CancellationToken cancellationToken) => database.AcquireReadLease(cancellationToken);

    internal SqliteConnection OpenReadOnly(CancellationToken cancellationToken) =>
        OpenReadOnly(initialAdmission: false, cancellationToken);

    internal SqliteConnection OpenReadOnly(bool initialAdmission, CancellationToken cancellationToken,
        RestrictedSqliteDatabase.ReadIntegrityRetry.Attempt? retry = null, string? verifiedSeal = null,
        bool parallelizeRows = true)
    {
        var integrityTimeout = initialAdmission ? InitialIntegrityTimeout : RestrictedSqliteDatabase.DefaultProgressTimeout;
        var connection = database.OpenReadOnly(integrityTimeout, integrityTimeProvider, cancellationToken, retry);
        // ReadSegments verifies the pinned database and journal under the gate on every read.
        // A persisted inventory digest alone is never evidence that this process validated the rows.
        if (verifiedSeal is null || !HasReadProof(verifiedSeal))
        {
            ValidateDatabase(connection, cancellationToken: cancellationToken, validationTime: timeProvider,
                pinnedRead: verifiedSeal is not null && parallelizeRows);
            if (verifiedSeal is not null) { PinnedRowValidationCount++; }
            validatedReadSeal = verifiedSeal;
        }
        Interlocked.Increment(ref persistedReadOnlyValidationCount);
        RestrictedSqliteDatabase.ResetProgressBudget(connection, cancellationToken);
        return connection;
    }

    private DateTimeOffset DiagnosticDue(DateTimeOffset committed) =>
        diagnosticPolicy is null ? retentionPolicy.DiagnosticDue(committed) : diagnosticPolicy.Due(committed);

    private DateTimeOffset AuditDue(DateTimeOffset committed) =>
        auditPolicy is null ? retentionPolicy.AuditDue(committed) : auditPolicy.Due(committed);

    private static SqliteConnection ValidateDatabase(SqliteConnection connection, bool legacy = false,
        EnvelopeValidationCache? cache = null, TimeProvider? validationTime = null,
        bool pinnedRead = false, CancellationToken cancellationToken = default)
    {
        try
        {
            if (pinnedRead)
            {
                ValidatePinnedRows(connection, validationTime, cancellationToken);
            }
            else
            {
                ValidateRows(connection, "application_log_events", cache, legacy, validationTime, cancellationToken);
                ValidateRows(connection, "security_audit_events", cache, false, validationTime, cancellationToken);
                ValidateRows(connection, "activity_spans", cache, legacy, validationTime, cancellationToken);
            }
            cancellationToken.ThrowIfCancellationRequested();
            RestrictedSqliteDatabase.ResetProgressBudget(connection, validationTime, cancellationToken);
            ValidateAuditSequence(connection);
            RestrictedSqliteDatabase.ResetProgressBudget(connection, validationTime, cancellationToken);
            using var foreignKeys = connection.CreateCommand();
            foreignKeys.CommandText = "PRAGMA foreign_key_check;";
            using var violations = foreignKeys.ExecuteReader();
            if (violations.Read())
            {
                throw new InvalidDataException("The evidence store contains orphan activity links.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            RestrictedSqliteDatabase.ResetProgressBudget(connection, cancellationToken);
            return connection;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == SQLitePCL.raw.SQLITE_INTERRUPT)
        {
            connection.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException("Persisted evidence validation was interrupted before completion. Evidence remains unavailable; no corruption or successful validation is inferred.", exception);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or SqliteException)
        {
            connection.Dispose();
            throw new InvalidDataException("Persisted evidence is malformed or inconsistent.", exception);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void ValidateRows(SqliteConnection connection, string table, EnvelopeValidationCache? cache,
        bool legacy, TimeProvider? validationTime, CancellationToken cancellationToken, string range = "")
    {
        cancellationToken.ThrowIfCancellationRequested();
        RestrictedSqliteDatabase.ResetProgressBudget(connection, validationTime, cancellationToken);
        var activities = string.Equals(table, "activity_spans", StringComparison.Ordinal);
        using var command = connection.CreateCommand();
        command.CommandText = activities
            ? $"SELECT * FROM activity_spans {range} ORDER BY evidence_id;"
            : $"SELECT * FROM {table} {range};";
        using var linkCommand = connection.CreateCommand();
        linkCommand.CommandText = $"SELECT * FROM activity_links {range} ORDER BY evidence_id,ordinal;";
        using var links = activities ? linkCommand.ExecuteReader() : null;
        var hasLink = links is not null && ReadValidationRow(links, connection, validationTime, cancellationToken);
        RestrictedSqliteDatabase.ResetProgressBudget(connection, validationTime, cancellationToken);
        using var rows = command.ExecuteReader();
        // Only the uncached scan consumes a projection completely before advancing to the next row.
        var scratch = cache is null ? new Dictionary<string, object>(StringComparer.Ordinal) : null;
        var payloadColumn = rows.GetOrdinal("envelope");
        while (ReadValidationRow(rows, connection, validationTime, cancellationToken))
        {
            var payload = rows.GetString(payloadColumn);
            if (Encoding.UTF8.GetByteCount(payload) > MaximumEnvelopeBytes)
            {
                throw new InvalidDataException("A persisted evidence envelope exceeds its bound.");
            }
            var validated = cache?.GetOrValidate(table, payload, Encoding.UTF8.GetBytes(payload))
                ?? DecodeProjection(table, payload, scratch);
            if (string.Equals(table, "security_audit_events", StringComparison.Ordinal))
            {
                if (rows.GetInt64(rows.GetOrdinal("audit_sequence")) <= 0)
                {
                    throw new InvalidDataException("The persisted audit order is invalid.");
                }
            }
            if (validated.Activity is { } activity)
            {
                if (links is null)
                {
                    throw new InvalidDataException("Activity links require an owning activity table.");
                }
                ValidateLinks(rows, activity, links, ref hasLink, connection, validationTime, cancellationToken);
            }

            ValidateProjectionColumns(rows, validated.Projection);
            var committed = ReadTimestamp(rows, "committed_utc");
            var due = ReadTimestamp(rows, "due_utc");
            var days = (due - committed).TotalDays;
            if (string.Equals(table, "security_audit_events", StringComparison.Ordinal)
                ? !AuditRetentionDays.IsValidDeadline(committed, due)
                : legacy ? days != EvidenceRetentionPolicy.DiagnosticDays
                    : !DiagnosticRetentionDays.IsValidDeadline(committed, due))
            {
                throw new InvalidDataException("The persisted effective retention due date is invalid.");
            }
        }
        if (hasLink)
        {
            throw new InvalidDataException("The evidence store contains orphan activity links.");
        }
    }

    private static void ValidateProjectionColumns(SqliteDataReader row, Dictionary<string, object> projection)
    {
        foreach (var pair in projection)
        {
            if (!Equals(row.GetValue(row.GetOrdinal(pair.Key)), pair.Value))
            {
                throw new InvalidDataException("Typed evidence correlation disagrees with its persisted envelope.");
            }
        }
    }

    private static bool ReadValidationRow(SqliteDataReader reader, SqliteConnection connection,
        TimeProvider? validationTime, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Bound each SQLite advance independently of total history and bounded managed envelope decoding.
        RestrictedSqliteDatabase.ResetProgressBudget(connection, validationTime, cancellationToken);
        return reader.Read();
    }

    private static ValidatedProjection DecodeProjection(string table, string payload, Dictionary<string, object>? scratch = null)
    {
        if (string.Equals(table, "application_log_events", StringComparison.Ordinal))
        {
            return new(DiagnosticProjection(DecodeDiagnostic(payload), scratch));
        }
        if (string.Equals(table, "security_audit_events", StringComparison.Ordinal))
        {
            return new(AuditProjection(DecodeAudit(payload), scratch));
        }
        var activity = DecodeActivity(payload);
        return new(ActivityProjection(activity, scratch), activity);
    }

    private sealed record ValidatedProjection(
        Dictionary<string, object> Projection, CompletedActivityEnvelope? Activity = null);

    private sealed class EnvelopeValidationCache
    {
        private readonly Dictionary<(string Table, string Digest), ValidatedProjection> entries = [];
        private int encodedPayloadBytes;

        public long DecodeCount { get; private set; }
        public int EntryCount => entries.Count;
        public int EncodedPayloadBytes => encodedPayloadBytes;

        public ValidatedProjection GetOrValidate(string table, string payload, byte[] bytes)
        {
            var key = (table, Convert.ToHexString(SHA256.HashData(bytes)));
            if (entries.TryGetValue(key, out var validated))
            {
                return validated;
            }

            validated = DecodeProjection(table, payload);
            DecodeCount++;
            // Cache parsing only: live admission, stored columns, dates and links are always checked anew.
            if (entries.Count < MaximumCachedEnvelopeEntries
                && bytes.Length <= MaximumCachedEncodedPayloadBytes - encodedPayloadBytes)
            {
                entries.Add(key, validated);
                encodedPayloadBytes += bytes.Length;
            }
            return validated;
        }
    }

    public static string EncodeDailyDiagnostic(DiagnosticEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ValidateDiagnostic(envelope);
        return Serialize(envelope);
    }

    public static DiagnosticEnvelope DecodeDiagnostic(string payload)
    {
        if (Encoding.UTF8.GetByteCount(payload) > MaximumEnvelopeBytes)
        {
            throw new InvalidDataException("The serialized diagnostic exceeds its byte bound.");
        }
        DiagnosticEnvelope envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<DiagnosticEnvelope>(payload, DiagnosticReadFormat)
                ?? throw new InvalidDataException("A persisted diagnostic envelope is missing.");
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or ArgumentException)
        {
            // Preserve the distinct duplicate/missing-field failures without parsing every valid record twice.
            ClassifyDiagnosticShapeFailure(payload);
            throw;
        }
        ValidateDiagnostic(envelope);
        return envelope;
    }

    private static void RequireDiagnosticFields(JsonTypeInfo type)
    {
        if (type.Type != typeof(DiagnosticEnvelope)) { return; }
        foreach (var property in type.Properties)
        {
            if (RequiredDiagnosticFields.Contains(property.Name, StringComparer.Ordinal)) { property.IsRequired = true; }
        }
    }

    private static void ClassifyDiagnosticShapeFailure(string payload)
    {
        using var document = JsonDocument.Parse(payload, new() { MaxDepth = Serialization.MaxDepth });
        RequireUnique(document.RootElement);
        foreach (var field in RequiredDiagnosticFields)
        {
            if (!document.RootElement.TryGetProperty(field, out _))
            {
                throw new InvalidDataException("A versioned diagnostic envelope field is missing.");
            }
        }
    }

    internal static void RequireUnique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) { throw new InvalidDataException("Duplicate evidence JSON fields are not admitted."); }
                RequireUnique(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) { RequireUnique(item); }
        }
    }

    internal static AuditEnvelope DecodeAudit(string payload)
    {
        var envelope = JsonSerializer.Deserialize<AuditEnvelope>(payload, Serialization)
            ?? throw new InvalidDataException("A persisted audit envelope is missing.");
        ValidateAudit(envelope);
        return envelope;
    }

    internal static CompletedActivityEnvelope DecodeActivity(string payload)
    {
        var envelope = JsonSerializer.Deserialize<CompletedActivityEnvelope>(payload, Serialization)
            ?? throw new InvalidDataException("A persisted activity envelope is missing.");
        ValidateActivity(envelope);
        return envelope;
    }

    private static void ValidateAuditSequence(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*),coalesce(max(audit_sequence),0),
                coalesce((SELECT seq FROM sqlite_sequence WHERE name='security_audit_events'),0)
            FROM security_audit_events;
            """;
        using var reader = command.ExecuteReader();
        if (!reader.Read() || reader.GetInt64(0) != reader.GetInt64(1) || reader.GetInt64(1) != reader.GetInt64(2))
        {
            throw new InvalidDataException("The persisted authoritative audit sequence is discontinuous.");
        }
    }

    private static void ValidateLinks(SqliteDataReader row, CompletedActivityEnvelope envelope,
        SqliteDataReader links, ref bool hasLink, SqliteConnection connection,
        TimeProvider? validationTime, CancellationToken cancellationToken)
    {
        var index = 0;
        while (hasLink && string.Equals(links.GetString(links.GetOrdinal("evidence_id")),
            envelope.EvidenceId.Value.ToString("D"), StringComparison.Ordinal))
        {
            ValidateOwnedLink(row, envelope, links, index);
            index++;
            hasLink = ReadValidationRow(links, connection, validationTime, cancellationToken);
        }
        if (index != envelope.Links.Count)
        {
            throw new InvalidDataException("A persisted activity link is missing.");
        }
    }

    private static void ValidateOwnedLink(SqliteDataReader row, CompletedActivityEnvelope envelope,
        SqliteDataReader links, int index)
    {
        if (index >= envelope.Links.Count || links.GetInt64(links.GetOrdinal("ordinal")) != index
            || links.GetInt64(links.GetOrdinal("committed_utc")) != row.GetInt64(row.GetOrdinal("committed_utc"))
            || links.GetInt64(links.GetOrdinal("due_utc")) != row.GetInt64(row.GetOrdinal("due_utc")))
        {
            throw new InvalidDataException("An activity link disagrees with its bounded envelope or retention date.");
        }
        var payload = links.GetString(links.GetOrdinal("envelope"));
        using (var document = JsonDocument.Parse(payload, new() { MaxDepth = 16 })) { RequireUnique(document.RootElement); }
        if (Encoding.UTF8.GetByteCount(payload) > MaximumEnvelopeBytes
            || JsonSerializer.Deserialize<ActivityLinkEnvelope>(payload, Serialization) != envelope.Links[index])
        {
            throw new InvalidDataException("A persisted activity link envelope is malformed or inconsistent.");
        }
        ValidateProjectionColumns(links, LinkProjection(envelope, envelope.Links[index], index));
    }

    private static DateTimeOffset ReadTimestamp(SqliteDataReader row, string name)
    {
        var ticks = row.GetInt64(row.GetOrdinal(name));
        if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            throw new InvalidDataException("A persisted evidence timestamp is invalid.");
        }
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    private static Dictionary<string, object> DiagnosticProjection(DiagnosticEnvelope envelope, Dictionary<string, object>? scratch = null)
    {
        var values = CorrelationProjection(envelope.EvidenceId, envelope.Host, envelope.Trace,
            envelope.AuditCorrelationId, envelope.ApprovalId, scratch);
        values.Add("schema_version", (long)envelope.SchemaVersion);
        values.Add("observed_utc", envelope.ObservedUtc.UtcTicks);
        values.Add("event_id", (long)envelope.EventId);
        values.Add("event_name", Text(envelope.EventName));
        values.Add("level", envelope.Level);
        values.Add("category", envelope.Category);
        values.Add("message_template", envelope.MessageTemplate);
        values.Add("exception_type", Text(envelope.ExceptionType));
        return values;
    }

    private static Dictionary<string, object> AuditProjection(AuditEnvelope envelope, Dictionary<string, object>? scratch = null)
    {
        var values = DiagnosticProjection(envelope.Diagnostic, scratch);
        values.Add("audit_category", (long)envelope.Audit.Category);
        values.Add("action_id", envelope.Audit.ActionId);
        values.Add("audit_outcome", (long)envelope.Audit.Outcome);
        values.Add("initiator", (long)envelope.Audit.Initiator);
        values.Add("target_id", envelope.Audit.TargetId);
        values.Add("reason_code", Text(envelope.Audit.ReasonCode));
        return values;
    }

    private static Dictionary<string, object> ActivityProjection(CompletedActivityEnvelope envelope, Dictionary<string, object>? scratch = null)
    {
        var values = CorrelationProjection(envelope.EvidenceId, envelope.Host, envelope.Trace,
            envelope.AuditCorrelationId, envelope.ApprovalId, scratch);
        values.Add("started_utc", envelope.StartedUtc.UtcTicks);
        values.Add("ended_utc", envelope.EndedUtc.UtcTicks);
        values.Add("outcome", (long)envelope.Outcome);
        return values;
    }

    private static Dictionary<string, object> LinkProjection(CompletedActivityEnvelope owner,
        ActivityLinkEnvelope link, int ordinal) => new(StringComparer.Ordinal)
    {
        ["evidence_id"] = owner.EvidenceId.Value.ToString("D"),
        ["ordinal"] = (long)ordinal,
        ["request_id"] = owner.Host.RequestId.Value.ToString("D"),
        ["session_id"] = owner.Host.SessionId.Value.ToString("D"),
        ["task_id"] = owner.Host.TaskId.Value.ToString("D"),
        ["origin"] = (long)owner.Host.Origin,
        ["invocation_id"] = Identifier(owner.Host.InvocationId?.Value),
        ["audit_correlation_id"] = Identifier(owner.AuditCorrelationId),
        ["approval_id"] = Identifier(owner.ApprovalId),
        ["source_trace_id"] = owner.Trace.TraceId,
        ["source_span_id"] = owner.Trace.SpanId,
        ["trace_id"] = link.TraceId,
        ["span_id"] = link.SpanId,
    };

    private static Dictionary<string, object> CorrelationProjection(HostId<EvidenceIdentity> id, HostRequest? host,
        TraceSnapshot? trace, Guid? correlation, Guid? approval, Dictionary<string, object>? scratch)
    {
        var values = scratch ?? new Dictionary<string, object>(StringComparer.Ordinal);
        values.Clear();
        values.Add("evidence_id", id.Value.ToString("D"));
        values.Add("request_id", Identifier(host?.RequestId.Value));
        values.Add("session_id", Identifier(host?.SessionId.Value));
        values.Add("task_id", Identifier(host?.TaskId.Value));
        values.Add("origin", host is null ? DBNull.Value : (long)host.Origin);
        values.Add("invocation_id", Identifier(host?.InvocationId?.Value));
        values.Add("trace_id", Text(trace?.TraceId));
        values.Add("span_id", Text(trace?.SpanId));
        values.Add("parent_span_id", Text(trace?.ParentSpanId));
        values.Add("trace_flags", trace is null ? DBNull.Value : (long)trace.Flags);
        values.Add("activity_source", Text(trace?.Source));
        values.Add("activity_version", Text(trace?.SourceVersion));
        values.Add("activity_name", Text(trace?.Name));
        values.Add("activity_kind", trace is null ? DBNull.Value : (long)trace.Kind);
        values.Add("audit_correlation_id", Identifier(correlation));
        values.Add("approval_id", Identifier(approval));
        return values;
    }

    private static object Identifier(Guid? value) => value is { } id ? id.ToString("D") : DBNull.Value;
    private static object Text(string? value) => value is null ? DBNull.Value : value;

    private static void ValidateLiveContext(HostRequest host, TraceSnapshot? trace, Guid? correlation, Guid? approval)
    {
        var current = HostActivity.RequireCurrent();
        if (current.Activity!.IsStopped || current.Request != host || TraceSnapshot.Capture(current.Activity) != trace
            || current.CorrelationId != correlation || current.ApprovalId != approval)
        {
            throw new InvalidOperationException("The evidence does not match its live host-owned request and activity.");
        }
    }

    private static void ValidateDiagnostic(DiagnosticEnvelope envelope)
    {
        envelope.EvidenceId.Validate();
        if (envelope.SchemaVersion != 1 || envelope.Properties is null || envelope.Scopes is null
            || envelope.Scopes.Count > 8)
        {
            throw new InvalidDataException("The diagnostic schema or scope depth is invalid.");
        }
        Bounded(envelope.Level, 32);
        if (envelope.Level is not ("Trace" or "Debug" or "Information" or "Warning" or "Error" or "Critical"))
        {
            throw new InvalidDataException("The diagnostic level is invalid.");
        }
        Bounded(envelope.Category, 256);
        Bounded(envelope.MessageTemplate, 4096, allowEmpty: true);
        OptionalBounded(envelope.EventName, 128);
        OptionalBounded(envelope.ExceptionType, 256);
        if (envelope.ExceptionReport is { } signature)
        {
            signature.Validate();
            if (!string.Equals(signature.ExceptionType, envelope.ExceptionType, StringComparison.Ordinal))
            {
                throw new InvalidDataException("The diagnostic exception type disagrees with its report signature.");
            }
        }
        ValidateProperties(envelope.Properties, allowContextMetadata: true);
        foreach (var scope in envelope.Scopes)
        {
            ValidateProperties(scope);
        }
        ValidateOptionalIdentity(envelope.AuditCorrelationId);
        ValidateOptionalIdentity(envelope.ApprovalId);
        if (envelope.Host is null)
        {
            if (envelope.Trace is not null || envelope.AuditCorrelationId is not null || envelope.ApprovalId is not null
                || envelope.Properties.Count(pair => IsContextMetadata(pair.Key, pair.Value)) != 2)
            {
                throw new InvalidDataException("Hostless diagnostics require an explicit bootstrap classification and MissingHostContext gap, without trusted correlation.");
            }
        }
        else
        {
            ValidateHost(envelope.Host);
            ValidateTrace(envelope.Trace ?? throw new InvalidDataException("A host diagnostic requires W3C correlation."));
        }
    }

    private static void ValidateAudit(AuditEnvelope envelope)
    {
        if (envelope.Diagnostic is null || envelope.Audit is null)
        {
            throw new InvalidDataException("A typed audit event and diagnostic envelope are required.");
        }
        ValidateDiagnostic(envelope.Diagnostic);
        if (envelope.Diagnostic.Host is null || envelope.Diagnostic.AuditCorrelationId != envelope.Audit.CorrelationId
            || envelope.Diagnostic.ApprovalId != envelope.Audit.ApprovalId)
        {
            throw new InvalidDataException("An audit event requires matching host, business correlation and approval identities.");
        }
        // Constructor validation remains authoritative, including persisted enum/identifier bounds.
        _ = new Kora.Core.Auditing.SecurityAuditEvent(envelope.Audit.CorrelationId, envelope.Audit.Category,
            envelope.Audit.ActionId, envelope.Audit.Outcome, envelope.Audit.Initiator, envelope.Audit.TargetId,
            envelope.Audit.ApprovalId, envelope.Audit.ReasonCode, envelope.Audit.AutomaticApproval);
    }

    private static void ValidateActivity(CompletedActivityEnvelope envelope)
    {
        envelope.EvidenceId.Validate();
        ValidateHost(envelope.Host);
        ValidateTrace(envelope.Trace);
        ValidateOptionalIdentity(envelope.AuditCorrelationId);
        ValidateOptionalIdentity(envelope.ApprovalId);
        if (!Enum.IsDefined(envelope.Outcome) || envelope.EndedUtc < envelope.StartedUtc
            || envelope.Links is null || envelope.Links.Count > 32)
        {
            throw new InvalidDataException("The activity outcome, duration or link count is invalid.");
        }
        foreach (var link in envelope.Links)
        {
            if (link is null)
            {
                throw new InvalidDataException("An activity link is missing.");
            }
            ValidateW3C(link.TraceId, 32);
            ValidateW3C(link.SpanId, 16);
        }
    }

    private static void ValidateHost(HostRequest host)
    {
        if (host is null)
        {
            throw new InvalidDataException("A host-owned request is required.");
        }
        host.RequestId.Validate();
        host.SessionId.Validate();
        host.TaskId.Validate();
        host.InvocationId?.Validate();
        if (!Enum.IsDefined(host.Origin))
        {
            throw new InvalidDataException("The host origin is invalid.");
        }
    }

    private static void ValidateTrace(TraceSnapshot trace)
    {
        if (trace is null)
        {
            throw new InvalidDataException("An activity trace is required.");
        }
        trace.Validate();
    }

    private static void ValidateW3C(string value, int length)
    {
        if (!TraceSnapshot.IsValidW3CId(value, length))
        {
            throw new InvalidDataException("A W3C correlation identifier is invalid.");
        }
    }

    private static bool IsContextMetadata(string name, EvidenceValue? value) => name switch
    {
        BootstrapProperty => value is { Kind: EvidenceValueKind.Boolean, CanonicalValue: "true" or "false" },
        ContextGapProperty => value is { Kind: EvidenceValueKind.Text, CanonicalValue: "MissingHostContext" },
        _ => false,
    };

    private static void ValidateProperties(IReadOnlyDictionary<string, EvidenceValue> properties, bool allowContextMetadata = false)
    {
        if (properties is null || properties.Count > (allowContextMetadata ? 34 : 32)
            || allowContextMetadata && properties.Count - properties.Count(pair => IsContextMetadata(pair.Key, pair.Value)) > 32)
        {
            throw new InvalidDataException("The structured property count exceeds its bound.");
        }
        foreach (var pair in properties)
        {
            Bounded(pair.Key, 128);
            var value = pair.Value ?? throw new InvalidDataException("A structured property value is missing.");
            EvidenceFieldPolicy.ValidateValue(value);
        }
    }

    private static void ValidateOptionalIdentity(Guid? id)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidDataException("An optional business correlation identity cannot be empty.");
        }
    }

    private static void Bounded(string value, int maximum, bool allowEmpty = false)
    {
        if (value is null || value.Length > maximum || !allowEmpty && string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidDataException("An evidence field is missing or exceeds its bound.");
        }
    }

    private static void OptionalBounded(string? value, int maximum, bool allowEmpty = false)
    {
        if (value is not null)
        {
            Bounded(value, maximum, allowEmpty);
        }
    }

    private static string Serialize<T>(T envelope)
    {
        var payload = JsonSerializer.Serialize(envelope, Serialization);
        if (Encoding.UTF8.GetByteCount(payload) > MaximumEnvelopeBytes)
        {
            throw new InvalidDataException("The serialized evidence envelope exceeds its byte bound.");
        }
        return payload;
    }

    private static string[] BuildSchema()
    {
        const string diagnosticColumns = """
            schema_version INTEGER NOT NULL CHECK(schema_version=1), observed_utc INTEGER NOT NULL,
            event_id INTEGER NOT NULL CHECK(event_id BETWEEN -2147483648 AND 2147483647),
            event_name TEXT CHECK(length(event_name)<=128), level TEXT NOT NULL CHECK(length(level)<=32),
            category TEXT NOT NULL CHECK(length(category)<=256),
            message_template TEXT NOT NULL CHECK(length(message_template)<=4096),
            exception_type TEXT CHECK(length(exception_type)<=256)
            """;
        var schema = new List<string>
        {
            $"CREATE TABLE application_log_events(evidence_id TEXT PRIMARY KEY NOT NULL CHECK(length(evidence_id)=36),{diagnosticColumns},{CorrelationColumns},{PayloadColumns}) STRICT",
            $"""
            CREATE TABLE security_audit_events(
                audit_sequence INTEGER PRIMARY KEY AUTOINCREMENT,
                evidence_id TEXT UNIQUE NOT NULL CHECK(length(evidence_id)=36),
                {diagnosticColumns},{CorrelationColumns},
                audit_category INTEGER NOT NULL CHECK(audit_category BETWEEN 0 AND 5),
                action_id TEXT NOT NULL CHECK(length(action_id) BETWEEN 1 AND 128),
                audit_outcome INTEGER NOT NULL CHECK(audit_outcome BETWEEN 0 AND 5),
                initiator INTEGER NOT NULL CHECK(initiator BETWEEN 0 AND 4),
                target_id TEXT NOT NULL CHECK(length(target_id) BETWEEN 1 AND 128),
                reason_code TEXT CHECK(length(reason_code) BETWEEN 1 AND 128),{PayloadColumns}) STRICT
            """,
            $"""
            CREATE TABLE activity_spans(evidence_id TEXT PRIMARY KEY NOT NULL CHECK(length(evidence_id)=36),
                {CorrelationColumns},started_utc INTEGER NOT NULL,
                ended_utc INTEGER NOT NULL CHECK(ended_utc>=started_utc),
                outcome INTEGER NOT NULL CHECK(outcome BETWEEN 0 AND 3),{PayloadColumns}) STRICT
            """,
            $"""
            CREATE TABLE activity_links(
                evidence_id TEXT NOT NULL REFERENCES activity_spans(evidence_id) CHECK(length(evidence_id)=36),
                ordinal INTEGER NOT NULL CHECK(ordinal BETWEEN 0 AND 31),
                request_id TEXT NOT NULL CHECK(length(request_id)=36),
                session_id TEXT NOT NULL CHECK(length(session_id)=36),
                task_id TEXT NOT NULL CHECK(length(task_id)=36),
                origin INTEGER NOT NULL CHECK(origin BETWEEN 0 AND 2),
                invocation_id TEXT CHECK(length(invocation_id)=36),
                audit_correlation_id TEXT CHECK(length(audit_correlation_id)=36),
                approval_id TEXT CHECK(length(approval_id)=36),
                source_trace_id TEXT NOT NULL CHECK(length(source_trace_id)=32),
                source_span_id TEXT NOT NULL CHECK(length(source_span_id)=16),
                trace_id TEXT NOT NULL CHECK(length(trace_id)=32), span_id TEXT NOT NULL CHECK(length(span_id)=16),
                {PayloadColumns},
                PRIMARY KEY(evidence_id,ordinal)) STRICT
            """,
        };
        foreach (var table in new[] { "application_log_events", "security_audit_events", "activity_spans" })
        {
            foreach (var field in new[] { "request_id", "session_id", "task_id", "invocation_id", "audit_correlation_id",
                "approval_id", "trace_id", "span_id", "due_utc" })
            {
                schema.Add($"CREATE INDEX ix_{table}_{field} ON {table}({field})");
            }
        }
        schema.Add("CREATE INDEX ix_activity_links_cause ON activity_links(trace_id,span_id)");
        foreach (var field in new[] { "request_id", "session_id", "task_id", "invocation_id", "audit_correlation_id", "approval_id" })
        {
            schema.Add($"CREATE INDEX ix_activity_links_{field} ON activity_links({field})");
        }
        schema.Add("CREATE INDEX ix_activity_links_source ON activity_links(source_trace_id,source_span_id)");
        schema.Add("CREATE INDEX ix_activity_links_due ON activity_links(due_utc)");
        return schema.ToArray();
    }
}
