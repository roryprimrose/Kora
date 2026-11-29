using System.Collections.Immutable;
using System.Runtime.InteropServices;

using Kora.Core.Hosting;
using Kora.Core.Screen;
using Kora.Core.Storage;

using Microsoft.Data.Sqlite;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionScreenshotStore
{
    /// <summary>Screenshots one conversation turn may retain across all of its captures.</summary>
    internal const int MaximumScreenshotsPerRequest = ScreenImageBounds.MaximumImagesPerCapture;
    /// <summary>Screenshots one session may retain; further captures are refused rather than evicting older images.</summary>
    internal const int MaximumScreenshotsPerSession = 64;
    /// <summary>
    /// Profile-wide retained PNG bytes. Every open integrity check and session-deletion VACUUM (in memory) scales with
    /// the authority database, so image retention is bounded well below the shared progress budget.
    /// </summary>
    internal const long MaximumRetainedScreenshotBytes = 128L * 1024 * 1024;

    private void MigrateScreenshots(SqliteConnection connection, SqliteTransaction transaction, CancellationToken token)
    {
        ValidateAuthority(connection);
        token.ThrowIfCancellationRequested();
        Execute(connection, transaction, HostInteractionSchema.ScreenshotTable);
        checkpoint?.BeforeCommit(connection, transaction);
    }

    public Task<IReadOnlyList<RetainedScreenshotSummary>> RetainAsync(HostRequest request,
        IReadOnlyList<CapturedScreenImage> images, DateTimeOffset capturedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(images);
        if (images.Count is 0 or > MaximumScreenshotsPerRequest || images.Any(image => image is null))
        { throw new ArgumentException("A capture retains one to eight host-validated images.", nameof(images)); }
        var utc = capturedAt.ToUniversalTime();
        if (utc.UtcTicks <= 0) { throw new ArgumentOutOfRangeException(nameof(capturedAt)); }
        RequireLive(request);
        return Task.Run<IReadOnlyList<RetainedScreenshotSummary>>(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            using var transaction = connection.BeginTransaction();
            var source = RequireScreenshotAdmission(connection, request);
            var existing = CountScreenshots(connection, transaction, "request_id=$value", Id(request.RequestId));
            if (existing + images.Count > MaximumScreenshotsPerRequest)
            { throw new InvalidOperationException("A conversation turn retains at most eight screenshots. Nothing was retained."); }
            if (CountScreenshots(connection, transaction, "session_id=$value", Id(request.SessionId)) + images.Count
                > MaximumScreenshotsPerSession)
            {
                throw new InvalidOperationException(
                    "A session retains at most 64 screenshots. Delete the session to release them; nothing was evicted or retained.");
            }
            using (var bytes = connection.CreateCommand())
            {
                bytes.Transaction = transaction;
                bytes.CommandText = "SELECT coalesce(sum(length(png)),0) FROM session_screenshots;";
                if ((long)bytes.ExecuteScalar()! + images.Sum(image => (long)image.Png.Length) > MaximumRetainedScreenshotBytes)
                {
                    throw new InvalidOperationException(
                        "Retained screenshots reached the private profile bound. Delete older sessions to release them; nothing was evicted or retained.");
                }
            }
            var summaries = new List<RetainedScreenshotSummary>(images.Count);
            for (var offset = 0; offset < images.Count; offset++)
            {
                var image = images[offset];
                var summary = new RetainedScreenshotSummary(Guid.NewGuid(), request.SessionId, request.RequestId, utc,
                    checked((int)existing + offset), image.Label, image.Width, image.Height, image.Digest);
                Execute(connection, transaction, """
                    INSERT INTO session_screenshots
                    VALUES($id,$session,$request,$task,$generation,$audit,$captured,$index,$label,$width,$height,$digest,$png);
                    """, ("$id", summary.Id.ToString("D")), ("$session", Id(request.SessionId)), ("$request", Id(request.RequestId)),
                    ("$task", Id(request.TaskId)), ("$generation", source.Generation.Value), ("$audit", source.AuditSequence),
                    ("$captured", utc.UtcTicks), ("$index", summary.Index), ("$label", summary.Label), ("$width", summary.Width),
                    ("$height", summary.Height), ("$digest", summary.Digest), ("$png", ImmutableCollectionsMarshal.AsArray(image.Png)!));
                summaries.Add(summary);
            }
            Commit(transaction, request, cancellationToken, () =>
            {
                _ = RequireScreenshotAdmission(connection, request);
                return true;
            });
            return summaries;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<RetainedScreenshotSummary>> ListAsync(HostId<SessionIdentity> session,
        CancellationToken cancellationToken)
    {
        session.Validate();
        return Task.Run<IReadOnlyList<RetainedScreenshotSummary>>(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            RequireAttachmentReadable(connection, session);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT screenshot_id,session_id,request_id,captured_at,image_index,label,width,height,digest
                FROM session_screenshots WHERE session_id=$session ORDER BY captured_at,image_index,screenshot_id;
                """;
            command.Parameters.AddWithValue("$session", Id(session));
            using var reader = command.ExecuteReader();
            var result = new List<RetainedScreenshotSummary>();
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                result.Add(DecodeScreenshotSummary(reader));
            }
            database.VerifyFiles();
            return result;
        }, cancellationToken);
    }

    public Task<RetainedScreenshot?> ReadAsync(HostId<SessionIdentity> session, Guid id, CancellationToken cancellationToken)
    {
        session.Validate();
        if (id == Guid.Empty) { throw new ArgumentException("A retained screenshot identity is required.", nameof(id)); }
        return Task.Run(() =>
        {
            using var lease = database.AcquireReadLease(cancellationToken);
            using var connection = Open(created: false, cancellationToken);
            RequireAttachmentReadable(connection, session);
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT screenshot_id,session_id,request_id,captured_at,image_index,label,width,height,digest,png
                FROM session_screenshots WHERE session_id=$session AND screenshot_id=$id;
                """;
            command.Parameters.AddWithValue("$session", Id(session));
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            using var reader = command.ExecuteReader();
            if (!reader.Read()) { return null; }
            var summary = DecodeScreenshotSummary(reader);
            var png = ImmutableCollectionsMarshal.AsImmutableArray(reader.GetFieldValue<byte[]>(9));
            CapturedScreenImage content;
            try { content = new(summary.Label, summary.Width, summary.Height, png); }
            catch (InvalidDataException exception)
            { throw new InvalidDataException("A retained screenshot is not a bounded PNG.", exception); }
            if (!Same(content.Digest, summary.Digest))
            { throw new InvalidDataException("A retained screenshot does not match its recorded digest."); }
            cancellationToken.ThrowIfCancellationRequested();
            database.VerifyFiles();
            return (RetainedScreenshot?)new RetainedScreenshot(summary, png);
        }, cancellationToken);
    }

    private (HostRevision Generation, long AuditSequence) RequireScreenshotAdmission(SqliteConnection connection, HostRequest request)
    {
        RequireLive(request);
        var session = RequireSession(connection, request.SessionId);
        var task = ReadTask(connection, request.TaskId);
        var message = ReadConversationMessage(connection, request.RequestId);
        if (session.State != 0 || !session.Authority.IsActive || ReadRetention(connection, request.SessionId).Purged
            || task?.Request != request || task.State != HostTaskState.DispatchRecorded || ReadRun(connection, request.TaskId) != runId
            || message is null || message.Request != request || message.Revision != 2 || message.Outcome is not null
            || message.Execution is null || message.Generation != session.Authority.Generation)
        {
            throw new InvalidOperationException(
                "Screenshots are retained only for the exact running turn of a current Active session. Nothing was retained.");
        }
        return RequireModelUsageSource(connection, request);
    }

    private static long CountScreenshots(SqliteConnection connection, SqliteTransaction transaction, string filter, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT count(*) FROM session_screenshots WHERE " + filter + ";";
        command.Parameters.AddWithValue("$value", value);
        return (long)command.ExecuteScalar()!;
    }

    private static RetainedScreenshotSummary DecodeScreenshotSummary(SqliteDataReader reader)
    {
        var captured = reader.GetInt64(3);
        if (captured > DateTimeOffset.MaxValue.UtcTicks)
        { throw new InvalidDataException("A retained screenshot capture time is invalid."); }
        var digest = reader.GetString(8);
        var label = reader.GetString(5);
        if (!IsHex(digest, 64) || string.IsNullOrWhiteSpace(label) || label.Any(char.IsControl))
        { throw new InvalidDataException("A retained screenshot digest or label is invalid."); }
        return new(ParseId(reader.GetString(0)), new(ParseId(reader.GetString(1))), new(ParseId(reader.GetString(2))),
            new(captured, TimeSpan.Zero), reader.GetInt32(4), label, reader.GetInt32(6), reader.GetInt32(7), digest);
    }

    // Metadata only: an open never reads image bodies; the exact read revalidates the PNG and digest.
    private static void ValidateScreenshots(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM session_screenshots s
                JOIN work_sessions w ON w.session_id=s.session_id
                LEFT JOIN host_tasks t ON t.task_id=s.task_id
                LEFT JOIN session_retention r ON r.session_id=s.session_id
            WHERE w.state=2 OR coalesce(r.purged,0)=1 OR s.generation>w.generation
                OR t.request_id IS NOT s.request_id OR t.session_id IS NOT s.session_id
            UNION ALL
            SELECT 1 FROM session_screenshots GROUP BY request_id
                HAVING count(*)>8 OR count(*)<>max(image_index)+1 OR count(DISTINCT session_id)<>1
            UNION ALL
            SELECT 1 FROM session_screenshots GROUP BY session_id HAVING count(*)>$session
            UNION ALL
            SELECT 1 WHERE (SELECT coalesce(sum(length(png)),0) FROM session_screenshots)>$bytes
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$session", MaximumScreenshotsPerSession);
        command.Parameters.AddWithValue("$bytes", MaximumRetainedScreenshotBytes);
        if (command.ExecuteScalar() is not null)
        { throw new InvalidDataException("Retained screenshots cross session ownership, exceed their bounds or outlived their session."); }
        command.Parameters.Clear();
        command.CommandText = "SELECT DISTINCT task_id,generation,audit_sequence FROM session_screenshots;";
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            var task = ReadTask(connection, new(ParseId(rows.GetString(0))))
                ?? throw new InvalidDataException("A retained screenshot lost its original host task.");
            var source = RequireModelUsageSource(connection, task.Request);
            var message = ReadConversationMessage(connection, task.Request.RequestId);
            if (rows.GetInt64(1) != source.Generation.Value || rows.GetInt64(2) != source.AuditSequence
                || message is null || message.Request != task.Request || message.Generation != source.Generation)
            { throw new InvalidDataException("A retained screenshot does not match its original turn's committed request generation."); }
        }
    }
}
