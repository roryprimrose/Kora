using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Communication;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Neovolve.Logging.Xunit;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class AssistantNameConfigurationServiceTests(ITestOutputHelper output)
    : LoggingTestsBase<AssistantNameConfigurationService>(output)
{
    [Theory]
    [InlineData("call yourself ", RequestOrigin.LocalUi, SecurityAuditInitiator.TypedCommand)]
    [InlineData("change your name to ", RequestOrigin.ActivatedVoice, SecurityAuditInitiator.VoiceCommand)]
    public async Task Natural_proposals_preserve_original_request_and_delegate_normalization_and_audit(
        string prefix, RequestOrigin origin, SecurityAuditInitiator initiator)
    {
        using var fixture = new Fixture();
        var request = HostRequest.Create(origin);
        using var host = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var command = AssistantNameCommand.Parse("Kora, " + prefix + "  ノヴァ\tPrImE  ", "Kora")!;
        command.Value.Should().Be("  ノヴァ\tPrImE  ");
        var proposal = fixture.Service.Propose(command.Value!, fixture.Service.Get().Revision,
            fixture.Policy.Current.Revision, origin, initiator);
        proposal.Request.Should().Be(request);
        proposal.Value.Should().Be(command.Value);
        var result = await fixture.ApplyAsync(proposal);
        result.Succeeded.Should().BeTrue();
        result.State.Name.Should().Be("ノヴァ PrImE");
        fixture.Retirements.Should().Be(1);
        fixture.Preferences.Writes.Should().Be(1);
        fixture.Audit.Events.Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
        fixture.Audit.Events.Should().OnlyContain(item => item.Initiator == initiator
            && item.ActionId == AssistantNameOption.AuditAction);
    }

    [Fact]
    public async Task Defaults_legacy_normalization_reset_and_notifications_preserve_provenance()
    {
        using var fixture = new Fixture();
        var initial = fixture.Service.Get();
        initial.Name.Should().Be("Kora");
        initial.IsSaved.Should().BeFalse();
        initial.IsAvailable.Should().BeTrue();
        fixture.Service.DisplayName.Should().Be("Kora");
        fixture.Service.Reload();
        fixture.Service.Get().Should().Be(initial);
        var notifications = 0;
        fixture.Service.Changed += (_, _) => notifications++;
        var proposal = fixture.Propose("  ノヴァ\tPrime ");
        proposal.Value.Should().Be("  ノヴァ\tPrime ");
        proposal.Revision.Should().Be(initial.Revision);
        proposal.CallRevision.Should().Be(0);
        proposal.Origin.Should().Be(RequestOrigin.LocalUi);
        proposal.Initiator.Should().Be(SecurityAuditInitiator.TypedCommand);
        var result = await fixture.ApplyAsync(proposal);
        result.Succeeded.Should().BeTrue();
        result.Changed.Should().BeTrue();
        result.State.Name.Should().Be("ノヴァ Prime");
        result.State.IsSaved.Should().BeTrue();
        fixture.Service.DisplayName.Should().Be("ノヴァ Prime");
        fixture.Preferences.Name.Should().Be("ノヴァ Prime");
        using var restarted = fixture.CreateService();
        restarted.Get().Name.Should().Be("ノヴァ Prime");
        (await fixture.ApplyAsync(fixture.Propose("ノヴァ Prime"))).Changed.Should().BeFalse();
        fixture.Audit.Events.Last().ReasonCode.Should().Be("no-change");
        var reset = fixture.Service.ProposeReset(fixture.Service.Get().Revision, 0,
            RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser);
        (await fixture.ApplyAsync(reset)).State.Name.Should().Be("Kora");
        notifications.Should().Be(2);
        fixture.Retirements.Should().Be(2);
        fixture.Preferences.Writes.Should().Be(2);
        fixture.Audit.Events.Chunk(2).Should().OnlyContain(pair =>
            pair[0].CorrelationId == pair[1].CorrelationId && pair[0].Outcome == SecurityAuditOutcome.Requested);
        fixture.Service.Reload();
        notifications.Should().Be(2);
    }

    [Fact]
    public async Task Existing_exact_limits_and_Unicode_semantics_are_not_reinterpreted()
    {
        using var fixture = new Fixture();
        var at = new string('é', AssistantNameRules.MaximumLength);
        (await fixture.ApplyAsync(fixture.Propose(" \t" + at + " "))).Succeeded.Should().BeTrue();
        foreach (var invalid in new[] { at + "é", "one two three four", "e\u0301", "😀", "!!!", "---", "", " ", "Supported Commands" })
        {
            var result = await fixture.ApplyAsync(fixture.Propose(invalid));
            result.Succeeded.Should().BeFalse();
            result.Reason.Should().Be("invalid-name");
            result.Error.Should().NotBeNullOrEmpty();
            result.Error.Should().Contain(FormattableString.Invariant($"{AssistantNameRules.MaximumLength} characters"))
                .And.Contain(FormattableString.Invariant($"{AssistantNameRules.MaximumWordCount} words"))
                .And.Contain("built-in command")
                .And.NotContain("Parameter").And.NotContain("Actual value");
            result.State.Name.Should().Be(at);
        }
        fixture.Preferences.Writes.Should().Be(1);
        (await fixture.ApplyAsync(fixture.Propose("one two three"))).Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Invalid_saved_state_is_unavailable_and_explicit_reset_recovers(int failure)
    {
        using var fixture = new Fixture(Logger);
        fixture.Preferences.Name = failure == 0 ? "Supported Commands" : "Nova";
        fixture.Preferences.LoadFailure = failure switch
        {
            1 => new InvalidDataException("unknown format"),
            2 => new IOException("disk"),
            3 => new UnauthorizedAccessException("access"),
            4 => new ArgumentException("invalid domain"),
            _ => null,
        };
        fixture.Service.Get().IsAvailable.Should().BeFalse();
        fixture.Service.Reload();
        var bad = fixture.Service.Get();
        bad.Name.Should().BeNull();
        bad.IsAvailable.Should().BeFalse();
        bad.IsSaved.Should().BeTrue();
        bad.Recovery.Should().Contain("set or reset Assistant name");
        fixture.Service.DisplayName.Should().Be("Kora");
        fixture.Preferences.Writes.Should().Be(0);
        var result = await fixture.ApplyAsync(fixture.Service.ProposeReset(bad.Revision, 0,
            RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser));
        result.Succeeded.Should().BeTrue();
        result.State.Name.Should().Be("Kora");
        fixture.Service.DisplayName.Should().Be("Kora");
        result.State.Revision.Should().BeGreaterThan(bad.Revision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_storage_keeps_prior_revision_and_truthful_terminal_outcome(bool access)
    {
        using var fixture = new Fixture(Logger);
        var proposal = fixture.Propose("Nova");
        var before = fixture.Service.Get();
        fixture.Preferences.SaveFailure = access ? new UnauthorizedAccessException("denied") : new IOException("disk");
        var result = await fixture.ApplyAsync(proposal);
        result.Succeeded.Should().BeFalse();
        result.State.Should().Be(before);
        result.Reason.Should().Be(access ? "access-denied" : "io-error");
        fixture.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Failed);
        fixture.Retirements.Should().Be(1);
    }

    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice, SecurityAuditInitiator.TypedCommand, CallState.Active, false)]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.VoiceCommand, CallState.Unknown, false)]
    [InlineData(RequestOrigin.ActivatedVoice, SecurityAuditInitiator.VoiceCommand, CallState.Clear, true)]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser, CallState.Unknown, true)]
    [InlineData(RequestOrigin.HostSystem, SecurityAuditInitiator.LocalUser, CallState.Clear, false)]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.ModelSuggestion, CallState.Clear, false)]
    [InlineData(RequestOrigin.LocalUi, SecurityAuditInitiator.System, CallState.Clear, false)]
    public async Task All_mutations_revalidate_original_origin_and_call_policy(
        RequestOrigin origin, SecurityAuditInitiator initiator, CallState call, bool allowed)
    {
        using var fixture = new Fixture();
        fixture.Automatic.Set(call);
        var proposal = fixture.Service.Propose("Nova", fixture.Service.Get().Revision,
            fixture.Policy.Current.Revision, origin, initiator);
        (await fixture.ApplyAsync(proposal)).Succeeded.Should().Be(allowed);
        fixture.Preferences.Writes.Should().Be(allowed ? 1 : 0);
    }

    [Fact]
    public async Task Revision_ownership_host_and_call_races_never_save()
    {
        using var fixture = new Fixture();
        var stale = fixture.Propose("Nova");
        await fixture.ApplyAsync(fixture.Propose("Atlas"));
        (await fixture.ApplyAsync(stale)).Reason.Should().Be("stale");
        using var foreign = fixture.CreateService();
        var other = foreign.Propose("Nova", 0, 0, RequestOrigin.LocalUi, SecurityAuditInitiator.LocalUser);
        var wrong = () => fixture.ApplyAsync(other);
        await wrong.Should().ThrowAsync<ArgumentException>();
        var nullProposal = () => fixture.ApplyAsync(null!);
        await nullProposal.Should().ThrowAsync<ArgumentNullException>();
        var invalidInitiator = () => fixture.Service.Propose("Nova", 0, 0,
            RequestOrigin.LocalUi, (SecurityAuditInitiator)999);
        invalidInitiator.Should().Throw<ArgumentOutOfRangeException>();
        fixture.HostEligible = false;
        (await fixture.ApplyAsync(fixture.Propose("Nova"))).Reason.Should().Be("hostunavailable");
        fixture.HostEligible = true;
        fixture.BeforeRetire = () => fixture.HostEligible = false;
        (await fixture.ApplyAsync(fixture.Propose("Nova"))).Reason.Should().Be("hostunavailable");
        fixture.HostEligible = true;
        fixture.BeforeRetire = () => fixture.Automatic.Set(CallState.Active);
        (await fixture.ApplyAsync(fixture.Propose("Nova"))).Reason.Should().Be("staleobservation");
        fixture.BeforeRetire = () =>
        {
            fixture.Preferences.Name = "Changed";
            fixture.Service.Reload();
        };
        (await fixture.ApplyAsync(fixture.Propose("Nova"))).Reason.Should().Be("stale");
        fixture.Preferences.Writes.Should().Be(1);
    }

    [Fact]
    public async Task Host_context_is_bound_and_voice_cannot_be_relabelled_by_a_later_button()
    {
        using var fixture = new Fixture();
        AssistantNameProposal proposal;
        using (var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request))
        {
            proposal = fixture.Propose("Nova");
            proposal.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            fixture.Automatic.Set(CallState.Active);
            (await fixture.ApplyAsync(proposal)).Succeeded.Should().BeFalse();
        }
        using var other = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        (await fixture.ApplyAsync(proposal)).Reason.Should().Be("host-context-changed");
        var sameRequest = new HostRequest(proposal.Request.RequestId,
            new(Guid.NewGuid()), proposal.Request.TaskId, RequestOrigin.LocalUi);
        using var changedSession = HostActivity.BeginRoot(sameRequest, HostActivityLayer.Application, HostOperation.Request);
        (await fixture.ApplyAsync(proposal)).Reason.Should().Be("host-context-changed");
        using var changedTask = HostActivity.BeginRoot(new HostRequest(proposal.Request.RequestId,
            proposal.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        (await fixture.ApplyAsync(proposal)).Reason.Should().Be("host-context-changed");
    }

    [Fact]
    public async Task Cancellation_before_request_during_retirement_and_after_atomic_commit_is_truthful()
    {
        using var fixture = new Fixture();
        using var early = new CancellationTokenSource();
        early.Cancel();
        var proposal = fixture.Propose("Nova");
        var before = () => fixture.ApplyWithCancellationAsync(proposal, early.Token);
        await before.Should().ThrowAsync<OperationCanceledException>();
        fixture.Audit.Events.Should().BeEmpty();
        using var requested = new CancellationTokenSource();
        fixture.Audit.BeforeRequested = requested.Cancel;
        var admission = () => fixture.ApplyWithCancellationAsync(proposal, requested.Token);
        await admission.Should().ThrowAsync<OperationCanceledException>();
        fixture.Audit.Events.Last().Outcome.Should().Be(SecurityAuditOutcome.Cancelled);
        fixture.Audit.BeforeRequested = null;
        using var retiring = new CancellationTokenSource();
        fixture.BeforeRetire = retiring.Cancel;
        var retirement = () => fixture.ApplyWithCancellationAsync(proposal, retiring.Token);
        await retirement.Should().ThrowAsync<OperationCanceledException>();
        fixture.Preferences.Writes.Should().Be(0);
        fixture.BeforeRetire = null;
        using var committing = new CancellationTokenSource();
        fixture.Preferences.AfterWrite = committing.Cancel;
        (await fixture.ApplyWithCancellationAsync(proposal, committing.Token)).Succeeded.Should().BeTrue();
        fixture.Preferences.Name.Should().Be("Nova");
    }

    [Fact]
    public async Task Audit_failures_never_publish_unaudited_authority_and_capture_failure_never_commits()
    {
        using var fixture = new Fixture(Logger);
        var proposal = fixture.Propose("Nova");
        fixture.Audit.FailureOutcome = SecurityAuditOutcome.Requested;
        var request = () => fixture.ApplyAsync(proposal);
        await request.Should().ThrowAsync<InvalidOperationException>();
        fixture.Retirements.Should().Be(0);
        fixture.Audit.FailureOutcome = null;
        fixture.BeforeRetire = () => throw new InvalidOperationException("not quiescent");
        var stopped = await fixture.ApplyAsync(proposal);
        stopped.Reason.Should().Be("capture-stop-failed");
        fixture.Preferences.Writes.Should().Be(0);
        fixture.BeforeRetire = null;
        fixture.Audit.FailureOutcome = SecurityAuditOutcome.Succeeded;
        var terminal = () => fixture.ApplyAsync(proposal);
        await terminal.Should().ThrowAsync<InvalidOperationException>();
        fixture.Preferences.Name.Should().Be("Nova");
        fixture.Service.Get().IsAvailable.Should().BeFalse();
        fixture.Service.Get().Recovery.Should().Contain("not confirmed");
        fixture.Audit.FailureOutcome = null;
        fixture.Service.Reload();
        fixture.Service.Get().Name.Should().Be("Nova");
    }

    [Fact]
    public async Task Concurrent_proposals_have_one_winner_and_reentrant_notifications_cannot_mutate()
    {
        using var fixture = new Fixture();
        var first = fixture.Propose("Nova");
        var second = fixture.Propose("Atlas");
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var one = fixture.Service.ApplyAsync(first, fixture.Policy, static () => true, async () =>
        {
            stopped.SetResult();
            await release.Task;
        }, TestContext.Current.CancellationToken);
        await stopped.Task;
        var two = fixture.ApplyAsync(second);
        Task<AssistantNameApplyResult>? reentrant = null;
        fixture.Service.Changed += (_, _) =>
        {
            var reload = fixture.Service.Reload;
            reload.Should().Throw<InvalidOperationException>();
            reentrant = fixture.ApplyAsync(second);
        };
        release.SetResult();
        (await one).Succeeded.Should().BeTrue();
        (await two).Reason.Should().Be("stale");
        var nested = () => reentrant!;
        await nested.Should().ThrowAsync<InvalidOperationException>();
        fixture.Preferences.Writes.Should().Be(1);
    }

    [Fact]
    public async Task ConcurrentColdReadsUseTheInstalledWinnerWithoutPublishingAnOlderRead()
    {
        using var fixture = new Fixture();
        var firstRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseFirst = new ManualResetEventSlim();
        var reads = 0;
        var notifications = new List<AssistantNameConfigurationState>();
        fixture.Service.Changed += (_, _) => notifications.Add(fixture.Service.Get());
        fixture.Preferences.AfterRead = () =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                firstRead.TrySetResult();
                if (!releaseFirst.Wait(TimeSpan.FromSeconds(10)))
                { throw new InvalidOperationException("The first preference read was not released."); }
            }
        };
        var first = Task.Factory.StartNew(fixture.Service.Get, CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Task<AssistantNameConfigurationState>? second = null;
        AssistantNameConfigurationState? winner = null;
        try
        {
            await firstRead.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            fixture.Preferences.Name = "Nova";
            second = Task.Factory.StartNew(fixture.Service.Get, CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default);
            winner = await second.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            releaseFirst.Set();
            try { await first; }
            finally
            {
                if (second is not null) { await second; }
            }
        }
        (await first).Should().BeSameAs(winner);
        var installed = winner ?? throw new InvalidOperationException("The second name read did not return.");
        installed.Name.Should().Be("Nova");
        installed.Revision.Should().Be(1);
        notifications.Should().Equal(installed);
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task ReloadCannotOverwriteANameCommittedWhileItsPreferenceReadWasPending()
    {
        using var fixture = new Fixture();
        var original = fixture.Service.Get();
        var proposal = fixture.Propose("Nova");
        fixture.Preferences.Name = "Atlas";
        var readStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseRead = new ManualResetEventSlim();
        fixture.Preferences.AfterRead = () =>
        {
            readStarted.TrySetResult();
            if (!releaseRead.Wait(TimeSpan.FromSeconds(10)))
            { throw new InvalidOperationException("The reload preference read was not released."); }
        };
        var notifications = new List<AssistantNameConfigurationState>();
        fixture.Service.Changed += (_, _) => notifications.Add(fixture.Service.Get());
        var reload = Task.Factory.StartNew(fixture.Service.Reload, CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Task<AssistantNameApplyResult>? apply = null;
        AssistantNameApplyResult? result = null;
        Exception? reloadFailure;
        try
        {
            await readStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            fixture.Preferences.AfterRead = null;
            apply = Task.Factory.StartNew(() => fixture.ApplyAsync(proposal), CancellationToken.None,
                TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap();
            result = await apply.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            releaseRead.Set();
            try { reloadFailure = await Record.ExceptionAsync(() => reload); }
            finally
            {
                if (apply is not null) { await apply; }
            }
        }
        result!.Succeeded.Should().BeTrue();
        reloadFailure.Should().BeOfType<InvalidOperationException>()
            .Which.Message.Should().Contain("changed while preferences were read");
        fixture.Service.Get().Name.Should().Be("Nova");
        fixture.Service.Get().Revision.Should().Be(original.Revision + 1);
        notifications.Should().Equal(fixture.Service.Get());
        fixture.Preferences.Writes.Should().Be(1);
        fixture.Audit.Events.Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
    }

    [Fact]
    public async Task ThrowingSubscriberPublishesUnavailableSuccessorAndReleasesMutationOwnership()
    {
        using var fixture = new Fixture(Logger);
        var original = fixture.Service.Get();
        var expected = new InvalidOperationException("fixture subscriber failure");
        var throwOnce = true;
        var notifications = new List<AssistantNameConfigurationState>();
        fixture.Service.Changed += (_, _) =>
        {
            notifications.Add(fixture.Service.Get());
            if (throwOnce)
            {
                throwOnce = false;
                throw expected;
            }
        };
        var failure = await Record.ExceptionAsync(() => fixture.ApplyAsync(fixture.Propose("Nova")));

        failure.Should().BeSameAs(expected);
        notifications.Select(item => item.Name).Should().Equal("Nova", null);
        notifications.Select(item => item.Revision).Should().Equal(original.Revision + 1, original.Revision + 2);
        fixture.Service.Get().IsAvailable.Should().BeFalse();
        fixture.Preferences.Name.Should().Be("Nova");
        fixture.Preferences.Writes.Should().Be(1);
        fixture.Audit.Events.Select(item => item.Outcome)
            .Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);

        fixture.Service.Reload();
        fixture.Service.Get().Name.Should().Be("Nova");
        (await fixture.ApplyAsync(fixture.Propose("Atlas"))).Succeeded.Should().BeTrue();
        fixture.Service.Get().Name.Should().Be("Atlas");
        fixture.Preferences.Writes.Should().Be(2);
        notifications.Select(item => item.Revision).Should().Equal(
            original.Revision + 1, original.Revision + 2, original.Revision + 3, original.Revision + 4);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadNotificationFailureReleasesPublicationOwnership(bool cold)
    {
        using var fixture = new Fixture();
        if (!cold) { _ = fixture.Service.Get(); }
        fixture.Preferences.Name = "Nova";
        var expected = new InvalidOperationException("fixture read subscriber failure");
        var throwOnce = true;
        fixture.Service.Changed += (_, _) =>
        {
            if (throwOnce)
            {
                throwOnce = false;
                throw expected;
            }
        };
        Action read = () =>
        {
            if (cold) { _ = fixture.Service.Get(); }
            else { fixture.Service.Reload(); }
        };
        Record.Exception(read).Should().BeSameAs(expected);
        var installed = fixture.Service.Get();
        installed.Name.Should().Be("Nova");
        fixture.Service.Reload();
        fixture.Service.Get().Should().BeSameAs(installed);
        fixture.Preferences.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("load")]
    [InlineData("save")]
    [InlineData("audit")]
    [InlineData("eligibility")]
    public async Task PreferenceAuditAndPolicyCallbacksDoNotHoldTheNameStateLock(string callback)
    {
        using var fixture = new Fixture();
        _ = fixture.Service.Get();
        var proposal = fixture.Propose("Nova");
        var readers = new List<(Task<AssistantNameConfigurationState> Work, ManualResetEventSlim Completed)>();
        var inspectedDuringCallback = new List<bool>();
        void Inspect()
        {
            var completed = new ManualResetEventSlim();
            var reader = Task.Factory.StartNew(() =>
            {
                try { return fixture.Service.Get(); }
                finally { completed.Set(); }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            readers.Add((reader, completed));
            inspectedDuringCallback.Add(completed.Wait(TimeSpan.FromSeconds(5)));
        }
        if (callback is "load") { fixture.Preferences.AfterRead = Inspect; }
        if (callback is "save") { fixture.Preferences.AfterWrite = Inspect; }
        if (callback is "audit")
        {
            fixture.Audit.BeforeWrite = audit =>
            {
                if (audit.Outcome == SecurityAuditOutcome.Succeeded) { Inspect(); }
            };
        }
        try
        {
            if (callback is "load") { fixture.Service.Reload(); }
            else
            {
                var result = await fixture.Service.ApplyAsync(proposal, fixture.Policy, () =>
                {
                    if (callback is "eligibility") { Inspect(); }
                    return true;
                }, static () => Task.CompletedTask, TestContext.Current.CancellationToken);
                result.Succeeded.Should().BeTrue();
            }
        }
        finally
        {
            try { await Task.WhenAll(readers.Select(reader => reader.Work)); }
            finally
            {
                foreach (var reader in readers) { reader.Completed.Dispose(); }
            }
        }
        inspectedDuringCallback.Should().NotBeEmpty().And.OnlyContain(completed => completed);
        fixture.Service.Get().Name.Should().Be(callback is "load" ? "Kora" : "Nova");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ILogger<AssistantNameConfigurationService> logger;
        private readonly ActivityListener listener = new()
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        public Preferences Preferences { get; } = new();
        public Audit Audit { get; } = new();
        public Automatic Automatic { get; } = new();
        public CallCommunicationPolicy Policy { get; }
        public AssistantNameConfigurationService Service { get; }
        public bool HostEligible { get; set; } = true;
        public Action? BeforeRetire { get; set; }
        public int Retirements { get; private set; }
        public Fixture(ILogger<AssistantNameConfigurationService>? logger = null)
        {
            this.logger = logger ?? NullLogger<AssistantNameConfigurationService>.Instance;
            ActivitySource.AddActivityListener(listener);
            Policy = new(Automatic);
            Service = CreateService();
        }
        public AssistantNameConfigurationService CreateService() =>
            new(Preferences, new BuiltInCommandCatalog(), Audit, logger);
        public AssistantNameProposal Propose(string value) => Service.Propose(value,
            Service.Get().Revision, Policy.Current.Revision, RequestOrigin.LocalUi, SecurityAuditInitiator.TypedCommand);
        public Task<AssistantNameApplyResult> ApplyAsync(AssistantNameProposal proposal) =>
            ApplyWithCancellationAsync(proposal, TestContext.Current.CancellationToken);
        public Task<AssistantNameApplyResult> ApplyWithCancellationAsync(AssistantNameProposal proposal, CancellationToken token) =>
            Service.ApplyAsync(proposal, Policy, () => HostEligible, () =>
            {
                Retirements++;
                BeforeRetire?.Invoke();
                return Task.CompletedTask;
            }, token);
        public void Dispose() { Service.Dispose(); Policy.Dispose(); listener.Dispose(); }
    }

    private sealed class Preferences : IAssistantNamePreferences
    {
        public string? Name { get; set; }
        public Exception? LoadFailure { get; set; }
        public Exception? SaveFailure { get; set; }
        public Action? AfterRead { get; set; }
        public Action? AfterWrite { get; set; }
        public int Writes { get; private set; }
        public string? LoadName()
        {
            if (LoadFailure is { } failure) { throw failure; }
            var name = Name;
            AfterRead?.Invoke();
            return name;
        }
        public void SaveName(string name)
        {
            if (SaveFailure is not null) { throw SaveFailure; }
            Name = name;
            LoadFailure = null;
            Writes++;
            AfterWrite?.Invoke();
        }
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public List<SecurityAuditEvent> Events { get; } = [];
        public Action? BeforeRequested { get; set; }
        public Action<SecurityAuditEvent>? BeforeWrite { get; set; }
        public SecurityAuditOutcome? FailureOutcome { get; set; }
        public void Write(SecurityAuditEvent audit)
        {
            BeforeWrite?.Invoke(audit);
            if (audit.Outcome == FailureOutcome) { throw new InvalidOperationException("audit unavailable"); }
            Events.Add(audit);
            if (audit.Outcome == SecurityAuditOutcome.Requested) { BeforeRequested?.Invoke(); }
        }
    }

    private sealed class Automatic : ICallStateService
    {
        public CallState CurrentState { get; private set; } = CallState.Clear;
        public event EventHandler<CallStateChangedEventArgs>? StateChanged;
        public void Set(CallState state)
        {
            CurrentState = state;
            StateChanged?.Invoke(this, new(state));
        }
    }
}
