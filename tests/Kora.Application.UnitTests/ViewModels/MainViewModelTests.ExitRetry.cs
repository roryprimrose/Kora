using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.ViewModels;

using ExitPhase = Kora.Application.ViewModels.MainViewModel.ExitPhase;
using ExitReason = Kora.Application.ViewModels.MainViewModel.ExitReason;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    private const int ExitRetrying = 128;
    private const int ExitClosingThroughHostShutdown = 129;
    private const int ExitStopOutlastedLimit = 130;
    private const int ExitLateStopFailed = 131;

    [Theory]
    [InlineData("null")]
    [InlineData("throw")]
    [InlineData("refusal")]
    [InlineData("join")]
    [InlineData("lapsed")]
    public async Task ExitRetriesATransientStopFailureAndClosesAfterAnActualJoin(string failure)
    {
        const string privateContent = "private-exit-stop-detail";
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var joins = 0;
        var releases = 0;
        f.ViewModel.BindSubmittedWorkShutdown((operation, _, admitted) =>
        {
            operation.Should().Be(ApplicationLifecycleOperation.Exit);
            var first = ++prepares == 1;
            if (first && failure is "null") { return Task.FromResult<ApplicationLifecycleShutdown?>(null); }
            if (first && failure is "throw") { throw new IOException(privateContent); }
            if (first && failure is "refusal")
            {
                throw new ApplicationLifecycleRefusedException(ApplicationLifecycleRefusal.UnconfirmedEarlierWork, privateContent);
            }
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(
                () => !(first && failure is "lapsed") && admitted(),
                () =>
                {
                    joins++;
                    return first && failure is "join" ? Task.FromException(new IOException(privateContent)) : Task.CompletedTask;
                },
                () => releases++));
        }, clock);

        await f.ViewModel.ExitAsync();

        prepares.Should().Be(2);
        joins.Should().Be(failure is "join" ? 2 : 1, "a lapsed review is prepared again rather than joined");
        releases.Should().Be(failure is "join" or "lapsed" ? 2 : 1, "every prepared stop releases its own hold");
        clock.Delays.Should().Equal(TimeSpan.FromMilliseconds(250));
        var retry = log.Entries.Should().ContainSingle(entry => entry.Event.Id == ExitRetrying).Subject;
        retry.Fields["ExitPhase"].Should().Be(failure is "join" or "lapsed" ? ExitPhase.SubmittedWorkJoin : ExitPhase.SubmittedWorkPreparation);
        retry.Fields.Values.Should().NotContain(privateContent);
        log.Entries.Should().NotContain(entry => entry.Event.Id == 125 || entry.Event.Id == ExitClosingThroughHostShutdown);
        log.Entries.Should().ContainSingle(entry => entry.Event.Id == 126);
        f.ViewModel.TrayInputStatus.Should().NotContain(privateContent);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("throw")]
    [InlineData("join")]
    public async Task ExitClosesThroughHostShutdownTenSecondsAfterItsFirstStopAttemptWithoutFabricatingAJoin(string failure)
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var releases = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
        {
            prepares++;
            // Each failing attempt also spends time, which counts towards the same deadline.
            clock.Advance(TimeSpan.FromMilliseconds(100));
            return failure switch
            {
                "null" => Task.FromResult<ApplicationLifecycleShutdown?>(null),
                "throw" => throw new IOException("stop bookkeeping failed"),
                _ => Task.FromResult<ApplicationLifecycleShutdown?>(new(admitted,
                    () => Task.FromException(new IOException("stop bookkeeping failed")), () => releases++)),
            };
        }, clock);

        await f.ViewModel.ExitAsync();

        // Backoff doubles from 250 ms to 5 s, but the last wait is cut to end exactly at the unchanged deadline.
        clock.Delays.Should().Equal(
            TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(1650));
        clock.Elapsed.Should().Be(TimeSpan.FromSeconds(10), "the deadline is measured from the first stop attempt and never reset");
        prepares.Should().Be(6, "no further attempt starts once the deadline has passed");
        releases.Should().Be(failure is "join" ? 6 : 0, "no prepared stop is left holding work when host shutdown takes over");
        log.Entries.Where(entry => entry.Event.Id == ExitRetrying).Select(entry => entry.Fields["Attempt"])
            .Should().Equal(1, 2, 4);
        var fallback = log.Entries.Should().ContainSingle(entry => entry.Event.Id == ExitClosingThroughHostShutdown).Subject;
        fallback.Fields["Attempt"].Should().Be(6);
        fallback.Fields["ExitPhase"].Should().Be(failure is "join" ? ExitPhase.SubmittedWorkJoin : ExitPhase.SubmittedWorkPreparation);
        log.Entries.Should().NotContain(entry => entry.Event.Id == 125 || entry.Event.Id == ExitStopOutlastedLimit);
        log.Entries.Should().ContainSingle(entry => entry.Event.Id == 126);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task ExitClosesAtTheDeadlineWhenAStopPreparationNeverReturnsAndReleasesItsLateResult(int failuresFirst)
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var releases = 0;
        var late = new TaskCompletionSource<ApplicationLifecycleShutdown?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<bool>? lateAdmitted = null;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
        {
            if (++prepares <= failuresFirst) { return Task.FromResult<ApplicationLifecycleShutdown?>(null); }
            lateAdmitted = admitted;
            return late.Task;
        }, clock);

        await f.ViewModel.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // A hung attempt is cut off at the same deadline that earlier failed attempts already counted towards.
        clock.Elapsed.Should().Be(TimeSpan.FromSeconds(10));
        clock.Delays.Should().Equal(failuresFirst == 0
            ? [TimeSpan.FromSeconds(10)]
            : [TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(9750)]);
        prepares.Should().Be(failuresFirst + 1);
        var outlasted = log.Entries.Should().ContainSingle(entry => entry.Event.Id == ExitStopOutlastedLimit).Subject;
        outlasted.Fields["ExitPhase"].Should().Be(ExitPhase.SubmittedWorkPreparation);
        outlasted.Fields["Attempt"].Should().Be(failuresFirst + 1);
        log.Entries.Should().NotContain(entry => entry.Event.Id == 125 || entry.Event.Id == ExitClosingThroughHostShutdown);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
        lateAdmitted!().Should().BeFalse("a stop prepared after the limit can't be accepted once host shutdown owns the work");

        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        late.SetResult(new(lateAdmitted, () => throw new InvalidOperationException("A late stop must not be joined."),
            () => { releases++; released.TrySetResult(); }));
        await released.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        releases.Should().Be(1);
    }

    [Fact]
    public async Task ExitClosesAtTheDeadlineWhenAJoinStallsBeforeAnyStopIsAccepted()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var join = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releases = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) => Task.FromResult<ApplicationLifecycleShutdown?>(
            new(admitted, () => join.Task, () => releases++, stopAccepted: () => false)), clock);

        await f.ViewModel.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        clock.Elapsed.Should().Be(TimeSpan.FromSeconds(10));
        var outlasted = log.Entries.Should().ContainSingle(entry => entry.Event.Id == ExitStopOutlastedLimit).Subject;
        outlasted.Fields["ExitPhase"].Should().Be(ExitPhase.SubmittedWorkJoin);
        log.Entries.Should().NotContain(entry => entry.Event.Id == 125 || entry.Event.Id == ExitClosingThroughHostShutdown);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
        releases.Should().Be(1, "the abandoned stop's hold is released when Exit finishes");

        join.SetException(new IOException("late stop failed"));
        Dictionary<string, object?>? lateFailure = null;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        waiting.CancelAfter(TimeSpan.FromSeconds(30));
        while (lateFailure is null)
        {
            lock (log.Entries) { lateFailure = log.Entries.FirstOrDefault(entry => entry.Event.Id == ExitLateStopFailed).Fields; }
            if (lateFailure is null) { await Task.Delay(10, waiting.Token); }
        }
        lateFailure["ExceptionType"].Should().Be(nameof(IOException));
    }

    [Fact]
    public async Task ExitKeepsJoiningAStopAcceptedBeforeTheDeadlineEvenWhenTheJoinOutlastsIt()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var join = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var joining = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) => ++prepares < 3
            ? Task.FromResult<ApplicationLifecycleShutdown?>(null)
            : Task.FromResult<ApplicationLifecycleShutdown?>(new(admitted, () =>
            {
                joining.SetResult();
                return join.Task;
            }, () => { })), clock);

        var exiting = f.ViewModel.ExitAsync();
        await joining.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromMinutes(5));

        exiting.IsCompleted.Should().BeFalse("work that is still stopping keeps its resources until it is joined");
        f.WindowActions.Should().NotContain(WindowAction.Close);
        join.SetResult();
        await exiting.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        prepares.Should().Be(3);
        log.Entries.Should().NotContain(entry => entry.Event.Id == ExitClosingThroughHostShutdown || entry.Event.Id == 125);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
    }

    [Fact]
    public async Task ExitStillEndsWhenTheExitRequestsOwnConversationAuthorityIsLost()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var current = true;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
        {
            current = false;
            return Task.FromResult<ApplicationLifecycleShutdown?>(null);
        }, clock);

        await f.ViewModel.ExitAsync();

        log.Entries.Should().ContainSingle(entry => entry.Event.Id == 125);
        log.Entries.Should().NotContain(entry => entry.Event.Id == ExitClosingThroughHostShutdown || entry.Event.Id == 126);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitEndsWithoutClosingWhenItsRequestControlsAreReplacedBeforeTheRetry()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var prepares = 0;
        var replacementCalls = 0;
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
        {
            prepares++;
            f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
            {
                replacementCalls++;
                return Task.FromResult<ApplicationLifecycleShutdown?>(null);
            }, clock);
            return Task.FromResult<ApplicationLifecycleShutdown?>(null);
        }, clock);

        await f.ViewModel.ExitAsync();

        prepares.Should().Be(1);
        replacementCalls.Should().Be(0, "replaced controls are never used by the Exit that started with the original ones");
        clock.Delays.Should().Equal(TimeSpan.FromMilliseconds(250));
        AssertExitEvidence(log, ExitPhase.SubmittedWorkPreparation, ExitReason.SubmittedWorkNotCurrent);
        log.Entries.Should().NotContain(entry => entry.Event.Id == ExitClosingThroughHostShutdown);
        f.ViewModel.TrayInputStatus.Should().Be(
            "Closing stopped because the app's request controls were replaced while it was closing. Choose Exit again.");
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitEndsWithoutClosingWhenItsConversationAuthorityIsLostWhileAFailedStopIsRetried()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var current = true;
        var prepares = 0;
        var releases = 0;
        f.ViewModel.BindConversationShutdown(() => Task.FromResult(true), () => current);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, admitted) =>
        {
            prepares++;
            return Task.FromResult<ApplicationLifecycleShutdown?>(new(admitted, () =>
            {
                current = false;
                return Task.FromException(new IOException("stop bookkeeping failed"));
            }, () => releases++));
        }, clock);

        await f.ViewModel.ExitAsync();

        prepares.Should().Be(1, "no new stop is prepared once the exit request's own authority is gone");
        releases.Should().Be(1);
        clock.Delays.Should().Equal(TimeSpan.FromMilliseconds(250));
        log.Entries.Should().ContainSingle(entry => entry.Event.Id == 125).Subject.Fields["ExitPhase"]
            .Should().Be(ExitPhase.SubmittedWorkPreparation);
        log.Entries.Should().NotContain(entry => entry.Event.Id == ExitClosingThroughHostShutdown || entry.Event.Id == 126);
        f.WindowActions.Should().NotContain(WindowAction.Close);
    }

    [Fact]
    public async Task ExitClosesThroughHostShutdownWhenAStopAttemptReturnsAfterUsingTheWholeLimit()
    {
        var (f, log) = await ExitEvidenceFixtureAsync();
        var clock = new ExitRetryClock();
        var late = new TaskCompletionSource<ApplicationLifecycleShutdown?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindSubmittedWorkShutdown((_, _, _) =>
        {
            clock.Advance(TimeSpan.FromSeconds(10));
            return late.Task;
        }, clock);

        await f.ViewModel.ExitAsync().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        clock.Delays.Should().BeEmpty("no wait is started once the limit has already passed");
        var outlasted = log.Entries.Should().ContainSingle(entry => entry.Event.Id == ExitStopOutlastedLimit).Subject;
        outlasted.Fields["ExitPhase"].Should().Be(ExitPhase.SubmittedWorkPreparation);
        f.WindowActions.Should().ContainSingle(action => action == WindowAction.Close);
        late.SetResult(null);
    }

    // Virtual monotonic clock: each wait advances time by exactly its due time and completes without a real delay.
    private sealed class ExitRetryClock : TimeProvider
    {
        private long ticks;
        internal List<TimeSpan> Delays { get; } = [];
        internal TimeSpan Elapsed => TimeSpan.FromTicks(Interlocked.Read(ref ticks));
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("Exit retry timing must be monotonic.");
        internal void Advance(TimeSpan by) => Interlocked.Add(ref ticks, by.Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (Delays) { Delays.Add(dueTime); }
            Advance(dueTime);
            ThreadPool.UnsafeQueueUserWorkItem(_ => callback(state), null);
            return new CompletedTimer();
        }

        private sealed class CompletedTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
