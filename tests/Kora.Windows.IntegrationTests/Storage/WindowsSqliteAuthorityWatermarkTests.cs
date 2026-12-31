using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed class WindowsSqliteAuthorityWatermarkTests
{
    [WindowsFact]
    public async Task Empty_history_hosted_checks_scan_original_control_audits_once_per_fresh_observation()
    {
        using var f = new InteractionStorageFixture();
        var checkpoint = new InteractionTransactionCheckpoint();
        f.Reopen(checkpoint);
        await f.InitializeAsync();
        await WindowsSqliteConversationTests.FinishInitial(f);
        var request = InteractionStorageFixture.OriginalUserRequest(f.Request.SessionId);
        using var root = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var turn = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.CopilotCandidate);
        await f.Store.RetainConversationMessageAsync(request, new(1), 1, "synthetic", static () => true, f.Token);
        await f.Store.BeginConversationExecutionAsync(request, turn, 1, static () => true, f.Token);
        var warm = await f.Store.ReadSessionTaskProfileAsync(request.SessionId, request.TaskId, f.Token);
        warm.Task!.CurrentSource.Should().BeTrue();
        var rows = f.Count("security_audit_events");
        var visits = 0L;
        // Count accesses to the audit envelope, not just the number of prepared commands.
        const string counted = """
            WITH security_audit_events AS NOT MATERIALIZED (
                SELECT sequence,visit(envelope) AS envelope FROM main.security_audit_events)

            """;
        string Visit(string value) { visits++; return value; }
        using (var connection = f.OpenRaw())
        {
            connection.CreateFunction<string, string>("visit", Visit);
            using var separate = connection.CreateCommand();
            separate.CommandText = counted + """
                SELECT envelope FROM security_audit_events
                WHERE json_extract(envelope,'$.Audit.ActionId')=$action
                    AND json_extract(envelope,'$.Request.TaskId.Value')=$task
                ORDER BY sequence LIMIT 2;
                """;
            separate.Parameters.AddWithValue("$task", request.TaskId.Value.ToString("D"));
            var action = separate.Parameters.AddWithValue("$action", "session.context.local.admit");
            separate.ExecuteScalar().Should().BeNull();
            action.Value = "session.bundled.fixed.admit";
            separate.ExecuteScalar().Should().BeNull();
        }
        var baseline = visits;
        baseline.Should().Be(2 * rows);
        visits = 0;
        checkpoint.DispatchRead = command =>
        {
            command.Connection!.CreateFunction<string, string>("visit", Visit);
            command.CommandText = counted + command.CommandText;
        };
        var before = f.Store.AuthorityReceiptReads;
        for (var i = 0; i < 3; i++)
        {
            var observed = await f.Store.ReadSessionTaskProfileAsync(request.SessionId, request.TaskId, f.Token);
            observed.Should().BeEquivalentTo(warm);
        }
        var last = await f.Store.ReadSessionTaskAsync(request.SessionId, request.TaskId, f.Token);
        last.Task.Should().BeEquivalentTo(warm.Task);
        (f.Store.AuthorityReceiptReads - before).Should().Be(4);
        visits.Should().Be(4 * rows);
        TestContext.Current.TestOutputHelper!.WriteLine(
            "Audit rows={0}; one separate lookup pair={1} visits; four combined observations={2} visits.", rows, baseline, visits);
    }

    [WindowsFact]
    public async Task Hosted_authority_rechecks_the_same_three_profiles_with_four_instead_of_seven_validated_opens()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var request = f.Request;
        var session = request.SessionId;
        ISessionTaskProfileReader reader = f.Store;
        var original = await reader.ReadSessionTaskProfileAsync(session, request.TaskId, f.Token);
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        await f.RunAsync(async () =>
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.CommitProviderProfile(f.Request, original.Profile, new(ProviderService.Copilot), static () => true, f.Token);
        });
        var expected = await f.Store.ReadProviderProfile(session, f.Token);
        expected.Revision.Should().BeGreaterThan(original.Profile.Revision);
        var current = await reader.ReadSessionTaskProfileAsync(session, request.TaskId, f.Token);
        current.Session.Should().Be(original.Session);
        current.Task.Should().BeEquivalentTo(original.Task);
        current.Profile.Should().BeEquivalentTo(expected);
        var validations = f.Store.AuthorityValidations;

        async Task<double> Measure(bool combined)
        {
            var before = f.Store.AuthorityReceiptReads;
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < 3; i++)
            {
                if (combined) { await reader.ReadSessionTaskProfileAsync(session, request.TaskId, f.Token); }
                else
                {
                    await f.Store.ReadSessionTaskAsync(session, request.TaskId, f.Token);
                    await f.Store.ReadProviderProfile(session, f.Token);
                }
            }
            await f.Store.ReadSessionTaskAsync(session, request.TaskId, f.Token);
            var elapsed = Stopwatch.GetElapsedTime(start);
            (f.Store.AuthorityReceiptReads - before).Should().Be(combined ? 4 : 7);
            f.Store.AuthorityValidations.Should().Be(validations);
            return elapsed.TotalMilliseconds;
        }

        await Measure(false);
        await Measure(true);
        for (var i = 0; i < 8; i++)
        {
            var first = await Measure(i % 2 != 0);
            var second = await Measure(i % 2 == 0);
            TestContext.Current.TestOutputHelper!.WriteLine("Hosted check ms: separate={0:F3} combined={1:F3}",
                i % 2 == 0 ? first : second, i % 2 == 0 ? second : first);
        }
    }

    [WindowsFact]
    public async Task Model_checkpoint_reads_the_same_session_and_task_with_one_fresh_receipt_instead_of_two()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        ISessionWorkspaceStore workspace = f.Store;
        var request = f.Request;
        await ReadAsync(f);
        var before = f.Store.AuthorityReceiptReads;
        var session = await workspace.ReadMetadataAsync(request.SessionId, f.Token);
        var task = await workspace.ReadTaskAsync(request.SessionId, request.TaskId, f.Token);
        var separate = f.Store.AuthorityReceiptReads;
        (separate - before).Should().Be(2);

        var pair = await workspace.ReadSessionTaskAsync(request.SessionId, request.TaskId, f.Token);
        (f.Store.AuthorityReceiptReads - separate).Should().Be(1);
        pair.Session.Should().Be(session);
        pair.Task.Should().NotBeNull().And.BeEquivalentTo(task);

        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Succeeded);
        var updated = await workspace.ReadSessionTaskAsync(request.SessionId, request.TaskId, f.Token);
        updated.Session.Should().Be(session);
        updated.Task!.Task.State.Should().Be(HostTaskState.Succeeded);
        updated.Task.Task.Revision.Should().NotBe(pair.Task!.Task.Revision);

        f.Request = InteractionStorageFixture.NewRequest();
        await f.AdmitAsync(newSession: true);
        var foreign = await workspace.ReadSessionTaskAsync(request.SessionId, f.Request.TaskId, f.Token);
        foreign.Session.Should().Be(session);
        foreign.Task.Should().BeNull();
        (await workspace.ReadSessionTaskAsync(request.SessionId, new(Guid.NewGuid()), f.Token)).Task.Should().BeNull();
    }

    [WindowsFact]
    public async Task Interrupted_or_corrupt_model_checkpoint_never_returns_partial_authority()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        using var cancellation = new CancellationTokenSource();
        f.Reopen(new InteractionTransactionCheckpoint { AuthorityValidation = cancellation.Cancel });
        var request = f.Request;
        var interrupted = () => f.Store.ReadSessionTaskAsync(request.SessionId, request.TaskId, cancellation.Token).AsTask();
        await interrupted.Should().ThrowAsync<OperationCanceledException>();

        var read = () => f.Store.ReadSessionTaskAsync(request.SessionId, request.TaskId, f.Token).AsTask();
        (await read()).Task.Should().NotBeNull();
        f.Mutate("DELETE FROM security_audit_events WHERE sequence=(SELECT max(sequence) FROM security_audit_events);");
        await read.Should().ThrowAsync<InvalidDataException>();
    }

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
