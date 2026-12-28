using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Authorization;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Testing;

using Microsoft.Extensions.Logging;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class AutomationSchedulerTests
{
    [Fact]
    public async Task WatcherSurvivesAnOperationalReadFailureAndCannotRestartAfterShutdown()
    {
        var store = new Store();
        var scheduler = store.CreateScheduler();
        var changes = 0;
        scheduler.Changed += (_, _) => Interlocked.Increment(ref changes);
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.ReadFailure = () =>
        {
            store.ReadFailure = null;
            failed.TrySetResult();
            return new IOException("Store unavailable.");
        };
        scheduler.Start();
        scheduler.Start();
        await failed.Task.WaitAsync(Token);
        scheduler.RequestCheck();
        await store.Bound.Task.WaitAsync(Token);
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await store.Finished.Task.WaitAsync(Token);
        await scheduler.StopAsync();
        store.Dispatches.Should().ContainSingle("the failed check did not claim, and the next check claimed once");
        store.Record!.Entry.History.Single().Status.Should().Be(AutomationRunStatus.Completed);
        store.Log.Events.Should().Contain((1, LogLevel.Error, "IOException"), "the failed check is diagnosed without its content");
        Volatile.Read(ref changes).Should().BeGreaterThanOrEqualTo(4, "saving, claiming, binding and finishing each announced a change");
        scheduler.Invoking(value => value.Start()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task EditingAPausedAutomationKeepsItPaused()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        (await scheduler.ApplyAsync(Change(store.Record!.Entry, AutomationAction.Pause), Token)).Success.Should().BeTrue();
        var edit = Change(store.Record!.Entry, AutomationAction.Edit) with { Draft = Daily with { Name = "Renamed" }, ReviewedNextUtc = Due };
        (await scheduler.ApplyAsync(edit, Token)).Success.Should().BeTrue();
        store.Record!.Entry.Should().Match<AutomationEntry>(entry => entry.Paused && entry.NextUtc == null && string.Equals(entry.Draft.Name, "Renamed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnexpectedFinishFailureIsRaisedByTheNextCheck()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var changes = 0;
        scheduler.Changed += (_, _) => Interlocked.Increment(ref changes);
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        store.CommitFailure = write => string.Equals(write.Action, "automation.finish", StringComparison.Ordinal) ? new NotSupportedException("Unexpected.") : null;
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await scheduler.ReconcileAsync(Token);
        await store.Bound.Task.WaitAsync(Token);
        var raised = await CheckUntilAsync(scheduler, () => false);
        raised.Should().BeOfType<NotSupportedException>();
        Volatile.Read(ref changes).Should().BeGreaterThanOrEqualTo(3, "saving, claiming and binding each announced a change");
        store.Record!.ClaimId.Should().NotBeNull("the unexpected failure left the claim for recovery");
    }

    [Fact]
    public async Task OperationalFinishFailureLeavesTheClaimForRecovery()
    {
        var store = new Store { Recovered = AutomationRunStatus.Uncertain };
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        store.CommitFailure = write => string.Equals(write.Action, "automation.finish", StringComparison.Ordinal) ? new IOException("Store unavailable.") : null;
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await scheduler.ReconcileAsync(Token);
        await store.Bound.Task.WaitAsync(Token);
        (await CheckUntilAsync(scheduler, () => store.Record!.ClaimId is null)).Should().BeNull();
        store.Record!.Entry.History.Single().Status.Should().Be(AutomationRunStatus.Uncertain,
            "the recovered receipt, not a replay, settles the interrupted run");
        store.Dispatches.Should().ContainSingle();
        store.Log.Events.Should().Contain((1, LogLevel.Error, "IOException"), "the unsaved finish is diagnosed without its content");
    }

    [Fact]
    public async Task OperationalFailureAfterTheSessionStartsRecordsAnUncertainRun()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        store.Release.TrySetException(new TimeoutException("Provider timed out."));
        await scheduler.ReconcileAsync(Token);
        await store.Finished.Task.WaitAsync(Token);
        store.Record!.Entry.History.Single().Status.Should().Be(AutomationRunStatus.Uncertain,
            "the request may have been sent once its session started");
        store.Log.Events.Should().ContainSingle().Which.Should().Be((2, LogLevel.Warning, "TimeoutException"));
    }

    public static TheoryData<Exception> StoppedDispatches => [new IOException("io"), new UnauthorizedAccessException("access"),
        new InvalidDataException("data"), new InvalidOperationException("state"), new TimeoutException("time"),
        new OperationCanceledException("cancelled")];

    [Theory]
    [MemberData(nameof(StoppedDispatches))]
    public async Task ExpectedDispatchFailureRecordsThatNothingWasSent(Exception failure)
    {
        var store = new Store { DispatchFailure = () => failure };
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        await store.Finished.Task.WaitAsync(Token);
        store.Record!.Entry.History.Single().Status.Should().Be(AutomationRunStatus.NotSubmitted);
        store.Log.Events.Should().ContainSingle().Which.Should().Be((3, LogLevel.Warning, failure.GetType().Name));
    }

    [Fact]
    public async Task UnexpectedDispatchFailureIsRaisedByTheNextCheck()
    {
        var store = new Store { DispatchFailure = () => new NotSupportedException("Unexpected.") };
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        (await CheckUntilAsync(scheduler, () => false)).Should().BeOfType<NotSupportedException>();
    }

    [Fact]
    public async Task LockedComputerCannotListAutomations()
    {
        var store = new Store { CanManage = false };
        await using var scheduler = store.CreateScheduler();
        await scheduler.Invoking(value => value.ListAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Unlock this computer*");
    }

    public static TheoryData<string> UnconfirmedSources => ["system", "invocation", "other-origin"];

    [Theory]
    [MemberData(nameof(UnconfirmedSources))]
    public async Task OnlyTheUserCanConfirmAnAutomation(string source)
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var change = Create(Daily);
        AutomationResult result;
        if (string.Equals(source, "system", StringComparison.Ordinal)) { result = await scheduler.ApplyAsync(change with { Origin = RequestOrigin.HostSystem }, Token); }
        else
        {
            var request = string.Equals(source, "invocation", StringComparison.Ordinal)
                ? new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid()))
                : HostRequest.Create(RequestOrigin.ActivatedVoice);
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            result = await scheduler.ApplyAsync(change, Token);
        }
        result.Success.Should().BeFalse();
        result.Message.Should().StartWith("Only you can confirm");
        store.Record.Should().BeNull();
        store.Audits.Should().BeEmpty();
    }

    [Fact]
    public async Task SpokenConfirmationIsAuditedAsAVoiceCommand()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var request = HostRequest.Create(RequestOrigin.ActivatedVoice);
        using (HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request))
        {
            (await scheduler.ApplyAsync(Create(Daily) with { Origin = RequestOrigin.ActivatedVoice }, Token)).Success.Should().BeTrue();
        }
        store.Audits.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.VoiceCommand);
    }

    public static TheoryData<string> StaleReviews => ["no-eligibility", "create-id", "create-revision", "create-without-draft",
        "pause-with-draft", "pause-paused", "resume-active", "skip-paused", "skip-nothing-due", "unknown-action"];

    [Theory]
    [MemberData(nameof(StaleReviews))]
    public async Task ChangeThatDoesNotMatchTheReviewedStateMustBeReviewedAgain(string fault)
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var once = Daily with { Schedule = new(AutomationFrequency.Once, "UTC", Start.AddMinutes(30)) };
        (await scheduler.ApplyAsync(Create(string.Equals(fault, "skip-nothing-due", StringComparison.Ordinal) ? once : Daily), Token)).Success.Should().BeTrue();
        var entry = store.Record!.Entry;
        if (fault is "pause-paused" or "skip-paused")
        {
            (await scheduler.ApplyAsync(Change(entry, AutomationAction.Pause), Token)).Success.Should().BeTrue();
        }
        if (string.Equals(fault, "skip-nothing-due", StringComparison.Ordinal))
        {
            (await scheduler.ApplyAsync(Change(entry, AutomationAction.Skip), Token)).Success.Should().BeTrue();
        }
        entry = store.Record!.Entry;
        var change = fault switch
        {
            "no-eligibility" => Create(Daily) with { Eligible = null },
            "create-id" => Create(Daily) with { Id = Guid.NewGuid() },
            "create-revision" => Create(Daily) with { Revision = 1 },
            "create-without-draft" => Create(Daily) with { Draft = null },
            "pause-with-draft" => Change(entry, AutomationAction.Pause) with { Draft = Daily },
            "pause-paused" => Change(entry, AutomationAction.Pause),
            "resume-active" => Change(entry, AutomationAction.Resume) with { ReviewedNextUtc = Due },
            "skip-paused" or "skip-nothing-due" => Change(entry, AutomationAction.Skip),
            _ => Change(entry, (AutomationAction)99),
        };
        var before = store.Record;
        var result = await scheduler.ApplyAsync(change, Token);
        result.Success.Should().BeFalse();
        result.Message.Should().StartWith("The review is no longer current");
        store.Record.Should().BeSameAs(before);
    }

    [Fact]
    public async Task RunNowWaitsForTheActiveRunEvenAfterItsClaimWasSettled()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        (await scheduler.ApplyAsync(Create(Daily), Token)).Success.Should().BeTrue();
        store.Clock.Now = Due;
        await scheduler.ReconcileAsync(Token);
        await store.Bound.Task.WaitAsync(Token);
        var claimed = await scheduler.ApplyAsync(Change(store.Record!.Entry, AutomationAction.RunNow), Token);
        claimed.Message.Should().StartWith("This automation is running");
        store.Record = AutomationOccurrences.Finish(store.Record, AutomationRunStatus.Uncertain, sameModel: true);
        var active = await scheduler.ApplyAsync(Change(store.Record.Entry, AutomationAction.RunNow), Token);
        active.Success.Should().BeFalse();
        active.Message.Should().StartWith("This automation is running");
        store.Release.TrySetResult(AutomationRunStatus.Completed);
        await scheduler.StopAsync();
        store.Dispatches.Should().ContainSingle();
    }

    [Fact]
    public async Task CredentialInThePromptIsNeverSaved()
    {
        var store = new Store();
        await using var scheduler = store.CreateScheduler();
        var result = await scheduler.ApplyAsync(Create(Daily with { Prompt = "password=synthetic-rejection-only" }), Token);
        result.Success.Should().BeFalse();
        result.Message.Should().Be("Remove credentials from the name and prompt before saving.");
        store.Record.Should().BeNull();
    }

    [Fact]
    public async Task LedgerRejectsDecisionsFromTheWrongAuthority()
    {
        var store = new Store();
        var ledger = Ledger(store);
        var saved = Saved();
        var create = new AutomationWrite(saved.Entry.Id, 0, saved, "automation.create");
        var claim = new AutomationWrite(saved.Entry.Id, 1, AutomationOccurrences.Claim(saved, Due), "automation.claim");
        await ledger.Invoking(value => value.CommitAsync(create, null, static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await ledger.Invoking(value => value.CommitAsync(claim, Create(Daily), static () => true, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        await ledger.Invoking(value => value.CommitAsync(create, Create(Daily), static () => false, Token))
            .Should().ThrowAsync<InvalidOperationException>();
        store.Record.Should().BeNull();
        store.Tasks.Should().BeEmpty();
        store.Audits.Should().BeEmpty();
    }

    [Fact]
    public async Task LedgerRecordsTheChangeInTheSessionThatRequestedIt()
    {
        var store = new Store();
        var origin = new HostId<SessionIdentity>(Guid.NewGuid());
        var saved = Saved();
        await Ledger(store).CommitAsync(new(saved.Entry.Id, 0, saved, "automation.create"),
            Create(Daily) with { OriginSessionId = origin }, static () => true, Token);
        store.Record.Should().Be(saved);
        store.Tasks.Should().OnlyContain(task => task.Request.SessionId == origin);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task InterruptedLedgerCommitRecordsWhatIsKnown(bool auditRecorded, bool cancelled)
    {
        var store = new Store();
        Exception Failure() => cancelled ? new OperationCanceledException() : new IOException("Store unavailable.");
        if (auditRecorded) { store.CommitFailure = _ => Failure(); }
        else { store.AuditFailure = Failure; }
        var saved = Saved();
        var commit = () => Ledger(store).CommitAsync(new(saved.Entry.Id, 0, saved, "automation.create"),
            Create(Daily), static () => true, Token);
        if (cancelled) { await commit.Should().ThrowAsync<OperationCanceledException>(); }
        else { await commit.Should().ThrowAsync<IOException>(); }
        var terminal = cancelled ? SecurityAuditOutcome.Cancelled : SecurityAuditOutcome.Unknown;
        store.Record.Should().BeNull();
        store.Tasks.Last().State.Should().Be(cancelled ? HostTaskState.Cancelled : HostTaskState.Unknown);
        store.Audits.Select(item => item.Outcome).Should().Equal(auditRecorded
            ? [SecurityAuditOutcome.Requested, terminal] : Array.Empty<SecurityAuditOutcome>());
    }

    [Fact]
    public async Task LedgerReusesTheExistingControlSession()
    {
        var store = new Store();
        var control = new WorkSessionAuthorization(new(Guid.NewGuid()), new(1), true);
        var workspace = new LookupWorkspace(control);
        var ledger = new AutomationLedger(store, workspace, store, new(store), store);
        var saved = Saved();
        await ledger.CommitAsync(new(saved.Entry.Id, 0, saved, "automation.create"), Create(Daily), static () => true, Token);
        var next = saved with { Entry = saved.Entry with { Revision = 2, Paused = true, NextUtc = null } };
        await ledger.CommitAsync(new(saved.Entry.Id, 1, next, "automation.pause"), Create(Daily), static () => true, Token);
        workspace.Lookups.Should().ContainSingle("the control session is looked up once and then kept");
        workspace.Tasks.Should().OnlyContain(task => task.Request.SessionId == control.SessionId);
        store.Record.Should().Be(next);
    }

    [Fact]
    public async Task FailedControlSessionCreationIsRecordedAsUnknown()
    {
        var store = new Store { CreateFailure = new IOException("Store unavailable.") };
        var saved = Saved();
        await Ledger(store).Invoking(value => value.CommitAsync(new(saved.Entry.Id, 0, saved, "automation.create"),
            Create(Daily), static () => true, Token)).Should().ThrowAsync<IOException>();
        store.Tasks.Last().State.Should().Be(HostTaskState.Unknown);
        store.Record.Should().BeNull();
        store.Audits.Should().BeEmpty();
    }

    [Fact]
    public void MissedRunIsRecordedAsSkippedWhenTheNextRunIsClaimed()
    {
        var missed = AutomationOccurrences.Reconcile(Saved(), Due.AddHours(1))!;
        missed.Entry.MissedUtc.Should().Be(Due);
        var claimed = AutomationOccurrences.Reconcile(missed, Due.AddDays(1))!;
        claimed.Entry.History.Select(run => (run.DueUtc, run.Status)).Should().Equal(
            (Due.AddDays(1), AutomationRunStatus.Running), (Due, AutomationRunStatus.Skipped));
        claimed.Entry.MissedUtc.Should().BeNull();
    }

    [Fact]
    public void RunCannotBeBoundToASecondSession()
    {
        var bound = AutomationOccurrences.Bind(AutomationOccurrences.Claim(Saved(), Due), new(Guid.NewGuid()));
        FluentActions.Invoking(() => AutomationOccurrences.Bind(bound, new(Guid.NewGuid())))
            .Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData((AutomationRunStatus)99, false)]
    [InlineData(AutomationRunStatus.Running, true)]
    [InlineData(AutomationRunStatus.Skipped, true)]
    [InlineData(AutomationRunStatus.Completed, false)]
    [InlineData(AutomationRunStatus.Blocked, false)]
    public void ImpossibleRunOutcomeIsRecordedAsUncertain(AutomationRunStatus outcome, bool bound)
    {
        var claimed = AutomationOccurrences.Claim(Saved(), Due);
        if (bound) { claimed = AutomationOccurrences.Bind(claimed, new(Guid.NewGuid())); }
        var finished = AutomationOccurrences.Finish(claimed, outcome, sameModel: false);
        finished.Entry.History.Single().Status.Should().Be(AutomationRunStatus.Uncertain);
        finished.ClaimId.Should().BeNull();
        finished.BlockedSessionId.Should().BeNull();
    }

    [Fact]
    public void ReviewDescribesEachScheduleAndWhereThePromptGoes()
    {
        AutomationReview.Format(Daily, Due).Should().Contain("Every day at");
        var weekdays = Daily with { Schedule = Daily.Schedule with { Frequency = AutomationFrequency.Weekdays } };
        AutomationReview.Format(weekdays, null).Should().Contain("Monday to Friday at").And.Contain("Next run: No future run.")
            .And.Contain("Processing stays on this device.");
        var once = Daily with
        {
            Schedule = new(AutomationFrequency.Once, "UTC", Due),
            Model = Choice with { Service = ProviderService.Claude },
        };
        AutomationReview.Format(once, Due).Should().StartWith("Report\nSchedule: Once on ")
            .And.Contain("(local time)").And.Contain("The prompt will go online to");
        var unknown = Daily with { Schedule = Daily.Schedule with { Frequency = (AutomationFrequency)99 } };
        FluentActions.Invoking(() => AutomationReview.Format(unknown, Due)).Should().Throw<InvalidDataException>();
    }

    private static async Task<Exception?> CheckUntilAsync(AutomationScheduler scheduler, Func<bool> settled)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            try { await scheduler.ReconcileAsync(limit.Token); }
            catch (NotSupportedException error) { return error; }
            if (settled()) { return null; }
            await Task.Delay(10, limit.Token);
        }
    }

    private static AutomationLedger Ledger(Store store) => new(store, store, store, new(store), store);

    private static AutomationRecord Saved() =>
        new(new(Guid.NewGuid(), 1, Daily with
        {
            Model = Choice with
            {
                CatalogueRevision = default, ModelBinding = TestModelBindings.For("model"), ChosenPresentation = new string('a', 64),
            },
        }, false, Due, null, []), null, null, null);

    private sealed class LookupWorkspace(WorkSessionAuthorization found) : AudioControlTestStore, IControlSessionLookup
    {
        internal List<string> Lookups { get; } = [];

        public ValueTask<WorkSessionAuthorization?> FindControlSessionAsync(string creationAction, CancellationToken token)
        {
            Lookups.Add(creationAction);
            return ValueTask.FromResult<WorkSessionAuthorization?>(found);
        }
    }

    internal sealed class SchedulerLog : ILogger<AutomationScheduler>
    {
        private readonly Lock gate = new();
        private readonly List<(int, LogLevel, string)> events = [];
        internal IReadOnlyList<(int Id, LogLevel Level, string ErrorType)> Events { get { lock (gate) { return [.. events]; } } }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var errorType = state is IReadOnlyList<KeyValuePair<string, object?>> values
                ? values.Single(value => string.Equals(value.Key, "ErrorType", StringComparison.Ordinal)).Value as string ?? string.Empty
                : string.Empty;
            lock (gate) { events.Add((eventId.Id, logLevel, errorType)); }
        }
    }}
