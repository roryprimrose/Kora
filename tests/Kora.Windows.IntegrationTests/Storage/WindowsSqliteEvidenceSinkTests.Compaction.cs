using AwesomeAssertions;

using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteEvidenceSinkTests
{
    [WindowsFact]
    public void At_capacity_a_pair_that_cannot_fit_is_left_intact_and_the_next_pair_is_compacted()
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var token = TestContext.Current.CancellationToken;
        var clock = new CompactionClock();
        using var host = HostActivity.BeginRoot(Request(), HostActivityLayer.Application, HostOperation.Request);
        var legacy = new WindowsSqliteEvidenceSink(paths, timeProvider: clock);
        var seed = Diagnostic(host);
        legacy.WriteDiagnostic(seed);
        SeedDiagnosticHistory(paths, seed, 512);
        legacy.ReadSegmentState(token).Pages.Should().BeGreaterThan(64);
        var legacyBytes = File.ReadAllBytes(DatabasePath(paths));
        using var store = new WindowsSegmentedEvidenceSink(paths, null, clock, null, null,
            maximumPages: 64, rotationPages: 1, maximumSegments: 4);
        store.Initialize();
        store.WriteDiagnostic(Diagnostic(host));
        store.WriteDiagnostic(Diagnostic(host));

        store.WriteDiagnostic(Diagnostic(host));

        store.ReadSegments(set => set.Segments.Select(view => view.Id).ToArray(), token)
            .Should().HaveCount(4).And.Contain("legacy-v1");
        File.ReadAllBytes(DatabasePath(paths)).Should().Equal(legacyBytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Interrupted_compaction_recovers_the_committed_inventory_and_every_retained_row(bool published)
    {
        using var paths = new OwnedStorageFixture();
        using var listener = Listen();
        var token = TestContext.Current.CancellationToken;
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var inspectionRequest = new HostRequest(new(Guid.NewGuid()), request.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var audit = Audit();
        var clock = new CompactionClock();
        var policy = new AuditRetentionPolicy();
        policy.Activate(new AuditRetentionDays(30));
        var legacy = new WindowsSqliteEvidenceSink(paths, timeProvider: clock, auditPolicy: policy);
        using (var host = HostActivity.BeginAudit(request, audit))
        {
            legacy.WriteAudit(new(Diagnostic(host), audit));
            legacy.WriteDiagnostic(Diagnostic(host));
        }
        clock.Now = clock.Now.AddDays(30);
        policy.Activate(new AuditRetentionDays(365));
        var retainedAudit = new List<HostId<EvidenceIdentity>>();
        using (var host = HostActivity.BeginAudit(request, audit))
        {
            var envelope = Diagnostic(host);
            legacy.WriteAudit(new(envelope, audit));
            retainedAudit.Add(envelope.EvidenceId);
        }
        var span = new HostId<EvidenceIdentity>(Guid.NewGuid());
        using (var parent = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        using (var child = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Evidence))
        {
            var cause = TraceSnapshot.Capture(parent.Activity)!;
            legacy.WriteActivity(new(span, TraceSnapshot.Capture(child.Activity)!, request, clock.Now, clock.Now,
                HostOperationOutcome.Completed, [new(cause.TraceId, cause.SpanId)]));
        }
        var query = new EvidenceQuery { SessionId = request.SessionId };
        var checkpoint = published ? WindowsSegmentedEvidenceSink.CompactionPhase.AfterPublication
            : WindowsSegmentedEvidenceSink.CompactionPhase.BeforePublication;
        EvidenceSnapshot before;
        DiagnosticEnvelope envelopeToDeliver;
        using (var store = CreateStore(phase =>
        {
            if (phase == checkpoint) { throw new IOException("Simulated compaction interruption."); }
        }))
        {
            store.Initialize();
            using (var host = HostActivity.BeginAudit(request, audit))
            {
                var envelope = Diagnostic(host);
                store.WriteAudit(new(envelope, audit));
                retainedAudit.Add(envelope.EvidenceId);
            }
            using (HostActivity.BeginRoot(inspectionRequest, HostActivityLayer.Application, HostOperation.Request))
            {
                var reader = new WindowsSegmentedEvidenceReader(store);
                var initial = await reader.ReadAsync(query, null, inspectionRequest, clock.Now, token);
                initial.Candidates.Should().HaveCount(6);
                before = initial.Snapshot;
            }
            using var producer = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            envelopeToDeliver = Diagnostic(producer);
            var interrupted = () => store.WriteDiagnostic(envelopeToDeliver);
            interrupted.Should().Throw<IOException>().WithInnerException<IOException>()
                .WithMessage("Simulated compaction interruption.");
        }

        using (var recovered = CreateStore())
        {
            recovered.Initialize();
            using (HostActivity.BeginRoot(inspectionRequest, HostActivityLayer.Application, HostOperation.Request))
            {
                var reader = new WindowsSegmentedEvidenceReader(recovered);
                var snapshot = () => reader.ReadAsync(query, new(before, null), inspectionRequest, clock.Now, token).AsTask();
                if (published)
                {
                    await snapshot.Should().ThrowAsync<InvalidDataException>();
                }
                else
                {
                    (await snapshot()).Candidates.Should().HaveCount(6);
                }
                var admitted = (await reader.ReadAsync(query, null, inspectionRequest, clock.Now, token)).Candidates;
                admitted.Should().HaveCount(published ? 4 : 6);
                admitted.Should().NotContain(item => item.Record.Reference.Id == envelopeToDeliver.EvidenceId);
            }
            using var producer = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            envelopeToDeliver = Diagnostic(producer);
            recovered.WriteDiagnostic(envelopeToDeliver);
        }

        using var reopened = CreateStore();
        reopened.Initialize();
        using var inspection = HostActivity.BeginRoot(inspectionRequest, HostActivityLayer.Application, HostOperation.Request);
        var final = await new WindowsSegmentedEvidenceReader(reopened).ReadAsync(query, null, inspectionRequest, clock.Now, token);
        final.HasMore.Should().BeFalse();
        var records = final.Candidates.Select(item => item.Record).ToArray();
        records.Select(item => item.Reference).Should().BeEquivalentTo(new EvidenceReference[]
        {
            new EvidenceReference(EvidenceSource.Audit, retainedAudit[0]),
            new EvidenceReference(EvidenceSource.Audit, retainedAudit[1]),
            new EvidenceReference(EvidenceSource.Span, span),
            new EvidenceReference(EvidenceSource.Link, span, 0),
            new EvidenceReference(EvidenceSource.Log, envelopeToDeliver.EvidenceId),
        });
        records.Where(item => item.AuditSequence.HasValue).OrderBy(item => item.AuditSequence)
            .Select(item => (item.Reference.Id, item.AuditSequence))
            .Should().Equal((retainedAudit[0], 1L), (retainedAudit[1], 2L));
        records.Where(item => item.AuditSequence.HasValue)
            .Should().OnlyContain(item => item.DueUtc == clock.Now.AddDays(365));
        File.Exists(DatabasePath(paths)).Should().BeFalse("legacy originals retire only after publication");

        WindowsSegmentedEvidenceSink CreateStore(Action<WindowsSegmentedEvidenceSink.CompactionPhase>? interrupt = null) =>
            new(paths, null, clock, null, policy, maximumPages: 256, rotationPages: 1,
                maximumSegments: 3, compactionCheckpoint: interrupt);
    }

    private sealed class CompactionClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 8, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
