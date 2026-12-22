using System.Diagnostics.Metrics;
using AwesomeAssertions;
using Kora.Application.Auditing;
using Kora.Application.Diagnostics;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Diagnostics;

public sealed partial class IndependentEvidenceLoggerProviderTests
{
    [Fact]
    public async Task Delivery_notification_precedes_required_gap_completion_and_disposal_removes_the_faulted_listener()
    {
        using var copy = new Sink("copy");
        using var projection = new Sink("projection", blocked: true);
        var provider = Create(copy, projection);
        IOException closed;
        Exception? shutdown;
        try
        {
            await FaultLastGapAfterDelivery(provider, copy, projection);
            EvidenceGap? attemptedGap = null;
            copy.BeforeGapReport = gap => attemptedGap = gap;
            var complete = CompleteActivity;
            complete.Should().NotThrow();
            var log = () => Log(provider.CreateLogger("closed-capture"), 0);
            closed = log.Should().Throw<IOException>().WithMessage("*durable admission is closed*").Which;
            await FluentActions.Awaiting(() => provider.FlushAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<IOException>();
            copy.Activities.Should().BeEmpty();
            (attemptedGap?.Sink).Should().Be("activity.capture");
            copy.Gaps.Should().NotContain(gap => gap.Sink == "activity.capture",
                "the failed reporter must not claim a durable gap");
        }
        finally
        {
            copy.Release.Set();
            projection.Release.Set();
            shutdown = await Record.ExceptionAsync(() => provider.DisposeAsync().AsTask());
        }
        var joined = shutdown.Should().BeOfType<IOException>().Which.InnerException.Should().BeOfType<AggregateException>()
            .Which.InnerExceptions;
        joined.Should().HaveCount(2);
        var retained = joined[1].Should().BeSameAs(closed.InnerException).And.BeOfType<IOException>().Which;
        var writerFailure = joined[0].Should().BeOfType<IOException>().Which.InnerException.Should().BeOfType<IOException>().Which;
        var injected = writerFailure.InnerException.Should().BeOfType<AggregateException>()
            .Which.InnerExceptions.Should().ContainSingle().Which.Should().BeOfType<IOException>().Which;
        injected.InnerException.Should().BeNull();
        var captureErrors = retained.InnerException.Should().BeOfType<AggregateException>().Which.InnerExceptions;
        captureErrors.Should().HaveCount(2);
        captureErrors[0].Should().BeOfType<IOException>().Which.InnerException.Should().BeSameAs(writerFailure);
        captureErrors[1].Should().BeOfType<IOException>().Which.InnerException.Should().BeNull();
        using var freshCopy = new Sink("fresh-copy");
        using var freshProjection = new Sink("fresh-projection");
        await using var fresh = Create(freshCopy, freshProjection);
        CompleteActivity();
        await fresh.FlushAsync(TestContext.Current.CancellationToken);
        freshCopy.Activities.Should().ContainSingle();
        freshProjection.Activities.Should().ContainSingle();
    }

    [Fact]
    public async Task Faulted_listener_does_not_abort_activity_completion_but_keeps_required_audit_closed()
    {
        using var copy = new Sink("copy");
        using var projection = new Sink("projection", blocked: true);
        var provider = Create(copy, projection);
        try
        {
            await FaultLastGapAfterDelivery(provider, copy, projection);
            var complete = CompleteActivity;
            complete.Should().NotThrow();
            var state = new TrustedAuditState(new(Guid.NewGuid(), SecurityAuditCategory.SecurityApproval,
                "fixture.approve", SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser, "fixture.target"));
            var audit = () => provider.CreateLogger("closed-audit").Log(LogLevel.Information, new EventId(1),
                state, null, static (_, _) => "unused");
            audit.Should().Throw<IOException>().WithMessage("*durable admission is closed*");
            copy.Audits.Should().BeEmpty();
            projection.Audits.Should().BeEmpty();
        }
        finally
        {
            copy.Release.Set();
            projection.Release.Set();
            await FluentActions.Awaiting(() => provider.DisposeAsync().AsTask()).Should().ThrowAsync<IOException>();
        }
    }

    private static async Task FaultLastGapAfterDelivery(EvidenceLoggerProvider provider, Sink copy, Sink projection)
    {
        var entered = new TaskCompletionSource<EvidenceGap>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        copy.BeforeGapReport = gap =>
        {
            if (copy.Diagnostics.Count != 1025) { return; }
            entered.TrySetResult(gap);
            release.Wait(TestContext.Current.CancellationToken);
        };
        try
        {
            var logger = provider.CreateLogger("gap-race");
            for (var index = 0; index <= 1024; index++)
            {
                Log(logger, index);
                if (index == 0) { await projection.Started.Task.WaitAsync(Deadline, TestContext.Current.CancellationToken); }
                await copy.NextDeliveryAsync();
            }
            var gap = await entered.Task.WaitAsync(Deadline, TestContext.Current.CancellationToken);
            gap.Reason.Should().Be(EvidenceGapReason.MissingHostContext);
            copy.Diagnostics.Should().HaveCount(1025);
            copy.Gaps.Should().HaveCount(1024);
            copy.FailGaps = true;
        }
        finally { release.Set(); }
        projection.Release.Set();
        await FluentActions.Awaiting(() => provider.FlushAsync(TestContext.Current.CancellationToken))
            .Should().ThrowAsync<IOException>();
        copy.BeforeGapReport = null;
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void Application_timing_rejects_unregistered_phases_before_metric_callbacks(int value)
    {
        var measurements = 0;
        using var timing = new MeterListener();
        var instrument = PresenceSwitchTiming.Instrument;
        timing.InstrumentPublished = (published, observer) =>
        {
            if (ReferenceEquals(published, instrument)) { observer.EnableMeasurementEvents(published); }
        };
        timing.SetMeasurementEventCallback<long>((_, _, _, _) => Interlocked.Increment(ref measurements));
        timing.Start();
        var mark = () => PresenceSwitchTiming.Mark((PresenceSwitchPhase)value);
        mark.Should().Throw<ArgumentOutOfRangeException>();
        Volatile.Read(ref measurements).Should().Be(0);
    }

    [Fact]
    public async Task A_flush_barrier_consumes_queue_capacity_without_consuming_a_record_slot()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        await using var writer = new BufferedEvidenceWriter();
        var delivered = 0;
        Task flushing = Task.CompletedTask;
        try
        {
            writer.Enqueue(() =>
            {
                entered.SetResult();
                release.Wait(TestContext.Current.CancellationToken);
                Interlocked.Increment(ref delivered);
            });
            await entered.Task.WaitAsync(Deadline, TestContext.Current.CancellationToken);
            for (var index = 0; index < 1023; index++)
            {
                writer.TryEnqueue(() => Interlocked.Increment(ref delivered)).Should().BeTrue();
            }
            flushing = writer.FlushAsync(TestContext.Current.CancellationToken);
            writer.TryEnqueue(() => Interlocked.Increment(ref delivered)).Should().BeFalse();
            writer.RequireHealthy();
        }
        finally { release.Set(); }
        await flushing.WaitAsync(Deadline, TestContext.Current.CancellationToken);
        Volatile.Read(ref delivered).Should().Be(1024);
    }

    [Fact]
    public async Task Closed_writer_rejects_records_and_flush_barriers_without_accepting_work()
    {
        var writer = new BufferedEvidenceWriter();
        await writer.DisposeAsync();
        var enqueue = () => writer.TryEnqueue(static () => throw new InvalidOperationException("Must not run."));
        enqueue.Should().Throw<IOException>().WithMessage("*closed*");
        var flush = () => writer.FlushAsync(TestContext.Current.CancellationToken);
        await flush.Should().ThrowAsync<IOException>().WithMessage("*closed*barrier*");
        var batch = () => writer.TryEnqueue(new LifecyclePrepared());
        batch.Should().Throw<InvalidOperationException>().WithMessage("*does not support*");
    }

    [Fact]
    public void Delivery_gate_retains_nested_ownership_and_rejects_a_duplicate_exit()
    {
        var gate = new EvidenceDeliveryGate();
        var outer = gate.Enter(required: false);
        using (gate.Enter(required: true))
        {
            using (gate.Enter(required: false)) { gate.WaitingRequired.Should().Be(0); }
        }
        outer.Dispose();
        var duplicate = outer.Dispose;
        duplicate.Should().Throw<SynchronizationLockException>();
        using var fresh = gate.Enter(required: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unavailable_projection_preparation_keeps_the_required_copy_and_explicit_gap(bool activities)
    {
        using var copy = new Sink("copy");
        using var projection = new Sink("projection") { PreparationFailure = new DiagnosticRetentionUnavailableException() };
        await using var provider = Create(copy, projection);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        if (activities) { CompleteActivity(); }
        else { Log(provider.CreateLogger("unavailable-preparation"), 0); }
        await provider.FlushAsync(TestContext.Current.CancellationToken);
        copy.Identities().Should().ContainSingle();
        projection.Identities().Should().BeEmpty();
        copy.Gaps.Should().ContainSingle().Which.EvidenceId.Should().Be(copy.Identities()[0]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Projection_batches_distinguish_unavailable_policy_from_storage_and_gap_failures(
        bool storageFailure, bool gapFailure)
    {
        using var copy = new Sink("copy") { FailGaps = gapFailure };
        using var storage = new Sink("projection");
        var projection = new BatchedSink(storage)
        {
            BatchFailure = storageFailure ? new StorageAdmissionException() : new DiagnosticRetentionUnavailableException(),
        };
        var provider = new EvidenceLoggerProvider([copy, projection], copy,
            bufferDiagnostics: true, requiredOrdinaryCopy: copy);
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        Log(provider.CreateLogger("unavailable-batch"), 0);
        var dispose = async () => await provider.DisposeAsync();
        if (storageFailure || gapFailure) { await dispose.Should().ThrowAsync<IOException>(); }
        else { await dispose(); }
        copy.Diagnostics.Should().ContainSingle();
        storage.Diagnostics.Should().BeEmpty();
        if (!gapFailure)
        {
            copy.Gaps.Should().ContainSingle().Which.Reason.Should().Be(storageFailure
                ? EvidenceGapReason.StorageNotAdmitted : EvidenceGapReason.SinkFailure);
        }
    }

    [Fact]
    public async Task Timed_renderer_audit_with_strict_sinks_does_not_claim_independent_lane_phases()
    {
        var phases = new List<PresenceSwitchPhase>();
        using var timing = new MeterListener();
        var instrument = PresenceSwitchTiming.Instrument;
        timing.InstrumentPublished = (published, observer) =>
        {
            if (ReferenceEquals(published, instrument)) { observer.EnableMeasurementEvents(published); }
        };
        timing.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            if (tags[0].Value is PresenceSwitchPhase phase) { phases.Add(phase); }
        });
        timing.Start();
        using var copy = new Sink("copy");
        using var projection = new Sink("projection");
        await using var provider = new EvidenceLoggerProvider([copy, projection], copy);
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        var audit = new SecurityAuditEvent(Guid.NewGuid(), SecurityAuditCategory.ConfigurationWrite,
            AppearanceOptionRegistry.Get(AppearanceOption.NativePresenceRenderer).AuditAction,
            SecurityAuditOutcome.Requested, SecurityAuditInitiator.LocalUser, "preferences.device-local");
        await new LoggerSecurityAuditLog(factory.CreateLogger<LoggerSecurityAuditLog>())
            .WriteAsync(audit, TestContext.Current.CancellationToken);
        copy.Audits.Should().ContainSingle();
        projection.Audits.Should().ContainSingle();
        phases.Should().BeEmpty();
    }

    private sealed class LifecyclePrepared : IPreparedEvidenceWrite
    {
        public HostId<EvidenceIdentity> EvidenceId { get; } = new(Guid.NewGuid());
        public void Write() => throw new InvalidOperationException("Unsupported batches must never execute.");
    }
}
