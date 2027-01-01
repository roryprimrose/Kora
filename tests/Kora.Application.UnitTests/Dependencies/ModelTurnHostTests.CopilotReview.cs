using System.Diagnostics.Metrics;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Core.Auditing;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    [Fact]
    public void First_post_intervals_require_the_original_live_request_not_the_handler_thread()
    {
        using var f = new Fixture();
        using var measurements = new MeterListener();
        var samples = new List<(object? Stage, object? Outcome, double Milliseconds)>();
        measurements.SetMeasurementEventCallback<double>((_, value, tags, _) =>
            samples.Add((tags[0].Value, tags[1].Value, value)));
        using var root = f.Root();
        ModelDispatchTiming.BeginCopilotSend(f.Time).Should().BeNull();
        measurements.EnableMeasurementEvents(ModelDispatchTiming.Instrument);
        var restore = HostActivity.CaptureContinuation(HostActivityLayer.Windows, HostOperation.Runtime);
        f.Time.Timestamp = 0;
        var sent = ModelDispatchTiming.BeginCopilotSend(f.Time)!;
        root.Dispose();
        ModelDispatchTiming.BeginCopilotSend(f.Time).Should().BeNull();
        f.Time.Timestamp = 3 * TimeSpan.TicksPerMillisecond;
        var entry = sent.EnterHandler();
        entry.RecordToReview();
        using (var unrelated = HostActivity.BeginRoot(f.Request with { }, HostActivityLayer.Windows, HostOperation.Runtime))
        {
            entry.RecordToReview();
        }
        samples.Should().BeEmpty();
        using var callback = restore();
        f.Time.Timestamp = 8 * TimeSpan.TicksPerMillisecond;
        entry.RecordToReview();
        callback.Complete(HostOperationOutcome.Completed);
        entry.RecordToReview();
        ModelDispatchTiming.BeginCopilotSend(f.Time).Should().BeNull();
        samples.Should().Equal(("CopilotSdkSendToHandlerEntry", "Completed", 3d),
            ("CopilotHandlerEntryToReview", "Completed", 5d));
    }

    [Fact]
    public void Dispatch_measurements_reject_unknown_stages_and_require_host_correlation()
    {
        using var measurements = new MeterListener();
        var outcomes = new List<object?>();
        measurements.SetMeasurementEventCallback<double>((_, _, tags, _) => outcomes.Add(tags[1].Value));
        measurements.EnableMeasurementEvents(ModelDispatchTiming.Instrument);
        var invalid = () => ModelDispatchTiming.Begin((ModelDispatchStage)(-1), Token);
        invalid.Should().Throw<ArgumentOutOfRangeException>();
        using (var unbound = ModelDispatchTiming.Begin(ModelDispatchStage.CopilotSource, Token))
        { unbound?.Complete(); }
        outcomes.Should().BeEmpty();

        using var f = new Fixture();
        using var root = f.Root();
        using var cancellation = new CancellationTokenSource();
        using (ModelDispatchTiming.Begin(ModelDispatchStage.CopilotSource, cancellation.Token))
        { cancellation.Cancel(); }
        outcomes.Should().Equal("Cancelled");
    }

    [Theory]
    [InlineData(SessionPermissionLevel.ReviewAll, false)]
    [InlineData(SessionPermissionLevel.ApproveAll, false)]
    [InlineData(SessionPermissionLevel.ReviewAll, true)]
    public async Task Copilot_timing_separates_source_policy_permission_and_audit_without_request_labels(
        SessionPermissionLevel level, bool revoke)
    {
        using var f = new Fixture();
        using var root = f.Root();
        f.Time.Timestamp = 0;
        var reviewing = false;
        var permissions = new AutomaticPermissionStore(SessionPermissionPolicy.Default(f.Session) with { Level = level })
        {
            AfterRead = () => f.Time.Timestamp += 5 * TimeSpan.TicksPerMillisecond,
        };
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time, permissions));
        var turn = (await host.AdmitCopilotHistoryAsync(f.Context(text: "private prompt"), _ =>
        {
            f.Time.Timestamp += 3 * TimeSpan.TicksPerMillisecond;
            return ValueTask.FromResult(!revoke || !reviewing);
        }, Token)).Turn!;
        var samples = new List<(double Duration, KeyValuePair<string, object?>[] Tags, HostRequest? Request)>();
        using var measurements = new MeterListener();
        measurements.SetMeasurementEventCallback<double>((_, duration, tags, _) =>
            samples.Add((duration, tags.ToArray(), HostActivity.Current?.Request)));
        measurements.EnableMeasurementEvents(ModelDispatchTiming.Instrument);
        f.OnAudit = entry =>
        {
            if (entry.ActionId is not "model.copilot.transmission") { return; }
            reviewing = entry.Outcome == SecurityAuditOutcome.Requested;
            if (reviewing)
            {
                f.OnRead = () =>
                {
                    f.OnRead = null;
                    f.Time.Timestamp += 4 * TimeSpan.TicksPerMillisecond;
                };
            }
            f.Time.Timestamp += 7 * TimeSpan.TicksPerMillisecond;
        };

        var result = await host.RunAsync(turn, Token);

        result.Outcome.Should().Be(revoke ? ModelTurnOutcome.DeniedEgress : ModelTurnOutcome.Succeeded);
        runtime.Transmissions.Should().Be(revoke ? 0 : 1);
        foreach (var sample in samples)
        {
            sample.Request.Should().BeSameAs(f.Request);
            sample.Tags.Select(tag => tag.Key).Should().Equal("stage", "outcome");
        }
        var stages = samples.Select(sample => ((string)sample.Tags[0].Value!, (string)sample.Tags[1].Value!, sample.Duration)).ToArray();
        stages.Should().Contain(("CopilotSource", revoke ? "Failed" : "Completed", 3d));
        stages.Should().Contain(("CopilotHostPolicy", "Completed", 4d));
        stages.Should().Contain(("CopilotAuditWrite", "Completed", 7d));
        if (level == SessionPermissionLevel.ApproveAll) { stages.Should().Contain(("CopilotAuditWrite", "Completed", 0d)); }
        if (!revoke) { stages.Should().Contain(("CopilotPermissionRead", "Completed", 5d)); }
    }

    [Theory]
    [InlineData(SessionPermissionLevel.ReviewAll, 0)]
    [InlineData(SessionPermissionLevel.ApproveAll, 0)]
    [InlineData(SessionPermissionLevel.ReviewAll, 2)]
    [InlineData(SessionPermissionLevel.ModelReview, 3)]
    public async Task Copilot_rechecks_sources_that_can_change_during_the_host_reads_after_policy(
        SessionPermissionLevel level, int changeAfterSource)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var checking = false;
        var sourceCurrent = true;
        var sources = 0;
        var policyRead = false;
        var permissions = new AutomaticPermissionStore(SessionPermissionPolicy.Default(f.Session) with { Level = level })
        {
            AfterRead = () => policyRead = true,
        };
        var runtime = new HostedRuntime();
        var host = f.CopilotProfiles(runtime, new(f, f.Time, permissions));
        var turn = (await host.AdmitCopilotHistoryAsync(f.Context(), _ =>
        {
            if (!checking) { return ValueTask.FromResult(true); }
            var observed = sourceCurrent;
            sourceCurrent = true;
            if (++sources == changeAfterSource)
            {
                policyRead.Should().BeTrue();
                f.BeforeTaskRead = async () =>
                {
                    f.BeforeTaskRead = null;
                    await Task.Yield();
                    sourceCurrent = false;
                };
            }
            return ValueTask.FromResult(observed);
        }, Token)).Turn!;
        var outcomes = new List<SecurityAuditOutcome>();
        f.OnAudit = audit =>
        {
            if (!string.Equals(audit.ActionId, "model.copilot.transmission", StringComparison.Ordinal)) { return; }
            runtime.Transmissions.Should().Be(0);
            checking = audit.Outcome == SecurityAuditOutcome.Requested;
            outcomes.Add(audit.Outcome);
        };

        var result = await host.RunAsync(turn, Token);

        var allowed = changeAfterSource == 0;
        TestContext.Current.TestOutputHelper!.WriteLine("Source observations during final review: {0}", sources);
        policyRead.Should().BeTrue();
        sourceCurrent.Should().BeTrue();
        outcomes.Should().Equal(SecurityAuditOutcome.Requested,
            allowed ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied);
        permissions.Audits.Should().HaveCount(level == SessionPermissionLevel.ApproveAll ? 1 : 0);
        result.Outcome.Should().Be(allowed ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.DeniedEgress);
        runtime.Transmissions.Should().Be(allowed ? 1 : 0);
        if (!allowed) { result.Response.Should().BeNull(); }
        host.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("stopped")]
    [InlineData("completed")]
    [InlineData("foreign")]
    [InlineData("system")]
    [InlineData("future")]
    [InlineData("expired")]
    [InlineData("service")]
    [InlineData("revision")]
    public void Preparation_rejects_stale_foreign_or_nonuser_authority(string fault)
    {
        using var f = new Fixture(fault is "system" ? RequestOrigin.HostSystem : RequestOrigin.LocalUi);
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var context = fault is "foreign" ? f.Context(HostRequest.Create(RequestOrigin.LocalUi)) : f.Context();
        var profile = Profile(ProviderService.Copilot);
        if (fault is "stopped") { root.Activity!.Stop(); }
        if (fault is "completed") { root.Complete(HostOperationOutcome.Completed); }
        if (fault is "future") { f.Time.Now = DateTimeOffset.UnixEpoch.AddMinutes(-1); }
        if (fault is "expired") { f.Time.Now = DateTimeOffset.UnixEpoch.AddMinutes(1); }
        if (fault is "service") { profile = profile with { Service = ProviderService.Local }; }
        if (fault is "revision") { profile = profile with { CatalogueRevision = default }; }
        var prepare = () => reviews.PrepareTurn(context, profile);
        prepare.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("profile")]
    [InlineData("request")]
    [InlineData("current")]
    [InlineData("cancel")]
    [InlineData("current-throws")]
    [InlineData("unrelated-cancel")]
    [InlineData("revoked-after")]
    [InlineData("current-after")]
    public async Task Final_admission_failure_has_a_typed_terminal_audit_and_never_admits_bytes(string fault)
    {
        using var f = new Fixture();
        using var root = f.Root();
        var reviews = new HostedTransmissionReviewService(f, f.Time);
        var authorization = reviews.PrepareTurn(f.Context(), Profile(ProviderService.Copilot));
        if (fault is "owner") { authorization = new(new(f, f.Time), root, f.Context(), authorization.Profile); }
        var transmission = new CopilotTransmission(
            new(new(Guid.NewGuid()), fault is "request" ? HostRequest.Create(RequestOrigin.LocalUi) : f.Request,
                ModelProviderSelection.CopilotCandidate),
            fault is "profile" ? authorization.Profile with { Account = new("foreign") } : authorization.Profile,
            new("https://api.githubcopilot.com/chat/completions"), new byte[] { 1 });
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var checks = 0;
        ValueTask<bool> Current(CancellationToken _)
        {
            checks++;
            if (fault is "current-throws") { throw new IOException("synthetic current-host failure"); }
            if (fault is "unrelated-cancel") { throw new OperationCanceledException("synthetic unrelated cancellation"); }
            if (fault is "revoked-after") { root.Complete(HostOperationOutcome.Failed); }
            return ValueTask.FromResult(checks != (fault is "current" ? 1 : fault is "current-after" ? 2 : -1));
        }
        if (fault is "cancel") { await cancellation.CancelAsync(); }
        var run = () => reviews.ReviewAsync(authorization, transmission, Current, cancellation.Token).AsTask();
        if (fault is "cancel" or "unrelated-cancel") { await run.Should().ThrowAsync<OperationCanceledException>(); }
        else if (fault is "current-throws") { await run.Should().ThrowAsync<IOException>(); }
        else { (await run()).Should().BeFalse(); }
        f.Audits.Last().Outcome.Should().Be(fault is "cancel" ? SecurityAuditOutcome.Cancelled
            : fault is "current-throws" or "unrelated-cancel" ? SecurityAuditOutcome.Unknown : SecurityAuditOutcome.Denied);
        f.Audits.Last().ReasonCode.Should().BeNull();
    }
}