using System.Text.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteEvidenceSinkTests
{
    [WindowsFact]
    public void Segmented_cutover_preserves_legacy_bytes_and_audits_across_rotation_and_reopen()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var audit = Audit();
        using var host = HostActivity.BeginAudit(Request(), audit);
        var legacy = new WindowsSqliteEvidenceSink(paths);
        legacy.WriteAudit(new(Diagnostic(host), audit));
        var legacyBytes = File.ReadAllBytes(DatabasePath(paths));
        var legacyJournal = File.ReadAllBytes(DatabasePath(paths) + "-journal");
        using (var store = SmallSegmentStore(paths))
        {
            store.Initialize();
            store.WriteAudit(new(Diagnostic(host), audit));
            store.WriteAudit(new(Diagnostic(host), audit.WithOutcome(Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)));
            store.ReadSegments(set =>
            {
                set.Segments[0].Id.Should().Be("legacy-v1");
                var total = 0L;
                foreach (var segment in set.Segments)
                {
                    segment.AuditBase.Should().Be(total);
                    total += segment.Sink.ReadSegmentState(TestContext.Current.CancellationToken).AuditCount;
                }
                total.Should().Be(3);
                return true;
            }, TestContext.Current.CancellationToken);
            File.ReadAllBytes(DatabasePath(paths)).Should().Equal(legacyBytes);
            File.ReadAllBytes(DatabasePath(paths) + "-journal").Should().Equal(legacyJournal);
        }
        using var reopened = SmallSegmentStore(paths);
        reopened.Initialize();
        reopened.ReadSegments(set => set.Segments.Sum(segment =>
            segment.Sink.ReadSegmentState(TestContext.Current.CancellationToken).AuditCount),
            TestContext.Current.CancellationToken).Should().Be(3);
    }

    [WindowsFact]
    public void Prepared_segment_snapshots_keep_emission_context_after_rotation_without_live_authority()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var store = SmallSegmentStore(paths);
        store.Initialize();
        IPreparedEvidenceWrite prepared;
        Kora.Core.Hosting.HostRequest request;
        using (var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request))
        {
            request = host.Request;
            prepared = store.PrepareDiagnosticWrite(Diagnostic(host));
        }
        HostActivity.Current.Should().BeNull();
        store.WriteBatch([prepared]);
        store.ReadSegments(set =>
        {
            using var lease = set.Segments[^1].Sink.AcquireReadLease(TestContext.Current.CancellationToken);
            using var connection = set.Segments[^1].Sink.OpenReadOnly(TestContext.Current.CancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT session_id FROM application_log_events;";
            command.ExecuteScalar().Should().Be(request.SessionId.Value.ToString("D"));
            return true;
        }, TestContext.Current.CancellationToken);
    }

    [WindowsFact]
    public void Duplicate_prepared_identity_after_rotation_is_rejected_before_inventory_changes()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        using var store = SmallSegmentStore(paths);
        store.Initialize();
        var prepared = store.PrepareDiagnosticWrite(Diagnostic(host));
        prepared.Write();
        store.WriteDiagnostic(Diagnostic(host));
        var inventoryPath = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName, "inventory.json");
        var before = File.ReadAllBytes(inventoryPath);

        var duplicate = () => prepared.Write();

        duplicate.Should().Throw<IOException>().WithInnerException<InvalidDataException>();
        File.ReadAllBytes(inventoryPath).Should().Equal(before);
        var held = () => store.WriteDiagnostic(Diagnostic(host));
        held.Should().Throw<IOException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unregistered_segment_or_incomplete_inventory_publication_is_preserved_and_rejected(bool candidate)
    {
        using var paths = new OwnedStorageFixture();
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        var root = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName);
        var unexpected = candidate ? Path.Combine(root, "Artifacts", "segment-000001")
            : Path.Combine(root, "inventory.pending");
        if (candidate) { Directory.CreateDirectory(unexpected); }
        else { File.WriteAllText(unexpected, "{}"); }
        var before = File.ReadAllBytes(Path.Combine(root, "inventory.json"));
        using var reopened = SmallSegmentStore(paths);

        var initialize = () => reopened.Initialize();

        initialize.Should().Throw<InvalidDataException>();
        File.ReadAllBytes(Path.Combine(root, "inventory.json")).Should().Equal(before);
        Path.Exists(unexpected).Should().BeTrue();
    }

    [WindowsFact]
    public void Rewritten_sealed_history_does_not_block_startup_and_is_unavailable_when_read()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        var legacy = new WindowsSqliteEvidenceSink(paths);
        legacy.WriteDiagnostic(Diagnostic(host));
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        Mutate(paths, "UPDATE application_log_events SET event_name='Changed';");
        var before = File.ReadAllBytes(DatabasePath(paths));
        using var reopened = SmallSegmentStore(paths);

        reopened.Initialize();

        var prepare = () => reopened.TryPrepareNext(null, TestContext.Current.CancellationToken);
        prepare.Should().Throw<InvalidDataException>().WithMessage("*no longer matches its admitted digest*");
        var read = () => reopened.ReadSegments(set => set.Segments.Count, TestContext.Current.CancellationToken);
        read.Should().Throw<InvalidDataException>().WithMessage("*no longer matches its admitted digest*");
        var prune = () => reopened.PruneOrdinaryDiagnostics(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
        prune.Should().Throw<InvalidDataException>();
        reopened.WriteDiagnostic(Diagnostic(host));
        File.ReadAllBytes(DatabasePath(paths)).Should().Equal(before);
    }

    [WindowsFact]
    public void Replaced_sealed_history_file_fails_startup_admission_closed()
    {
        using var paths = new OwnedStorageFixture();
        new WindowsSqliteEvidenceSink(paths).WriteDiagnostic(Bootstrap());
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        var database = DatabasePath(paths);
        var moved = database + ".moved";
        File.Move(database, moved);
        var user = WindowsIdentity.GetCurrent().User!;
        var security = new FileSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
        using (var replacement = new FileInfo(database).Create(FileMode.CreateNew,
            FileSystemRights.Read | FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, security))
        {
            replacement.Write(File.ReadAllBytes(moved));
        }
        File.Delete(moved);
        var before = File.ReadAllBytes(database);
        using var reopened = SmallSegmentStore(paths);

        var initialize = () => reopened.Initialize();

        initialize.Should().Throw<InvalidDataException>().WithMessage("*lost its admitted file protection*");
        var write = () => reopened.WriteDiagnostic(Bootstrap());
        write.Should().Throw<IOException>();
        File.ReadAllBytes(database).Should().Equal(before);
    }

    [WindowsFact]
    public void Corrupt_active_segment_fails_startup_admission_closed()
    {
        using var paths = new OwnedStorageFixture();
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        var active = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName, "Artifacts",
            "segment-000000", "evidence.db");
        using (var stream = new FileStream(active, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            stream.Position = 0;
            stream.Write("not a sqlite database"u8);
        }
        var before = File.ReadAllBytes(active);
        using var reopened = SmallSegmentStore(paths);

        var initialize = () => reopened.Initialize();

        var failure = initialize.Should().Throw<Exception>().Which;
        (failure is IOException or InvalidDataException).Should().BeTrue(failure.GetType().FullName);
        var write = () => reopened.WriteDiagnostic(Bootstrap());
        write.Should().Throw<IOException>();
        File.ReadAllBytes(active).Should().Equal(before);
    }

    [WindowsFact]
    public async Task Prepared_rows_are_reused_only_under_continuous_pins_and_never_replace_demand_admission()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var token = TestContext.Current.CancellationToken;
        var seed = Bootstrap();
        new WindowsSqliteEvidenceSink(paths).WriteDiagnostic(seed);
        using (var cutover = new WindowsSegmentedEvidenceSink(paths)) { cutover.Initialize(); }
        using (var store = new WindowsSegmentedEvidenceSink(paths))
        {
            store.Initialize();
            store.TryPrepareNext(null, token).Should().BeTrue();
            store.TryPrepareNext(null, token).Should().BeFalse();
            var views = store.ReadSegments(set => set.Segments, token);
            views.Select(v => v.Sink.PersistedReadOnlyValidationCount).Should().Equal(1L, 0L);
            using var inspection = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Evidence);
            var batch = await new WindowsSegmentedEvidenceReader(store).ReadAsync(new() { Source = EvidenceSource.Log },
                null, inspection.Request, DateTimeOffset.UtcNow, token);
            batch.Candidates.Should().ContainSingle().Which.Record.Reference.Id.Should().Be(seed.EvidenceId);
            views.Select(v => v.Sink.PersistedReadOnlyValidationCount).Should().Equal(2L, 1L);
            views.Select(v => v.Sink.PinnedRowValidationCount).Should().Equal(1L, 0L);
            store.PruneOrdinaryDiagnostics(DateTimeOffset.UtcNow, token);
            store.TryPrepareNext(null, token).Should().BeTrue("resealing invalidates proof even with no due rows");
        }
        using var reopened = new WindowsSegmentedEvidenceSink(paths);
        reopened.Initialize();
        reopened.TryPrepareNext(null, token).Should().BeTrue("a reopened store has no process-local validation proof");
    }

    [Theory]
    [InlineData("write")]
    [InlineData("audit")]
    [InlineData("read")]
    [InlineData("shutdown")]
    public async Task In_flight_preparation_yields_during_integrity_and_releases_the_lease_without_proof(string operation)
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var token = TestContext.Current.CancellationToken;
        new WindowsSqliteEvidenceSink(paths).WriteDiagnostic(Bootstrap());
        using (var original = new WindowsSegmentedEvidenceSink(paths)) { original.Initialize(); }
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        WaitHandle? interrupt = null;
        var integrity = new ValidationClock(TimeSpan.Zero, _ =>
        {
            if (interrupt is { } signal && entered.TrySetResult())
            {
                signal.WaitOne(TimeSpan.FromSeconds(10)).Should().BeTrue("foreground work must interrupt the current unit");
            }
        });
        using var store = new WindowsSegmentedEvidenceSink(paths, null, null, null, null,
            WindowsSegmentedEvidenceSink.MaximumSegmentPages, WindowsSegmentedEvidenceSink.RotationPages, integrity);
        store.Initialize();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var preparing = Task.Run(() => store.TryPrepareNext(handle => interrupt = handle, stop.Token), token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
        switch (operation)
        {
            case "write": store.WriteDiagnostic(Bootstrap()); break;
            case "audit":
                var audit = Audit();
                using (var host = HostActivity.BeginAudit(Request(), audit)) { store.WriteAudit(new(Diagnostic(host), audit)); }
                break;
            case "read": store.ReadSegments(set => set.Segments.Count, token).Should().Be(2); break;
            case "shutdown": await stop.CancelAsync(); break;
        }
        if (stop.IsCancellationRequested)
        {
            var join = async () => await preparing;
            await join.Should().ThrowAsync<OperationCanceledException>();
        }
        else { (await preparing).Should().BeTrue(); }
        store.TryPrepareNext(null, token).Should().BeTrue("the interrupted unit must be checked again");
        store.TryPrepareNext(null, token).Should().BeFalse();
    }

    [WindowsFact]
    public async Task Preparation_budget_expires_while_idle_without_checking_a_segment_or_blocking_disposal()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var owner = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Retention);
        new WindowsSqliteEvidenceSink(paths).WriteDiagnostic(Bootstrap());
        var timers = new List<Action>();
        var clock = new InteractionStorageFixture.Clock
        {
            UseFrozenTimers = true,
            OnTimerCreated = (callback, state, _) => timers.Add(() => callback(state)),
        };
        using var store = new WindowsSegmentedEvidenceSink(paths, timeProvider: clock);
        store.Initialize();
        var token = TestContext.Current.CancellationToken;
        var pending = store.PrepareHistoryAsync(token);
        pending.IsCompleted.Should().BeFalse();
        timers[0]();
        await pending.WaitAsync(token);
        store.TryPrepareNext(null, token).Should().BeTrue();
    }

    [WindowsFact]
    public void Segmented_shutdown_releases_sealed_pins_and_inventory_lease_and_refuses_late_capture()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        var store = SmallSegmentStore(paths);
        store.Initialize();
        store.WriteDiagnostic(Diagnostic(host));
        var prepared = store.PrepareDiagnosticWrite(Diagnostic(host));
        store.Dispose();
        var late = () => prepared.Write();
        late.Should().Throw<ObjectDisposedException>();
        using var reopened = SmallSegmentStore(paths);
        reopened.Initialize();
    }

    [WindowsFact]
    public void Invalid_inventory_capacity_and_sequence_are_rejected_without_reset()
    {
        using var paths = new OwnedStorageFixture();
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        var path = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName, "inventory.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
        json["Segments"]![0]!["AuditBase"] = 7;
        File.WriteAllText(path, json.ToJsonString());
        using var reopened = SmallSegmentStore(paths);
        var initialize = () => reopened.Initialize();
        initialize.Should().Throw<InvalidDataException>();
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        document.RootElement.GetProperty("Segments")[0]
            .GetProperty("AuditBase").GetInt64().Should().Be(7);
    }

    [WindowsFact]
    public void Missing_registered_segment_is_not_recreated_on_readmission()
    {
        using var paths = new OwnedStorageFixture();
        using (var store = SmallSegmentStore(paths)) { store.Initialize(); }
        var root = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName);
        var segment = Path.Combine(root, "Artifacts", "segment-000000");
        var renamed = Path.Combine(root, "Artifacts", "missing-synthetic-segment");
        Directory.Move(segment, renamed);
        using var reopened = SmallSegmentStore(paths);

        var initialize = () => reopened.Initialize();

        initialize.Should().Throw<InvalidDataException>();
        Directory.Exists(segment).Should().BeFalse();
        Directory.Exists(renamed).Should().BeTrue();
    }

    [WindowsFact]
    public void Segment_inventory_at_the_production_cap_compacts_and_accepts_new_delivery_after_reopen()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        var retained = new List<HostId<EvidenceIdentity>>();
        using (var store = SmallSegmentStore(paths))
        {
            store.Initialize();
            for (var index = 1; index < WindowsSegmentedEvidenceSink.MaximumSegments; index++)
            {
                var envelope = Diagnostic(host);
                retained.Add(envelope.EvidenceId);
                store.WriteDiagnostic(envelope);
            }
        }
        var token = TestContext.Current.CancellationToken;
        using (var reopened = SmallSegmentStore(paths))
        {
            reopened.Initialize();
            reopened.ReadSegments(set => set.Segments.Count, token).Should().Be(WindowsSegmentedEvidenceSink.MaximumSegments);
            for (var index = 0; index < 2; index++)
            {
                var envelope = Diagnostic(host);
                retained.Add(envelope.EvidenceId);
                reopened.WriteDiagnostic(envelope);
            }
        }
        using var compacted = SmallSegmentStore(paths);
        compacted.Initialize();
        var actual = compacted.ReadSegments(set =>
        {
            set.Segments.Count.Should().Be(WindowsSegmentedEvidenceSink.MaximumSegments);
            var ids = new List<HostId<EvidenceIdentity>>();
            foreach (var view in set.Segments) { view.Sink.VisitAdmissionEvidenceIds(id => ids.Add(new(id)), token); }
            return ids;
        }, token);
        actual.Should().BeEquivalentTo(retained);
    }

    [WindowsFact]
    public void Segmented_retention_keeps_global_deletion_bounds_and_reseals_history_for_readmission()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        using (var store = SmallSegmentStore(paths))
        {
            store.Initialize();
            store.WriteDiagnostic(Diagnostic(host));
            store.WriteDiagnostic(Diagnostic(host));
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var cancel = () => store.PruneOrdinaryDiagnostics(DateTimeOffset.UtcNow, cancelled.Token);
            cancel.Should().Throw<OperationCanceledException>();
            var total = 0;
            DiagnosticRetentionBatch result;
            do
            {
                result = store.PruneOrdinaryDiagnostics(DateTimeOffset.UtcNow.AddDays(366),
                    TestContext.Current.CancellationToken);
                result.Logs.Should().BeLessThanOrEqualTo(WindowsSqliteDiagnosticRetention.MaximumLogs);
                result.Spans.Should().BeLessThanOrEqualTo(WindowsSqliteDiagnosticRetention.MaximumSpans);
                total += result.Logs;
            } while (result.HasMore);
            total.Should().Be(2);
        }
        using var reopened = SmallSegmentStore(paths);
        reopened.Initialize();
        reopened.ReadSegments(set => set.Segments.Count, TestContext.Current.CancellationToken).Should().Be(3);
    }

    private static WindowsSegmentedEvidenceSink SmallSegmentStore(OwnedStorageFixture paths) =>
        new(paths, null, null, null, null, maximumPages: 256, rotationPages: 1);

    [WindowsFact]
    public async Task Ordinary_snapshot_admission_does_not_wait_for_segment_storage_gate()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        using var store = SmallSegmentStore(paths);
        store.Initialize();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blocked = Task.Run(() => store.ReadSegments(_ =>
        {
            entered.SetResult();
#pragma warning disable VSTHRD002 // The fake holds the synchronous store gate until the test releases it.
            release.Task.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
            return true;
        }, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            var capture = Task.Run(() => store.PrepareDiagnosticWrite(Diagnostic(host)),
                TestContext.Current.CancellationToken);
            var prepared = await capture.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            prepared.EvidenceId.Value.Should().NotBeEmpty();
            blocked.IsCompleted.Should().BeFalse();
        }
        finally
        {
            release.TrySetResult();
            await blocked;
        }
    }

    [WindowsFact]
    public void Unexpected_segment_page_exhaustion_rolls_back_and_holds_new_writes_without_replay()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        using var store = new WindowsSegmentedEvidenceSink(paths, null, null, null, null,
            maximumPages: 64, rotationPages: 63);
        store.Initialize();
        var properties = new Dictionary<string, EvidenceValue>(StringComparer.Ordinal);
        for (var index = 0; index < 32; index++)
        {
            properties.Add($"field{index}", new(EvidenceValueKind.Text, new string('x', 1024)));
        }
        var writes = Enumerable.Range(0, 32).Select(_ =>
            store.PrepareDiagnosticWrite(Diagnostic(host) with { Properties = properties })).ToArray();
        var path = Path.Combine(paths.LocalRoot, WindowsSegmentedEvidenceSink.PartitionName,
            "Artifacts", "segment-000000", "evidence.db");
        var before = File.ReadAllBytes(path);
        var write = () => store.WriteBatch(writes);

        write.Should().Throw<IOException>();
        File.ReadAllBytes(path).Should().Equal(before);
        var held = () => store.WriteDiagnostic(Diagnostic(host));
        held.Should().Throw<IOException>();
    }
}
