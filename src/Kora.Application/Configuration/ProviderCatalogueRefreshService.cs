using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

/// <summary>Owns process-local model metadata, never account, permission or turn authority.</summary>
public sealed partial class ProviderCatalogueRefreshService(
    IProviderCapabilityRefresh source, TimeProvider time, ILogger<ProviderCatalogueRefreshService> logger)
    : IHostedService, IProviderCapabilityCatalogue, IProviderCapabilityRefresh, IAsyncDisposable
{
    private static IReadOnlyList<ProviderService> Services => ProviderProfileRules.ActiveServices;
    private readonly Lock gate = new();
    private readonly SemaphoreSlim signal = new(0, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly HashSet<ProviderService> pending = [];
    private readonly Dictionary<ProviderCatalogueModel, DateTimeOffset> firstSeen = [];
    internal LocalModelDiscovery? Discovery { get; init; }
    private readonly Dictionary<ProviderService, List<TaskCompletionSource<ProviderCatalogueObservation>>> waiters = [];
    private readonly Dictionary<ProviderService, ProviderCatalogueServiceState> states = Services.ToDictionary(
        service => service, service => new ProviderCatalogueServiceState(service, ProviderCatalogueRefreshPhase.NotLoaded, null, null));
    private Func<ProviderCatalogueAdmission> admission = static () => new(false, null);
    private Func<ProviderCapabilityCatalogue, bool> remainsCurrent = static _ => true;
    private Func<ProviderService, ProviderCapabilityCatalogue?>? scheduledSource;
    private ProviderCatalogueAdmission observedAdmission = new(false, null);
    private ProviderCatalogueObservation observation = Empty(time.GetUtcNow());
    private HashSet<ProviderService> refreshing = [];
    private CancellationTokenSource? operationCancellation;
    private TaskCompletionSource? operationCompletion;
    private PeriodicTimer? timer;
    private Task worker = Task.CompletedTask;
    private Task ticking = Task.CompletedTask;
    private Task? stopping;
    private long generation;
    private long epoch;
    private DateTimeOffset? completedAt;
    private bool started;
    private bool paused;
    private bool stopped;
    private bool disposed;

    public event EventHandler? Changed;
    public bool IsPreparationAvailable { get { lock (gate) { return started && !paused && !stopped; } } }

    internal bool? ScheduledExecutionEnabled(ProviderService service)
    {
        lock (gate)
        {
            var current = admission();
            return !started || paused || stopped || current.Execution is null ? null : current.ExecutionEnabled(service);
        }
    }

    // Never publish a locked observation to the picker or refresh unrelated services for a scheduled request.
    internal async Task<(ProviderCatalogueObservation Observation, Func<bool> Current)> ObserveScheduled(
        ProviderProfileTuple model, Func<bool> owned, CancellationToken token)
    {
        var service = model.Service;
        bool Current()
        {
            lock (gate)
            {
                // The selected source can invalidate the picker cache as it publishes this very observation.
                return started && !paused && !stopped && owned() && admission().ExecutionEnabled(service);
            }
        }
        if (!Current()) { throw new InvalidOperationException("Scheduled model execution is not enabled."); }
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Runtime);
        try
        {
            // Capture a run-scoped observation even when the picker is currently open. Closing private
            // presentation clears the picker, not a still-live scheduled provider lease.
            ProviderCatalogueObservation? cached;
            lock (gate) { cached = admission().Allows(service) ? Get().Observation : null; }
            var result = cached ?? await source.RefreshAsync(service, Current, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var selected = result.For(service);
            var binding = ProviderProfileRules.Resolve(model, selected, time.GetUtcNow())?.Binding;
            bool Valid()
            {
                lock (gate)
                {
                    // Unlock may resume normal metadata refresh. It cannot renew this captured account or lease.
                    var now = time.GetUtcNow();
                    if (!Current() || !selected.IsCurrent(now) || !remainsCurrent(selected)) { return false; }
                    if (scheduledSource is null) { return true; }
                    var latest = scheduledSource(service);
                    return ReferenceEquals(latest, selected) || latest is not null && binding is not null
                        && ProviderProfileRules.Resolve(model, latest, now)?.Binding == binding;
                }
            }
            if (!Current() || selected.IsCurrent(time.GetUtcNow()) && !Valid())
            { throw new InvalidOperationException("The scheduled service changed during metadata observation."); }
            activity.Complete(HostOperationOutcome.Completed);
            return (result, Valid);
        }
        catch (OperationCanceledException)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        catch
        {
            activity.Complete(HostOperationOutcome.Failed);
            throw;
        }
    }

    public async Task<bool> WaitForMetadataAsync(CancellationToken token)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Observe(object? sender, EventArgs args)
        {
            lock (gate)
            {
                if (!started || paused || stopped) { completion.TrySetResult(false); }
                else if (!states.Values.Any(item => item.Phase is ProviderCatalogueRefreshPhase.NotLoaded or ProviderCatalogueRefreshPhase.Refreshing))
                { completion.TrySetResult(true); }
            }
        }
        Changed += Observe;
        try { Observe(null, EventArgs.Empty); return await completion.Task.WaitAsync(token).ConfigureAwait(false); }
        finally { Changed -= Observe; }
    }

    public void RecheckAfterCurrent(ProviderService service)
    {
        if (!Services.Contains(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        lock (gate)
        {
            if (stopped) { return; }
            pending.Add(service);
            if (!paused) { Wake(); }
        }
    }

    // Page entry is demand for missing metadata, not a forced refresh or a second discovery owner.
    internal void RequestMissing(ProviderService service)
    {
        if (!Services.Contains(service))
        { throw new ArgumentOutOfRangeException(nameof(service)); }
        lock (gate)
        {
            if (!started || paused || stopped || !admission().Allows(service) || refreshing.Contains(service)
                || pending.Contains(service)) { return; }
            var current = observation.For(service);
            if (current.IsCurrent(time.GetUtcNow()) && remainsCurrent(current)
                && (service != ProviderService.Local || observation.Installation == LocalProviderInstallation.Installed))
            { return; }
            pending.Add(service);
            states[service] = states[service] with { Phase = ProviderCatalogueRefreshPhase.Refreshing, Failure = null };
            Wake();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void BindAdmission(Func<ProviderCatalogueAdmission> read, Func<ProviderCapabilityCatalogue, bool> current,
        Func<ProviderService, ProviderCapabilityCatalogue?>? readScheduledSource = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(current);
        lock (gate) { admission = read; remainsCurrent = current; scheduledSource = readScheduledSource; }
        RevalidateAdmission();
    }

    public ProviderCatalogueRefreshState Get()
    {
        lock (gate)
        {
            var allowed = stopped ? new ProviderCatalogueAdmission(false, null) : admission();
            var now = time.GetUtcNow();
            var catalogues = observation.Catalogues.Select(current => allowed.Allows(current.Service)
                && (current.IsCurrent(now) && remainsCurrent(current)
                    || current.Status == ProviderCatalogueStatus.AuthenticationRequired && current.ObservedAt <= now && now < current.ValidUntil)
                    ? current : Unavailable(current.Service, now)).ToArray();
            var visible = Services.Select(service => !allowed.PrivateHostAvailable
                ? new ProviderCatalogueServiceState(service, ProviderCatalogueRefreshPhase.WaitingForAdmission, null, null)
                : states[service].Phase == ProviderCatalogueRefreshPhase.Current && !catalogues.Single(item => item.Service == service).IsCurrent(now)
                    ? states[service] with { Phase = ProviderCatalogueRefreshPhase.Unavailable } : states[service]).ToArray();
            return new(generation, new(observation.Installation, catalogues, firstSeen), Array.AsReadOnly(visible));
        }
    }

    public Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Get().Observation);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(stopped, this);
            if (started) { return Task.CompletedTask; }
            started = true;
            pending.UnionWith(Services);
            timer = new(TimeSpan.FromMinutes(15), time);
            // Neither initial I/O nor a synchronously completing source runs on the desktop startup thread.
            using (ExecutionContext.SuppressFlow())
            {
                worker = Task.Run(RunAsync, CancellationToken.None);
                ticking = Task.Run(TickAsync, CancellationToken.None);
            }
            Wake();
        }
        return Task.CompletedTask;
    }

    public void RevalidateAdmission()
    {
        var changed = false;
        lock (gate)
        {
            if (stopped) { return; }
            var current = admission();
            if (current != observedAdmission)
            {
                changed = true;
                if (observation.Catalogues.Any(item => item.Status == ProviderCatalogueStatus.Current)) { generation++; }
                observedAdmission = current;
                epoch++;
                operationCancellation?.Cancel();
                foreach (var service in Services)
                {
                    if (!current.Allows(service))
                    {
                        Replace(service, Unavailable(service, time.GetUtcNow()));
                        states[service] = new(service, ProviderCatalogueRefreshPhase.WaitingForAdmission, null, null);
                    }
                    else if (states[service].LastSuccessful is null)
                    { states[service] = states[service] with { Phase = ProviderCatalogueRefreshPhase.NotLoaded }; }
                }
                pending.UnionWith(Services);
            }
            if (started && !paused && pending.Any(current.Allows)) { Wake(); }
        }
        if (changed) { Changed?.Invoke(this, EventArgs.Empty); }
    }

    public void Invalidate(ProviderService service)
    {
        if (!Services.Contains(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        lock (gate)
        {
            if (stopped) { return; }
            if (observation.For(service).Status == ProviderCatalogueStatus.Current) { generation++; }
            epoch++;
            operationCancellation?.Cancel();
            Replace(service, Unavailable(service, time.GetUtcNow()));
            states[service] = new(service, admission().Allows(service)
                ? ProviderCatalogueRefreshPhase.NotLoaded : ProviderCatalogueRefreshPhase.WaitingForAdmission, null, null);
            pending.Add(service);
            if (started && !paused) { Wake(); }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task<ProviderCatalogueObservation> RefreshAsync(ProviderService service, Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Services.Contains(service)) { throw new ArgumentOutOfRangeException(nameof(service)); }
        var issuer = HostActivity.RequireCurrent();
        if (issuer.Request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || issuer.Request.InvocationId is not null || !admitted())
        { throw new InvalidOperationException("Model catalogue refresh requires original private user input."); }
        Task<ProviderCatalogueObservation> result;
        lock (gate)
        {
            if (!started || stopped || paused || !admission().Allows(service))
            { throw new InvalidOperationException("Model catalogue refresh is held by private host or model settings."); }
            var completion = new TaskCompletionSource<ProviderCatalogueObservation>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!waiters.TryGetValue(service, out var list)) { waiters.Add(service, list = []); }
            list.Add(completion);
            if (!refreshing.Contains(service))
            {
                pending.Add(service);
                states[service] = states[service] with { Phase = ProviderCatalogueRefreshPhase.Refreshing, Failure = null };
                Wake();
            }
            result = completion.Task;
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return JoinManualAsync(result, admitted, token);
    }

    private static async Task<ProviderCatalogueObservation> JoinManualAsync(Task<ProviderCatalogueObservation> operation,
        Func<bool> admitted, CancellationToken token)
    {
        var result = await operation.WaitAsync(token).ConfigureAwait(false);
        if (!admitted()) { throw new InvalidOperationException("Model catalogue refresh lost original private input."); }
        return result;
    }

    public async Task PauseAndJoinAsync()
    {
        Task join;
        lock (gate)
        {
            if (stopped) { return; }
            paused = true;
            epoch++;
            operationCancellation?.Cancel();
            join = operationCompletion?.Task ?? Task.CompletedTask;
        }
        Changed?.Invoke(this, EventArgs.Empty);
#pragma warning disable VSTHRD003 // Join this owner's cancelled refresh, not an external operation.
        await join.ConfigureAwait(false);
#pragma warning restore VSTHRD003
    }

    public void Resume()
    {
        lock (gate)
        {
            if (stopped || !paused) { return; }
            paused = false;
            if (pending.Any(admission().Allows)) { Wake(); }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        lock (gate) { return stopping ??= StopOwnedAsync(); }
    }

    private async Task StopOwnedAsync()
    {
        lock (gate) { stopped = true; epoch++; operationCancellation?.Cancel(); }
        Changed?.Invoke(this, EventArgs.Empty);
        await lifetime.CancelAsync().ConfigureAwait(false);
        timer?.Dispose();
#pragma warning disable VSTHRD003 // Join both owned loops before releasing their resources.
        await Task.WhenAll(worker, ticking).ConfigureAwait(false);
#pragma warning restore VSTHRD003
        lock (gate)
        {
            foreach (var waiter in waiters.Values.SelectMany(list => list)) { waiter.TrySetCanceled(lifetime.Token); }
            waiters.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        lock (gate)
        {
            if (!disposed) { disposed = true; signal.Dispose(); lifetime.Dispose(); }
        }
        GC.SuppressFinalize(this);
    }

    private async Task TickAsync()
    {
        using var cancellation = lifetime.Token.Register(() => timer!.Dispose());
        while (await timer!.WaitForNextTickAsync().ConfigureAwait(false))
        {
            lock (gate)
            {
                if (completedAt >= time.GetUtcNow()) { continue; }
                pending.UnionWith(Services.Except(refreshing));
                if (!paused) { Wake(); }
            }
        }
    }

    private async Task RunAsync()
    {
        try
        {
            while (true)
            {
                await signal.WaitAsync(lifetime.Token).ConfigureAwait(false);
                ProviderService[] batch;
                long expected;
                CancellationTokenSource cancellation;
                lock (gate)
                {
                    if (paused || stopped) { continue; }
                    var allowed = admission();
                    batch = pending.Where(allowed.Allows).ToArray();
                    if (batch.Length == 0) { continue; }
                    pending.ExceptWith(batch);
                    refreshing = [.. batch];
                    expected = epoch;
                    cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                    operationCancellation = cancellation;
                    operationCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    foreach (var service in batch)
                    { states[service] = states[service] with { Phase = ProviderCatalogueRefreshPhase.Refreshing, Failure = null }; }
                }

                var results = new Dictionary<ProviderService, ProviderCatalogueObservation>();
                var failures = new Dictionary<ProviderService, Exception>();
                try
                {
                    Changed?.Invoke(this, EventArgs.Empty);
                    foreach (var service in batch)
                    {
                        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                            HostActivityLayer.Application, HostOperation.Runtime);
                        bool Current()
                        {
                            lock (gate) { return !stopped && !paused && epoch == expected && admission().Allows(service); }
                        }
                        try
                        {
                            results.Add(service, await source.RefreshAsync(service, Current, cancellation.Token).ConfigureAwait(false));
                            cancellation.Token.ThrowIfCancellationRequested();
                            if (!Current()) { throw new OperationCanceledException(cancellation.Token); }
                            activity.Complete(HostOperationOutcome.Completed);
                        }
                        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                        { activity.Complete(HostOperationOutcome.Cancelled); break; }
                        catch (Exception exception) when (exception is not OutOfMemoryException)
                        {
                            failures.Add(service, exception);
                            RefreshFailed(logger, exception.GetType().Name, service);
                            activity.Complete(HostOperationOutcome.Failed);
                        }
                    }
                    var checkedAt = time.GetUtcNow();
                    var discoveries = Discover(results, checkedAt, expected);
                    lock (gate)
                    {
                        if (!stopped && !paused && epoch == expected && !cancellation.IsCancellationRequested)
                        {
                            foreach (var service in batch)
                            {
                                if (results.TryGetValue(service, out var result))
                                {
                                    var current = result.For(service);
                                    var matches = remainsCurrent(current);
                                    if (matches) { pending.Remove(service); }
                                    if (!admission().Allows(service) || current.IsCurrent(time.GetUtcNow()) && !matches)
                                    { current = Unavailable(service, time.GetUtcNow()); }
                                    Replace(service, current, service == ProviderService.Local ? result.Installation : null);
                                    foreach (var model in current.Models)
                                    {
                                        if (discoveries.TryGetValue(model, out var date)) { firstSeen.Add(model, date); }
                                    }
                                    states[service] = new(service, current.IsCurrent(time.GetUtcNow())
                                        ? ProviderCatalogueRefreshPhase.Current : ProviderCatalogueRefreshPhase.Unavailable,
                                        current.IsCurrent(time.GetUtcNow()) ? current : null, null) { CheckedAt = checkedAt };
                                }
                                else
                                {
                                    states[service] = states[service] with
                                    {
                                        Phase = ProviderCatalogueRefreshPhase.Failed,
                                        CheckedAt = checkedAt,
                                        Failure = states[service].LastSuccessful is { } previous && previous.IsCurrent(time.GetUtcNow())
                                            && remainsCurrent(previous)
                                            ? "The model list couldn't be refreshed. The last checked list remains available while valid. Use Refresh to check again."
                                            : "The model list couldn't be refreshed, so current choices are unavailable. Use Refresh to check again.",
                                    };
                                }
                            }
                            generation++;
                        }
                        else if (!stopped) { pending.UnionWith(batch); }
                    }
                    Changed?.Invoke(this, EventArgs.Empty);
                }
                finally
                {
                    lock (gate)
                    {
                        foreach (var service in batch)
                        {
                            if (!waiters.Remove(service, out var list)) { continue; }
                            foreach (var waiter in list)
                            {
                                if (cancellation.IsCancellationRequested || epoch != expected) { waiter.TrySetCanceled(cancellation.Token); }
                                else if (failures.TryGetValue(service, out var failure)) { waiter.TrySetException(failure); }
                                else { waiter.TrySetResult(Get().Observation); }
                            }
                        }
                        refreshing = [];
                        completedAt = time.GetUtcNow();
                        operationCancellation = null;
                        operationCompletion!.TrySetResult();
                        operationCompletion = null;
                        cancellation.Dispose();
                    }
                }
                bool publish;
                lock (gate) { publish = !stopped; }
                if (publish) { Changed?.Invoke(this, EventArgs.Empty); }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    private Dictionary<ProviderCatalogueModel, DateTimeOffset> Discover(
        Dictionary<ProviderService, ProviderCatalogueObservation> results, DateTimeOffset checkedAt, long expected)
    {
        var dates = new Dictionary<ProviderCatalogueModel, DateTimeOffset>();
        if (Discovery is null) { return dates; }
        foreach (var (service, result) in results)
        {
            if (service == ProviderService.Claude
                || service == ProviderService.Local && result.Installation != LocalProviderInstallation.Installed) { continue; }
            var catalogue = result.For(service);
            bool Admitted()
            {
                lock (gate)
                {
                    return epoch == expected && admission().Allows(service)
                        && catalogue.IsCurrent(time.GetUtcNow()) && remainsCurrent(catalogue);
                }
            }
            if (!Admitted()) { continue; }
            try
            {
                foreach (var (model, date) in Discovery.Observe(catalogue, checkedAt, Admitted)) { dates.Add(model, date); }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                DiscoveryUnavailable(logger, exception.GetType().Name, service);
            }
        }
        return dates;
    }

    private void Wake()
    {
        if (signal.CurrentCount == 0) { signal.Release(); }
    }

    private void Replace(ProviderService service, ProviderCapabilityCatalogue current, LocalProviderInstallation? installation = null)
    {
        foreach (var model in observation.For(service).Models) { firstSeen.Remove(model); }
        observation = new(installation ?? observation.Installation,
            observation.Catalogues.Select(item => item.Service == service ? current : item).ToArray());
    }

    private static ProviderCapabilityCatalogue Unavailable(ProviderService service, DateTimeOffset now) =>
        new(service, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), []);

    private static ProviderCatalogueObservation Empty(DateTimeOffset now) =>
        new(LocalProviderInstallation.Unknown, Services.Append(ProviderService.Codex).Select(service => Unavailable(service, now)).ToArray());
}
