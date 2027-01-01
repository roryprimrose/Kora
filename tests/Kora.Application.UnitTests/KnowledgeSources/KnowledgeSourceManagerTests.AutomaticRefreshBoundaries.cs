using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;
using AwesomeAssertions;
using Kora.Application.KnowledgeSources;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.KnowledgeSources;

public sealed partial class KnowledgeSourceManagerTests
{
    [Theory]
    [InlineData("local")]
    [InlineData("invocation")]
    [InlineData("disabled")]
    public async Task AutomaticRefreshRefusesUserRequestsInvocationsAndSourcesThatAreNotEnabled(string refused)
    {
        var request = refused switch
        {
            "local" => HostRequest.Create(RequestOrigin.LocalUi),
            "invocation" => new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()),
                RequestOrigin.HostSystem, new(Guid.NewGuid())),
            _ => HostRequest.Create(RequestOrigin.HostSystem),
        };
        using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        if (refused is "disabled") { source = source with { State = KnowledgeSourceState.Disabled }; }
        using var manager = fixture.Manager();

        var refresh = () => manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => true, Token);

        await refresh.Should().ThrowAsync<InvalidOperationException>().WithMessage("*private host request*");
        fixture.RefreshStarted.Should().BeFalse();
        fixture.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ineligible")]
    [InlineData("completed")]
    [InlineData("shared")]
    public async Task AutomaticRefreshWaitsWithoutChangesWhenAdmissionEndedOrAnotherOperationOwnsSources(string blocked)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        using var manager = fixture.Manager();
        if (blocked is "completed") { activity.Complete(HostOperationOutcome.Completed); }
        if (blocked is "shared") { manager.Ownership.TryEnter().Should().BeTrue(); }

        var issue = await manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => blocked is not "ineligible", Token);

        issue.Should().Be(blocked is "shared" ? KnowledgeSourceRefreshIssue.Busy : KnowledgeSourceRefreshIssue.Interrupted);
        fixture.RefreshStarted.Should().BeFalse();
        fixture.Inspections.Should().Be(0);
        fixture.Listed.Should().Equal(source);
        if (blocked is "shared")
        {
            manager.Ownership.Leave();
            (await manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => true, Token))
                .Should().Be(KnowledgeSourceRefreshIssue.None, "the refused attempt released its own operation slot");
        }
    }

    [Fact]
    public async Task AutomaticRefreshDisablesAPublishedRevisionWhenAdmissionEndsBeforeItCompletes()
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        var eligible = true;
        fixture.AfterPublish = () => eligible = false;
        using var manager = fixture.Manager();

        var issue = await manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => eligible, Token);

        issue.Should().Be(KnowledgeSourceRefreshIssue.Interrupted);
        fixture.Published.Should().NotBeNull();
        fixture.Disabled.Should().BeTrue();
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
    }

    [Theory]
    [InlineData("file", "Missing")]
    [InlineData("decoding", "FolderContents")]
    [InlineData("cancelled", "Interrupted")]
    [InlineData("integrity", "Unverified")]
    public async Task AutomaticRefreshReportsEachKindOfFolderProblem(string failure, string expected)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        fixture.InspectionFailure = Failure(failure);
        using var manager = fixture.Manager();

        var issue = await manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => true, Token);

        issue.Should().Be(Enum.Parse<KnowledgeSourceRefreshIssue>(expected));
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
    }

    [Theory]
    [InlineData("missing", "Missing", true)]
    [InlineData("contents", "FolderContents", true)]
    [InlineData("denied", "AccessDenied", true)]
    [InlineData("integrity", "Unverified", false)]
    public async Task ReconcileOnlyRefreshRetiresTheOldRevisionOnlyForDefinitiveFolderFailures(string failure,
        string expected, bool retired)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        fixture.InspectionFailure = Failure(failure);
        using var manager = fixture.Manager();

        var issue = await manager.RefreshAutomaticallyAsync(source, reconcileOnly: true, () => true, Token);

        issue.Should().Be(Enum.Parse<KnowledgeSourceRefreshIssue>(expected));
        fixture.RefreshStarted.Should().Be(retired);
        fixture.Published.Should().BeNull();
    }

    [Theory]
    [InlineData(typeof(IOException), true)]
    [InlineData(typeof(InvalidDataException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(InvalidOperationException), true)]
    [InlineData(typeof(OperationCanceledException), true)]
    [InlineData(typeof(DecoderFallbackException), true)]
    [InlineData(typeof(CryptographicException), true)]
    [InlineData(typeof(NotSupportedException), false)]
    public void RefreshFailuresAreLimitedToExpectedSourceAndStorageProblems(Type type, bool expected) =>
        KnowledgeSourceManager.IsRefreshFailure((Exception)Activator.CreateInstance(type)!).Should().Be(expected);

    [Fact]
    public void DatabaseProblemsAreRefreshFailures() =>
        KnowledgeSourceManager.IsRefreshFailure(new SyntheticDbException()).Should().BeTrue();

    [Fact]
    public async Task FailedRefreshesAreReportedUntilTheSourceRecoversAndWatchesReopen()
    {
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await changes.Reader.ReadAsync(Token);
        watcher.Scopes.Should().ContainSingle();

        fixture.InspectionFailure = new DirectoryNotFoundException();
        watcher.Raise();
        var timer = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(timer.Duration);
        timer.Fire();
        await Until(changes, () => service.IssueFor(source.Id) == KnowledgeSourceRefreshIssue.Missing);

        fixture.InspectionFailure = null;
        fixture.Listed = [source with { Version = 5 }];
        service.Recheck();
        await Until(changes, () => watcher.Scopes.Count == 2);

        service.IssueFor(source.Id).Should().Be(KnowledgeSourceRefreshIssue.None);
        watcher.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task MembershipAndDirectoryChangesReopenTheWatch()
    {
        var fixture = new Fixture { Scope = KnowledgeSourceScope.BoundedDescendants };
        fixture.Listed = [fixture.Source()];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.AfterAudit = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded) { published.TrySetResult(); }
        };
        var time = new DebounceClock();
        var watchReopened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new Watcher
        {
            OnWatch = count =>
            {
                if (count == 3) { watchReopened.TrySetResult(); }
            },
        };
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await changes.Reader.ReadAsync(Token);
        watcher.Scopes.Should().ContainSingle();

        watcher.Raise(KnowledgeSourceDirectoryChange.Membership);
        watcher.Raise(KnowledgeSourceDirectoryChange.Contents);
        var timer = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(timer.Duration);
        timer.Fire();
        await published.Task.WaitAsync(Token);
        watcher.Scopes.Should().HaveCount(2, "a membership change reopens the watch even after a later content change");
        watcher.Disposals.Should().Be(1);

        fixture.DescendantIdentity = "moved";
        fixture.Listed = [fixture.Listed![0] with { Folder = fixture.Metadata }];
        service.Recheck();
        await watchReopened.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        watcher.Scopes.Should().HaveCount(3);
        watcher.Disposals.Should().Be(2);
        fixture.Reads.Should().Be(1);
    }

    [Fact]
    public async Task UnwatchableSourcesAreStillReconciledAndRemovedSourcesStopBeingWatched()
    {
        var fixture = new Fixture();
        var unwatchable = fixture.Source();
        var watched = fixture.Source();
        fixture.Listed = [unwatchable];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new Watcher
        {
            WatchFailure = new IOException("Synthetic unavailable watcher."),
            OnDispose = _ => disposed.TrySetResult(),
        };
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, new DebounceClock(),
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await changes.Reader.ReadAsync(Token);
        fixture.Inspections.Should().Be(1, "a source without a watch is checked against its current folder");

        watcher.WatchFailure = null;
        fixture.Listed = [watched];
        service.Recheck();
        await Until(changes, () => watcher.Scopes.Count == 2);
        watcher.Disposals.Should().Be(0, "the failed watch had no registration to dispose");

        fixture.Listed = [];
        service.Recheck();
        await disposed.Task.WaitAsync(Token);
        service.IssueFor(watched.Id).Should().Be(KnowledgeSourceRefreshIssue.None);
        watcher.Disposals.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InventoryReadFailuresAreLoggedUntilShutdown(bool stopping)
    {
        var fixture = new Fixture();
        fixture.Listed = [fixture.Source()];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? stopped = null;
        await using var service = new KnowledgeSourceAutoRefresh(new Watcher(), manager, fixture, new DebounceClock(),
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await changes.Reader.ReadAsync(Token);

        var resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.AfterList = () =>
        {
            fixture.AfterList = () => resumed.TrySetResult();
            if (stopping)
            {
                stopped = service.DisposeAsync().AsTask();
                failed.TrySetResult();
                throw new OperationCanceledException("Synthetic shutdown during inventory read.");
            }
            failed.TrySetResult();
            throw new IOException("Synthetic unavailable inventory.");
        };
        service.Recheck();
        await failed.Task.WaitAsync(Token);

        if (stopping)
        {
            await stopped!.WaitAsync(Token);
            resumed.Task.IsCompleted.Should().BeFalse("shutdown ends the watch loop");
            return;
        }
        service.Recheck();
        await resumed.Task.WaitAsync(Token);
    }

    [Fact]
    public async Task UnexpectedInventoryFailuresStopAutomaticRefreshAndSurfaceAtShutdown()
    {
        var fixture = new Fixture();
        fixture.Listed = [fixture.Source()];
        var listed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.AfterList = () =>
        {
            listed.TrySetResult();
            throw new NotSupportedException("Synthetic defect.");
        };
        var watcher = new Watcher();
        var service = new KnowledgeSourceAutoRefresh(watcher, fixture.Manager(), fixture, new DebounceClock(),
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await listed.Task.WaitAsync(Token);

        var stop = async () => await service.DisposeAsync();

        await stop.Should().ThrowAsync<NotSupportedException>();
        watcher.Scopes.Should().BeEmpty();
    }

    [Fact]
    public async Task ContinuousChangesRefreshWithinTheMaximumDebounce()
    {
        var fixture = new Fixture();
        fixture.Listed = [fixture.Source()];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.AfterAudit = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded) { published.TrySetResult(); }
        };
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await changes.Reader.ReadAsync(Token);

        watcher.Raise();
        var timer = await time.Timers.Reader.ReadAsync(Token);
        var step = TimeSpan.FromMilliseconds(390);
        for (var edit = 0; edit < 5; edit++)
        {
            timer.Duration.Should().Be(TimeSpan.FromMilliseconds(400));
            time.Advance(step);
            fixture.Body = $"edit {edit}";
            watcher.Raise();
            timer.Fire();
            timer = await time.Timers.Reader.ReadAsync(Token);
        }

        timer.Duration.Should().Be(TimeSpan.FromMilliseconds(50), "two seconds after the first change the refresh can't wait longer");
        fixture.Reads.Should().Be(0);
        time.Advance(timer.Duration);
        timer.Fire();
        await published.Task.WaitAsync(Token);
        fixture.Published!.Files.Single().Text.Should().Be("edit 4");
    }

    [Fact]
    public async Task EndedAdmissionStopsReconciliationBeforeAnySourceIsWatched()
    {
        var fixture = new Fixture();
        fixture.Listed = [fixture.Source()];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var admission = new Admission(static _ => false, static call => call < 2);
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, new DebounceClock(),
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, admission.Capture);

        (await admission.Captured.Reader.ReadAsync(Token)).Should().Be(0);
        service.Recheck();
        (await admission.Captured.Reader.ReadAsync(Token)).Should().Be(1);
        service.Recheck();
        (await admission.Captured.Reader.ReadAsync(Token)).Should().Be(2);
        await changes.Reader.ReadAsync(Token);
        watcher.Scopes.Should().ContainSingle("only the admitted reconciliation opened a watch");
    }

    [Theory]
    [InlineData("busy-change")]
    [InlineData("busy-reconcile")]
    public async Task BusySourcesAreRetriedAfterTheOtherOperationFinishes(string scenario)
    {
        var fixture = new Fixture();
        fixture.Listed = [fixture.Source()];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.AfterAudit = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded) { published.TrySetResult(); }
        };
        var reconcile = scenario is "busy-reconcile";
        if (reconcile) { manager.Ownership.TryEnter().Should().BeTrue(); }
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);

        if (reconcile)
        {
            var retry = await time.Timers.Reader.ReadAsync(Token);
            retry.Duration.Should().Be(TimeSpan.FromMilliseconds(400));
            fixture.Inspections.Should().Be(0);
            manager.Ownership.Leave();
            time.Advance(retry.Duration);
            retry.Fire();
            await changes.Reader.ReadAsync(Token);
            fixture.Inspections.Should().Be(1);
            return;
        }

        await changes.Reader.ReadAsync(Token);
        manager.Ownership.TryEnter().Should().BeTrue();
        watcher.Raise();
        var first = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(first.Duration);
        first.Fire();
        var rescheduled = await time.Timers.Reader.ReadAsync(Token);
        fixture.Reads.Should().Be(0);
        manager.Ownership.Leave();
        time.Advance(rescheduled.Duration);
        rescheduled.Fire();
        await published.Task.WaitAsync(Token);
        fixture.Reads.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InterruptedRefreshIsReportedOnlyWhileAdmissionStillHolds(bool stillAdmitted)
    {
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        var manager = fixture.Manager();
        var changes = Changes(manager);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var admission = new Admission(call =>
        {
            if (call == 5) { ended.TrySetResult(); }
            return stillAdmitted ? call != 3 : call < 3;
        });
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, new DebounceClock(),
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, admission.Capture);

        if (stillAdmitted)
        {
            await Until(changes, () => service.IssueFor(source.Id) == KnowledgeSourceRefreshIssue.Interrupted);
        }
        else
        {
            await ended.Task.WaitAsync(Token);
            service.IssueFor(source.Id).Should().Be(KnowledgeSourceRefreshIssue.None);
        }
        fixture.Inspections.Should().Be(0);
        watcher.Scopes.Should().ContainSingle();
    }

    private static Exception? Failure(string failure) => failure switch
    {
        "file" => new FileNotFoundException(),
        "decoding" => new DecoderFallbackException(),
        "cancelled" => new OperationCanceledException(),
        "integrity" => new CryptographicException(),
        "missing" => new DirectoryNotFoundException(),
        "contents" => new InvalidDataException(),
        "denied" => new UnauthorizedAccessException(),
        _ => null,
    };

    private static Channel<bool> Changes(KnowledgeSourceManager manager)
    {
        var changes = Channel.CreateUnbounded<bool>();
        manager.Ownership.InventoryChanged += (_, _) => changes.Writer.TryWrite(true);
        return changes;
    }

    private static async Task Until(Channel<bool> changes, Func<bool> condition,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        while (!condition())
        {
            try { _ = await changes.Reader.ReadAsync(Token).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token); }
            catch (TimeoutException exception)
            { throw new TimeoutException($"Inventory never reached: {expression}", exception); }
        }
    }

    private sealed class Admission(params Func<int, bool>[] rounds)
    {
        private int round;
        internal Channel<int> Captured { get; } = Channel.CreateUnbounded<int>();

        internal Func<bool>? Capture()
        {
            var index = round++;
            var rule = index < rounds.Length ? rounds[index] : static _ => true;
            var calls = 0;
            Captured.Writer.TryWrite(index);
            return () => rule(++calls);
        }
    }

    private sealed class SyntheticDbException : System.Data.Common.DbException;
}
