using System.Collections.Concurrent;
using System.Threading.Channels;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Microsoft.Extensions.Logging;

namespace Kora.Application.KnowledgeSources;

internal sealed partial class KnowledgeSourceAutoRefresh : IAsyncDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan MaximumDebounce = TimeSpan.FromSeconds(2);
    private readonly IKnowledgeSourceDirectoryWatcher watcher;
    private readonly KnowledgeSourceManager manager;
    private readonly IKnowledgeSourceStore store;
    private readonly TimeProvider time;
    private readonly ILogger<KnowledgeSourceAutoRefresh> logger;
    private readonly Func<Func<bool>?> captureAdmission;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<bool> signal = Channel.CreateBounded<bool>(1);
    private readonly ConcurrentDictionary<Guid, KnowledgeSourceRefreshIssue> issues = new();
    private readonly Dictionary<Guid, WatchRegistration> watches = [];
    private readonly Dictionary<Guid, (KnowledgeSourceDirectoryChange Kind, long Sequence)> pending = [];
    private readonly Lock gate = new();
    private readonly Task worker;
    private long lastChange;
    private long firstChange;
    private long sequence;
    private bool hasChanges;
    private bool disposed;
    private Task? stopping;

    internal KnowledgeSourceAutoRefresh(IKnowledgeSourceDirectoryWatcher watcher, KnowledgeSourceManager manager,
        IKnowledgeSourceStore store, TimeProvider time, ILogger<KnowledgeSourceAutoRefresh> logger,
        Func<Func<bool>?> captureAdmission)
    {
        this.watcher = watcher;
        this.manager = manager;
        this.store = store;
        this.time = time;
        this.logger = logger;
        this.captureAdmission = captureAdmission;
        manager.Ownership.InventoryChanged += OnInventoryChanged;
        using (ExecutionContext.SuppressFlow()) { worker = Task.Run(WatchAsync); }
        Recheck();
    }

    internal void Recheck() => signal.Writer.TryWrite(true);

    internal KnowledgeSourceRefreshIssue IssueFor(Guid id) => issues.GetValueOrDefault(id);

    private void OnInventoryChanged(object? sender, EventArgs args) => Recheck();

    private void Schedule(WatchRegistration registration, KnowledgeSourceDirectoryChange kind)
    {
        lock (gate)
        {
            if (disposed || !registration.Current) { return; }
            var id = registration.Source.Id;
            var membership = kind == KnowledgeSourceDirectoryChange.Membership
                || pending.GetValueOrDefault(id).Kind == KnowledgeSourceDirectoryChange.Membership;
            pending[id] = (membership ? KnowledgeSourceDirectoryChange.Membership : KnowledgeSourceDirectoryChange.Contents, ++sequence);
            lastChange = time.GetTimestamp();
            if (!hasChanges) { firstChange = lastChange; }
            hasChanges = true;
        }
        Recheck();
    }

    private async Task WatchAsync()
    {
        var token = lifetime.Token;
        try
        {
            while (true)
            {
                _ = await signal.Reader.ReadAsync(token).ConfigureAwait(false);
                while (signal.Reader.TryRead(out _)) { }
                var through = await WaitForQuietAsync(token).ConfigureAwait(false);
                if (captureAdmission() is not { } eligible) { continue; }
                // Linked refresh tokens observe shutdown only after CancelAsync callbacks run, so the lifetime is
                // checked directly to stop capture as soon as disposal starts.
                bool Current() => !token.IsCancellationRequested && eligible();
                try
                {
                    await HostRequestRunner.RunAsync(RequestOrigin.HostSystem,
                        () => ReconcileAsync(through, Current, token)).ConfigureAwait(false);
                }
                catch (Exception exception) when (KnowledgeSourceManager.IsRefreshFailure(exception)
                    && !token.IsCancellationRequested)
                { ReconcileFailed(logger, exception.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            foreach (var registration in watches.Values) { Retire(registration); }
            watches.Clear();
        }
    }

    private async Task<long> WaitForQuietAsync(CancellationToken token)
    {
        while (true)
        {
            TimeSpan delay;
            lock (gate)
            {
                var quiet = Debounce - time.GetElapsedTime(lastChange);
                var maximum = MaximumDebounce - time.GetElapsedTime(firstChange);
                delay = !hasChanges ? TimeSpan.Zero : quiet < maximum ? quiet : maximum;
                if (delay <= TimeSpan.Zero)
                {
                    hasChanges = false;
                    return sequence;
                }
            }
            await Task.Delay(delay, time, token).ConfigureAwait(false);
        }
    }

    private async Task ReconcileAsync(long through, Func<bool> current, CancellationToken token)
    {
        var sources = (await store.ListAsync(token).ConfigureAwait(false))
            .Where(source => source.State is KnowledgeSourceState.Enabled or KnowledgeSourceState.AutomaticRefreshPending)
            .ToDictionary(source => source.Id);
        if (!current()) { return; }

        foreach (var id in watches.Keys.Where(id => !sources.ContainsKey(id)).ToArray())
        {
            Retire(watches[id], discardPending: true);
            watches.Remove(id);
            _ = issues.TryRemove(id, out _);
        }
        foreach (var source in sources.Values)
        {
            token.ThrowIfCancellationRequested();
            if (!current()) { return; }
            if (!watches.TryGetValue(source.Id, out var registration))
            {
                registration = Open(source, reconcileOnly: true, token);
            }
            var recovered = source.Version > registration.LastObservedVersion && source.State == KnowledgeSourceState.Enabled
                && issues.TryRemove(source.Id, out _);
            if (recovered) { manager.Ownership.NotifyInventoryChanged(); }
            registration.LastObservedVersion = source.Version;
            var changed = TakePending(source.Id, through, out var change);
            if (recovered || changed && change == KnowledgeSourceDirectoryChange.Membership
                || !registration.Source.Folder.Directories.SequenceEqual(source.Folder.Directories))
            {
                Retire(registration);
                registration = Open(source, recovered || registration.ReconcileOnly, token);
            }
            if (!changed && !registration.ReconcileOnly) { continue; }
            var result = await manager.RefreshAutomaticallyAsync(source, !changed, current, token).ConfigureAwait(false);
            if (result == KnowledgeSourceRefreshIssue.Busy || result == KnowledgeSourceRefreshIssue.Interrupted && !current())
            {
                if (changed) { Schedule(registration, change); }
                else if (current()) { await Task.Delay(Debounce, time, token).ConfigureAwait(false); Recheck(); }
                continue;
            }
            registration.ReconcileOnly = false;
            if (result == KnowledgeSourceRefreshIssue.None)
            {
                _ = issues.TryRemove(source.Id, out _);
                if (source.State == KnowledgeSourceState.AutomaticRefreshPending)
                {
                    // Access recovery can make previously unwatched directories readable again.
                    Retire(registration);
                    watches.Remove(source.Id);
                }
            }
            else
            {
                issues[source.Id] = result;
                SourceRefreshFailed(logger, result);
            }
            manager.Ownership.NotifyInventoryChanged();
        }
    }

    private bool TakePending(Guid id, long through, out KnowledgeSourceDirectoryChange change)
    {
        lock (gate)
        {
            if (pending.TryGetValue(id, out var observation) && observation.Sequence <= through)
            {
                change = observation.Kind;
                return pending.Remove(id);
            }
            change = default;
            return false;
        }
    }

    private WatchRegistration Open(KnowledgeSource source, bool reconcileOnly, CancellationToken token)
    {
        var registration = new WatchRegistration(source, reconcileOnly);
        watches[source.Id] = registration;
        try { registration.Watcher = watcher.Watch(source.Folder, kind => Schedule(registration, kind), token); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ReconcileFailed(logger, exception.GetType().Name);
            registration.ReconcileOnly = true;
        }
        return registration;
    }

    private void Retire(WatchRegistration registration, bool discardPending = false)
    {
        lock (gate)
        {
            registration.Current = false;
            if (discardPending) { _ = pending.Remove(registration.Source.Id); }
        }
        registration.Watcher?.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            disposed = true;
            return new ValueTask(stopping ??= StopAsync());
        }
    }

    private async Task StopAsync()
    {
        manager.Ownership.InventoryChanged -= OnInventoryChanged;
        await lifetime.CancelAsync().ConfigureAwait(false);
        #pragma warning disable VSTHRD003 // The owned worker starts on the thread pool and never joins the caller.
        try { await worker.ConfigureAwait(false); }
        #pragma warning restore VSTHRD003
        finally
        {
            manager.Dispose();
            lifetime.Dispose();
        }
    }

    private sealed class WatchRegistration(KnowledgeSource source, bool reconcileOnly)
    {
        internal KnowledgeSource Source { get; } = source;
        internal long LastObservedVersion { get; set; } = source.Version;
        internal bool ReconcileOnly { get; set; } = reconcileOnly;
        internal bool Current { get; set; } = true;
        internal IDisposable? Watcher { get; set; }
    }
}
