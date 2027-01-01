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
    [InlineData("limits")]
    [InlineData("missing")]
    [InlineData("denied")]
    [InlineData("replaced")]
    public async Task AutomaticFailureRevokesTheExactOldRevisionAndDoesNotReadOrPublish(string failure)
    {
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Request);
        var fixture = new Fixture();
        var source = fixture.Source();
        fixture.Listed = [source];
        fixture.InspectionFailure = failure switch
        {
            "limits" => new InvalidDataException("synthetic capture limit"),
            "missing" => new DirectoryNotFoundException(),
            "denied" => new UnauthorizedAccessException(),
            _ => null,
        };
        if (string.Equals(failure, "replaced", StringComparison.Ordinal)) { fixture.DirectoryIdentity = "replacement"; }
        using var manager = fixture.Manager();

        var issue = await manager.RefreshAutomaticallyAsync(source, reconcileOnly: false, () => true, Token);

        issue.Should().Be(failure switch
        {
            "limits" => KnowledgeSourceRefreshIssue.FolderContents,
            "missing" => KnowledgeSourceRefreshIssue.Missing,
            "denied" => KnowledgeSourceRefreshIssue.AccessDenied,
            _ => KnowledgeSourceRefreshIssue.Replaced,
        });
        var retained = fixture.Listed.Should().ContainSingle().Which;
        retained.Should().Be(source with { State = KnowledgeSourceState.AutomaticRefreshPending, Version = source.Version + 1 });
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Failed);
        fixture.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.System
            && string.Equals(item.ActionId, "knowledge.refresh.automatic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ChangesAreDebouncedAndOnlyEnabledSourcesAreWatchedAndRefreshed()
    {
        var fixture = new Fixture { Scope = KnowledgeSourceScope.BoundedDescendants };
        var exact = fixture.Source();
        var disabled = fixture.Source() with { State = KnowledgeSourceState.Disabled };
        fixture.Listed = [exact, disabled];
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var manager = fixture.Manager();
        manager.Ownership.InventoryChanged += (_, _) => settled.TrySetResult();
        fixture.AfterAudit = item =>
        {
            if (item.Outcome == SecurityAuditOutcome.Succeeded) { published.TrySetResult(); }
        };
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await settled.Task.WaitAsync(Token);
        watcher.Scopes.Should().Equal(KnowledgeSourceScope.BoundedDescendants);
        fixture.Reads.Should().Be(0);

        fixture.Body = "first edit";
        watcher.Raise();
        var first = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(first.Duration / 2);
        fixture.Body = "final edit";
        watcher.Raise();
        time.Advance(first.Duration / 2);
        first.Fire();
        var renewed = await time.Timers.Reader.ReadAsync(Token);
        fixture.Reads.Should().Be(0);
        renewed.Duration.Should().Be(first.Duration / 2);
        time.Advance(renewed.Duration);
        renewed.Fire();

        await published.Task.WaitAsync(Token);
        fixture.Reads.Should().Be(1);
        fixture.Published!.Files.Single().Text.Should().Be("final edit");
        fixture.Listed.Should().Contain(disabled);
        await service.DisposeAsync();
        watcher.Disposals.Should().Be(1);
        watcher.Raise();
        fixture.Reads.Should().Be(1);
    }

    [Fact]
    public async Task SuccessfulRecoveryRearmsWatchesEvenWhenFolderMembershipIsUnchanged()
    {
        var fixture = new Fixture { Scope = KnowledgeSourceScope.BoundedDescendants };
        var original = fixture.Source() with { State = KnowledgeSourceState.AutomaticRefreshPending };
        fixture.Listed = [original];
        var rearmed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new Watcher
        {
            OnWatch = count => { if (count == 2) { rearmed.TrySetResult(); } },
        };

        await using var service = new KnowledgeSourceAutoRefresh(watcher, fixture.Manager(), fixture,
            TimeProvider.System, NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);

        await rearmed.Task.WaitAsync(Token);
        await service.DisposeAsync();
        watcher.Scopes.Should().Equal(original.Folder.Scope, original.Folder.Scope);
        watcher.Disposals.Should().Be(2);
        fixture.Published.Should().NotBeNull();
        fixture.Listed.Should().ContainSingle(source => source.State == KnowledgeSourceState.Enabled);
    }

    [Fact]
    public async Task ShutdownJoinsAnInFlightReadAndPreventsLateCaptureOrPublication()
    {
        var fixture = new Fixture { Listed = [] };
        fixture.Listed = [fixture.Source()];
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inspecting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var manager = fixture.Manager();
        manager.Ownership.InventoryChanged += (_, _) => settled.TrySetResult();
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await settled.Task.WaitAsync(Token);
        fixture.InspectWait = release.Task;
        fixture.OnInspect = () => inspecting.TrySetResult();
        watcher.Raise();
        var timer = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(timer.Duration);
        timer.Fire();
        await inspecting.Task.WaitAsync(Token);

        var stopped = service.DisposeAsync().AsTask();
        try
        {
            stopped.IsCompleted.Should().BeFalse();
            watcher.Disposals.Should().Be(0);
        }
        finally { release.TrySetResult(); }
        await stopped.WaitAsync(Token);
        watcher.Disposals.Should().Be(1);
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
    }

    [Fact]
    public async Task ShutdownStopsCaptureBeforeCancellationReachesTheInFlightRefresh()
    {
        var fixture = new Fixture { Listed = [] };
        fixture.Listed = [fixture.Source()];
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var inspecting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var terminal = new ManualResetEventSlim();
        var manager = fixture.Manager();
        manager.Ownership.InventoryChanged += (_, _) => settled.TrySetResult();
        var time = new DebounceClock();
        var watcher = new Watcher();
        await using var service = new KnowledgeSourceAutoRefresh(watcher, manager, fixture, time,
            NullLogger<KnowledgeSourceAutoRefresh>.Instance, () => () => true);
        await settled.Task.WaitAsync(Token);
        var held = default(CancellationTokenRegistration);
        fixture.AfterAudit = item => { if (item.Outcome != SecurityAuditOutcome.Requested) { terminal.Set(); } };
        fixture.InspectWait = release.Task;
        fixture.OnInspect = () =>
        {
            // Registered after the refresh links its token, so it runs first and holds that propagation while
            // the inspection completes.
            held = watcher.Lifetime.Register(() =>
            {
                release.TrySetResult();
                terminal.Wait(TimeSpan.FromSeconds(30));
            });
            inspecting.TrySetResult();
        };
        watcher.Raise();
        var timer = await time.Timers.Reader.ReadAsync(Token);
        time.Advance(timer.Duration);
        timer.Fire();
        await inspecting.Task.WaitAsync(Token);

        try { await service.DisposeAsync(); }
        finally
        {
            release.TrySetResult();
            await held.DisposeAsync();
        }

        terminal.IsSet.Should().BeTrue();
        watcher.Disposals.Should().Be(1);
        fixture.Reads.Should().Be(0);
        fixture.Published.Should().BeNull();
        fixture.Events.Select(item => item.Outcome).Should().Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Cancelled);
    }

    private sealed class Watcher : IKnowledgeSourceDirectoryWatcher
    {
        private Action<KnowledgeSourceDirectoryChange>? changed;
        internal List<KnowledgeSourceScope> Scopes { get; } = [];
        internal CancellationToken Lifetime { get; private set; }
        internal int Disposals { get; private set; }
        internal Action<int>? OnWatch { get; init; }
        internal Action<int>? OnDispose { get; init; }
        internal Exception? WatchFailure { get; set; }

        public IDisposable Watch(KnowledgeSourceMetadata source, Action<KnowledgeSourceDirectoryChange> changed,
            CancellationToken cancellationToken)
        {
            Scopes.Add(source.Scope);
            Lifetime = cancellationToken;
            OnWatch?.Invoke(Scopes.Count);
            if (WatchFailure is { } failure) { throw failure; }
            this.changed = changed;
            return new Registration(() => { Disposals++; OnDispose?.Invoke(Disposals); });
        }

        internal void Raise(KnowledgeSourceDirectoryChange kind = KnowledgeSourceDirectoryChange.Contents) => changed?.Invoke(kind);

        private sealed class Registration(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }

    private sealed class DebounceClock : TimeProvider
    {
        private long now;
        internal Channel<DelayTimer> Timers { get; } = Channel.CreateUnbounded<DelayTimer>();
        public override long GetTimestamp() => Interlocked.Read(ref now);
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref now, elapsed.Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new DelayTimer(callback, state, dueTime);
            Timers.Writer.TryWrite(timer);
            return timer;
        }

        internal sealed class DelayTimer(TimerCallback callback, object? state, TimeSpan duration) : ITimer
        {
            internal TimeSpan Duration => duration;
            internal void Fire() => callback(state);
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
