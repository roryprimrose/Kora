using System.Text;
using AwesomeAssertions;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Microsoft.Data.Sqlite;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteSessionAttachmentTests
{
    // Both cases carry typed bindings that only this version writes, so neither is a released writer's state.
    // A hold newer than the copy's own commit must never be erased by an unaudited upgrade seed, even one
    // numbered above every binding; a committed swap is classified only from the exact copy and its own writer.
    [Theory]
    [InlineData("uncertain-swap")]
    [InlineData("journal")]
    public async Task VersionThirtyUpgradeNeverErasesATypedHoldAndClassifiesCopyFromOwnWriterTask(string boundary)
    {
        using var fixture = await Initialize();
        var old = await Attach(fixture, Encoding.UTF8.GetBytes("V30_OLD_VERIFIED_COPY_5521"));
        var review = await fixture.RunAsync(() => fixture.Store.PreviewRemoval(old.Session, fixture.Token));
        await NewControl(fixture, old.Session);
        var replacement = fixture.Request.TaskId;
        var checkpoint = new AttachmentCheckpoint();
        fixture.Reopen(checkpoint);
        await fixture.Store.InitializeAsync(fixture.Token);
        var commits = 0;
        checkpoint.Commit = () => commits++;
        checkpoint.Copies = () =>
        {
            if (string.Equals(boundary, "journal", StringComparison.Ordinal)) { throw new IOException("committed-journal verification failed"); }
        };
        checkpoint.CommitBoundary = (connection, transaction) =>
        {
            if (!string.Equals(boundary, "uncertain-swap", StringComparison.Ordinal) || commits != 2) { return; }
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                PRAGMA defer_foreign_keys=ON;
                INSERT INTO session_metadata VALUES('11111111-1111-1111-1111-111111111111',1,'rollback-only foreign key failure',NULL);
                """;
            command.ExecuteNonQuery();
        };
        var replace = () => Replace(fixture, review, Encoding.UTF8.GetBytes("V30_NEW_UNCERTIFIED_COPY_5521"));
        await replace.Should().ThrowAsync<Exception>();
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        var task = await fixture.Tasks.ReadTaskAsync(replacement, fixture.Token);
        var audits = fixture.Count("security_audit_events");
        var boundRevision = ReadString(fixture, """
            SELECT CAST(MAX(json_extract(c.value,'$.Revision')) AS TEXT)
            FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
            WHERE json_extract(c.value,'$.Kind')='session-file-operation';
            """);

        fixture.RestoreVersion30Schema();
        if (string.Equals(boundary, "uncertain-swap", StringComparison.Ordinal))
        {
            ReadString(fixture, """
                SELECT CAST(MAX(a.sequence)>(SELECT audit_sequence FROM session_file) AS TEXT)
                FROM security_audit_events a,json_each(a.envelope,'$.Changes') c
                WHERE json_extract(c.value,'$.Kind')='session-file-operation';
                """).Should().Be("1", "the replacement hold was bound after the unchanged copy's own commit");
            SqliteConnection.ClearAllPools();
            var unchanged = await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token);
            fixture.Reopen();
            var upgrade = () => fixture.Store.InitializeAsync(fixture.Token).AsTask();
            await upgrade.Should().ThrowAsync<InvalidDataException>();
            SqliteConnection.ClearAllPools();
            (await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token)).Should().Equal(unchanged);
            return;
        }
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);

        fixture.Count("security_audit_events").Should().Be(audits);
        ReadString(fixture, "SELECT CAST(audit_sequence IS NULL AS TEXT)||':'||CAST(revision>" + boundRevision
            + " AS TEXT) FROM session_file_state;").Should().Be("1:1");
        (await fixture.Tasks.ReadTaskAsync(replacement, fixture.Token)).Should().BeEquivalentTo(task);
        var catalogue = await fixture.RunAsync(() => fixture.Store.ReadAttachmentPage(new(), null, () => true, fixture.Token));
        catalogue.Records.Single().CopyStatus.Should().Be(AttachmentCopyStatus.Held,
            "an unaudited upgrade state for a committed swap passes per-session validation and stays held");
        ReadString(fixture, "SELECT CAST(phase AS TEXT) FROM session_file_state;").Should().Be("3");
        var read = () => fixture.RunAsync(() => fixture.Store.ReadAttachment(old.Session, fixture.Token));
        await read.Should().ThrowAsync<SessionFileReplacementHeldException>();
        var recovery = await fixture.RunAsync(() => fixture.Store.PreviewRemoval(old.Session, fixture.Token));
        recovery.ReplacementCopyVerificationPending.Should().BeTrue();
        await NewControl(fixture, old.Session);
        await fixture.RunAsync(async () => await fixture.Store.Remove(fixture.Request, recovery, () => true, fixture.Token));
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        (await fixture.RunAsync(() => fixture.Store.ReadAttachment(old.Session, fixture.Token))).Should().BeNull();
    }

    // A released writer recorded the start of a replacement only in audit history. Nothing operational links the
    // unfinished request to the slot, so the unchanged confirmed copy stays available and the request stays as is.
    [WindowsFact]
    public async Task VersionThirtyUpgradePublishesUnchangedConfirmedCopyBesideAnUnlinkedUnfinishedRequest()
    {
        using var fixture = await Initialize();
        var old = await Attach(fixture, Encoding.UTF8.GetBytes("V30_UNLINKED_REQUEST_COPY_5521"));
        await NewControl(fixture, old.Session);
        var unfinished = fixture.Request.TaskId;
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        var task = await fixture.Tasks.ReadTaskAsync(unfinished, fixture.Token);
        task.Should().NotBeNull();
        task!.State.Should().NotBe(HostTaskState.Succeeded);
        var audits = fixture.Count("security_audit_events");

        fixture.RestoreVersion30Schema();
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);

        fixture.Count("security_audit_events").Should().Be(audits);
        ReadString(fixture, "SELECT CAST(phase AS TEXT)||':'||CAST(audit_sequence IS NULL AS TEXT) FROM session_file_state;")
            .Should().Be("0:1");
        (await fixture.Tasks.ReadTaskAsync(unfinished, fixture.Token)).Should().BeEquivalentTo(task);
        var catalogue = await fixture.RunAsync(() => fixture.Store.ReadAttachmentPage(new(), null, () => true, fixture.Token));
        catalogue.Records.Single().CopyStatus.Should().Be(AttachmentCopyStatus.Confirmed);
        (await fixture.RunAsync(() => fixture.Store.ReadAttachment(old.Session, fixture.Token)))!.Should().BeEquivalentTo(old);
    }

    // Restoring the earlier unaudited seed over a later typed hold of the identical copy must not release the hold.
    [WindowsFact]
    public async Task RestoredUpgradeSeedCannotReverseALaterTypedHoldOfTheIdenticalCopy()
    {
        using var fixture = await Initialize();
        var old = await Attach(fixture, Encoding.UTF8.GetBytes("SEED_RESTORE_OLD_COPY_5521"));
        fixture.RestoreVersion30Schema();
        var checkpoint = new AttachmentCheckpoint();
        fixture.Reopen(checkpoint);
        await fixture.Store.InitializeAsync(fixture.Token);
        var seed = ReadString(fixture, """
            SELECT revision||'|'||phase||'|'||storage_revision||'|'||digest
            FROM session_file_state WHERE audit_sequence IS NULL AND task_id IS NULL;
            """).Split('|');
        var review = await fixture.RunAsync(() => fixture.Store.PreviewRemoval(old.Session, fixture.Token));
        await NewControl(fixture, old.Session);
        var commits = 0;
        checkpoint.Commit = () => commits++;
        checkpoint.CommitBoundary = (connection, transaction) =>
        {
            if (commits != 2) { return; }
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                PRAGMA defer_foreign_keys=ON;
                INSERT INTO session_metadata VALUES('11111111-1111-1111-1111-111111111111',1,'rollback-only foreign key failure',NULL);
                """;
            command.ExecuteNonQuery();
        };
        var replace = () => Replace(fixture, review, Encoding.UTF8.GetBytes("SEED_RESTORE_NEW_COPY_5521"));
        await replace.Should().ThrowAsync<Exception>();
        ReadString(fixture, """
            SELECT CAST(s.phase AS TEXT)||':'||CAST(s.audit_sequence IS NOT NULL AS TEXT)||':'||CAST(s.storage_revision AS TEXT)
            FROM session_file_state s;
            """).Should().Be($"2:1:{seed[2]}", "the typed hold covers the identical, unchanged copy");

        fixture.Mutate($"""
            UPDATE session_file_state SET revision={seed[0]},phase={seed[1]},storage_revision={seed[2]},task_id=NULL,
                digest='{seed[3]}',audit_sequence=NULL;
            """);
        SqliteConnection.ClearAllPools();
        var before = await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token);
        fixture.Reopen();
        var initialize = () => fixture.Store.InitializeAsync(fixture.Token).AsTask();
        await initialize.Should().ThrowAsync<InvalidDataException>();
        SqliteConnection.ClearAllPools();
        (await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token)).Should().Equal(before);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong-session")]
    public async Task VersionThirtyUpgradeRejectsCopyWhoseOwnWriterIsMissingOrFromAnotherSessionWithoutChangingStore(string mutation)
    {
        using var fixture = await Initialize();
        var writer = fixture.Request.TaskId;
        await Attach(fixture, Encoding.UTF8.GetBytes("V30_UNPROVEN_WRITER_5521"));
        fixture.RestoreVersion30Schema();
        var id = writer.Value.ToString("D");
        fixture.Mutate(string.Equals(mutation, "missing", StringComparison.Ordinal)
            ? $"DELETE FROM host_tasks WHERE task_id='{id}';"
            : $"UPDATE host_tasks SET session_id='{Guid.NewGuid():D}' WHERE task_id='{id}';");
        SqliteConnection.ClearAllPools();
        var before = await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token);
        fixture.Reopen();
        var initialize = () => fixture.Store.InitializeAsync(fixture.Token).AsTask();
        await initialize.Should().ThrowAsync<InvalidDataException>();
        SqliteConnection.ClearAllPools();
        (await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token)).Should().Equal(before);
    }

    [Theory]
    [InlineData("UPDATE session_file_state SET digest=lower(hex(randomblob(32)));")]
    [InlineData("UPDATE session_file_state SET phase=1;")]
    [InlineData("UPDATE session_file_state SET audit_sequence=NULL;")]
    [InlineData("UPDATE session_file_state SET audit_sequence=audit_sequence-1;")]
    [InlineData("DELETE FROM session_file_state;")]
    public async Task TamperedOrRolledBackPublicationStateIsUnavailableEvenThoughCopyAndAuditAreIntact(string mutation)
    {
        using var fixture = await Initialize();
        await Attach(fixture, Encoding.UTF8.GetBytes("STATE_TAMPER_5521"));
        fixture.Mutate(mutation);
        SqliteConnection.ClearAllPools();
        var before = await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token);
        fixture.Reopen();
        var initialize = () => fixture.Store.InitializeAsync(fixture.Token).AsTask();
        await initialize.Should().ThrowAsync<InvalidDataException>();
        SqliteConnection.ClearAllPools();
        (await File.ReadAllBytesAsync(fixture.DatabasePath, fixture.Token)).Should().Equal(before);
    }

    [WindowsFact]
    public async Task DoneLifecycleLeavesPublicationStateAndRemovalPersistsRemovedStateAcrossReopen()
    {
        using var fixture = await Initialize();
        var first = await Attach(fixture, Encoding.UTF8.GetBytes("STATE_LIFECYCLE_5521"));
        var published = ReadString(fixture, "SELECT phase||':'||revision FROM session_file_state;");
        await NewControl(fixture, first.Session);
        await fixture.RunAsync(async () =>
        {
            await fixture.Store.ChangeIdleLifecycleAsync(fixture.Request, new(1), false, () => true, fixture.Token);
            await fixture.Tasks.CommitAsync(new(fixture.Request, new(2), HostTaskState.Succeeded), 1, fixture.Token);
        });
        ReadString(fixture, "SELECT phase||':'||revision FROM session_file_state;").Should().Be(published);
        var removal = await fixture.RunAsync(() => fixture.Store.PreviewRemoval(first.Session, fixture.Token));
        await NewControl(fixture, first.Session);
        await fixture.RunAsync(async () => await fixture.Store.Remove(fixture.Request, removal, () => true, fixture.Token));
        fixture.Reopen();
        await fixture.Store.InitializeAsync(fixture.Token);
        ReadString(fixture, "SELECT CAST(phase AS TEXT) FROM session_file_state;").Should().Be("1");
        (await fixture.RunAsync(() => fixture.Store.ReadAttachment(first.Session, fixture.Token))).Should().BeNull();
    }
}
