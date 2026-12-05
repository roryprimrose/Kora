using System.Security.AccessControl;
using System.Security.Principal;

using AwesomeAssertions;

using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteAuthorityWatermarkTests
{
    [WindowsFact]
    public async Task Byte_identical_verified_authority_is_reused_until_an_own_write_commits()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var verified = f.Store.AuthorityValidations;

        await ReadAsync(f);
        _ = await f.Store.ReadQuestionsAsync(f.Request.SessionId, f.Token);
        f.Store.AuthorityValidations.Should().Be(verified);

        _ = await f.PresentAsync();
        var written = f.Store.AuthorityValidations;
        await ReadAsync(f);
        f.Store.AuthorityValidations.Should().Be(written + 1);
        await ReadAsync(f);
        f.Store.AuthorityValidations.Should().Be(written + 1);
    }

    [WindowsFact]
    public async Task Committed_own_write_drops_the_watermark_even_if_the_bytes_are_later_restored()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var before = Snapshot(f);
        _ = await f.PresentAsync();
        Restore(f, before);
        var restored = f.Store.AuthorityValidations;

        await ReadAsync(f);

        f.Store.AuthorityValidations.Should().Be(restored + 1);
    }

    [WindowsFact]
    public async Task Failed_commit_drops_the_watermark_even_if_the_bytes_are_unchanged()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var fail = false;
        f.Reopen(new InteractionTransactionCheckpoint
        {
            Commit = (_, _) =>
            {
                if (fail) { throw new IOException("Injected commit failure"); }
            },
        });
        await ReadAsync(f);
        var before = Snapshot(f);
        fail = true;
        var present = () => f.PresentAsync();
        await present.Should().ThrowAsync<IOException>();
        fail = false;
        Restore(f, before);
        var failed = f.Store.AuthorityValidations;

        await ReadAsync(f);

        f.Store.AuthorityValidations.Should().Be(failed + 1);
    }

    [WindowsFact]
    public async Task Unchanged_authority_is_fully_revalidated_after_the_bounded_interval()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var verified = f.Store.AuthorityValidations;
        f.Time.MonotonicTicks += WindowsSqliteHostInteractionStore.AuthorityRevalidationInterval.Ticks - 1;
        await ReadAsync(f);
        f.Store.AuthorityValidations.Should().Be(verified);

        f.Time.MonotonicTicks += 1;
        await ReadAsync(f);

        f.Store.AuthorityValidations.Should().Be(verified + 1);
    }

    [WindowsFact]
    public async Task In_place_tampering_with_an_earlier_audit_row_is_detected_at_the_next_open()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        _ = await f.PresentAsync();
        await ReadAsync(f);
        var length = new FileInfo(f.DatabasePath).Length;
        f.Mutate("""
            UPDATE security_audit_events SET envelope=substr(envelope,1,instr(envelope,'"TraceId":"')+10)
                || CASE substr(envelope,instr(envelope,'"TraceId":"')+11,1) WHEN '0' THEN '1' ELSE '0' END
                || substr(envelope,instr(envelope,'"TraceId":"')+12)
            WHERE sequence=(SELECT min(sequence) FROM security_audit_events);
            """);
        new FileInfo(f.DatabasePath).Length.Should().Be(length);

        var read = () => ReadAsync(f);

        await read.Should().ThrowAsync<InvalidDataException>().WithMessage("The typed interaction audit chain or identity is invalid.");
    }

    [WindowsFact]
    public async Task Deleted_tail_audit_is_detected_at_the_next_open()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        _ = await f.PresentAsync();
        await ReadAsync(f);
        f.Mutate("DELETE FROM security_audit_events WHERE sequence=(SELECT max(sequence) FROM security_audit_events);");

        var read = () => ReadAsync(f);

        await read.Should().ThrowAsync<InvalidDataException>();
    }

    [WindowsFact]
    public async Task Replaced_database_file_with_identical_bytes_and_permissions_is_fully_revalidated()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var verified = f.Store.AuthorityValidations;
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new InvalidOperationException("The test needs a loaded Windows profile.");
        var security = new FileSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        var copy = Path.Combine(f.Paths.LocalRoot, "replacement.db");
        File.Copy(f.DatabasePath, copy);
        new FileInfo(copy).SetAccessControl(security);
        File.Delete(f.DatabasePath);
        File.Move(copy, f.DatabasePath);

        await ReadAsync(f);

        f.Store.AuthorityValidations.Should().Be(verified + 1);
    }

    [WindowsFact]
    public async Task Deferred_integrity_check_is_skipped_only_for_byte_identical_verified_authority()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var verified = f.Store.DeferredIntegrityChecks;
        verified.Should().BePositive();

        await ReadAsync(f);
        f.Store.DeferredIntegrityChecks.Should().Be(verified);

        _ = await f.PresentAsync();
        var written = f.Store.DeferredIntegrityChecks;
        await ReadAsync(f);
        f.Store.DeferredIntegrityChecks.Should().Be(written + 1);
    }

    [WindowsFact]
    public async Task In_place_page_corruption_runs_the_deferred_integrity_check_and_fails_typed()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        await ReadAsync(f);
        var verified = f.Store.DeferredIntegrityChecks;
        var length = new FileInfo(f.DatabasePath).Length;
        using (var stream = new FileStream(f.DatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var header = new byte[100];
            stream.ReadExactly(header);
            var pageSize = header[16] << 8 | header[17];
            stream.Position = pageSize * 2L;
            stream.WriteByte(0);
            stream.Flush(flushToDisk: true);
        }
        new FileInfo(f.DatabasePath).Length.Should().Be(length);

        var read = () => ReadAsync(f);

        await read.Should().ThrowAsync<InvalidDataException>();
        f.Store.DeferredIntegrityChecks.Should().Be(verified + 1);
    }

    private static (byte[] Database, byte[] Journal) Snapshot(InteractionStorageFixture f) =>
        (File.ReadAllBytes(f.DatabasePath), File.ReadAllBytes(f.DatabasePath + "-journal"));

    // Rewrites the same files in place, so their identity and permissions are unchanged.
    private static void Restore(InteractionStorageFixture f, (byte[] Database, byte[] Journal) snapshot)
    {
        foreach (var (path, bytes) in new[] { (f.DatabasePath, snapshot.Database), (f.DatabasePath + "-journal", snapshot.Journal) })
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            stream.SetLength(0);
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
        }
    }

    private static async Task ReadAsync(InteractionStorageFixture f) =>
        (await f.Store.ReadSessionAsync(f.Request.SessionId, f.Token)).Should().NotBeNull();
}
