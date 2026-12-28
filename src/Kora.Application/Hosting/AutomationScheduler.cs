using System.Threading.Channels;
using Kora.Core.Automations;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Hosting;

internal sealed partial class AutomationScheduler(AutomationLedger ledger, IAutomationAdmission admission,
    IAutomationDispatcher dispatcher, Func<ProviderService, ProviderCapabilityCatalogue> catalogue,
    TimeProvider time, ILogger<AutomationScheduler> logger) : IAutomationService, IAsyncDisposable
{
    private readonly Lock lifecycle = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<Guid, Task> running = [];
    private readonly Channel<bool> checks = Channel.CreateBounded<bool>(1);
    private Task? worker;
    private Task? shutdown;

    public event EventHandler? Changed;

    public void Start()
    {
        lock (lifecycle)
        {
            ObjectDisposedException.ThrowIf(shutdown is not null, this);
            if (worker is not null) { return; }
            using (ExecutionContext.SuppressFlow()) { worker = Task.Run(WatchAsync); }
        }
        RequestCheck();
    }

    public void RequestCheck() => checks.Writer.TryWrite(true);

    private async Task WatchAsync()
    {
        var token = lifetime.Token;
        await using var timer = time.CreateTimer(_ => RequestCheck(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        try
        {
            while (true)
            {
                await checks.Reader.ReadAsync(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                try { await ReconcileAsync(token).ConfigureAwait(false); }
                catch (Exception error) when (IsOperational(error)) { SchedulingFailed(error.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    internal async Task ReconcileAsync(CancellationToken token)
    {
        if (!admission.CanDispatch) { return; }
        await gate.WaitAsync(token).ConfigureAwait(false);
        var changed = false;
        try
        {
            foreach (var completed in running.Where(pair => pair.Value.IsCompleted).ToArray())
            {
                running.Remove(completed.Key);
#pragma warning disable VSTHRD003 // Only observe completed jobs created by this scheduler.
                await completed.Value.ConfigureAwait(false);
#pragma warning restore VSTHRD003
            }
            foreach (var record in await ledger.ReadAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (!admission.CanDispatch) { break; }
                var id = record.Entry.Id;
                if (running.ContainsKey(id)) { continue; }
                var current = record;
                if (record.ClaimId is not null)
                {
                    // Startup recovery already joined/settled durable host work. A missing receipt cannot permit replay.
                    var outcome = await ledger.RecoverAsync(record.Entry.History[0], token).ConfigureAwait(false);
                    current = AutomationOccurrences.Finish(record, outcome, sameModel: true);
                    await SaveAsync(current, "automation.interrupted", () => admission.CanDispatch, token).ConfigureAwait(false);
                    changed = true;
                }
                if (AutomationOccurrences.Reconcile(current, time.GetUtcNow()) is not { } next) { continue; }
                var claim = next.ClaimId is not null;
                bool Current()
                {
                    var now = time.GetUtcNow();
                    return admission.CanDispatch && !lifetime.IsCancellationRequested && next.ConsumedUtc <= now
                        && (next.Entry.NextUtc is null || next.Entry.NextUtc > now)
                        && (now - next.ConsumedUtc <= AutomationOccurrences.Grace) == claim;
                }
                await SaveAsync(next, claim ? "automation.claim" : "automation.missed", Current, token).ConfigureAwait(false);
                if (claim) { Launch(next, manual: false); }
                changed = true;
            }
        }
        finally
        {
            gate.Release();
            if (changed) { Changed?.Invoke(this, EventArgs.Empty); }
        }
    }

    private Task SaveAsync(AutomationRecord record, string action, Func<bool> admitted, CancellationToken token) =>
        ledger.CommitAsync(new(record.Entry.Id, record.Entry.Revision - 1, record, action), null, admitted, token);

    private void Launch(AutomationRecord record, bool manual)
    {
        var entry = record.Entry;
        var dispatch = new AutomationDispatch(entry.Id, record.ClaimId!.Value, entry.Draft.Prompt, entry.Draft.Model,
            entry.History[0].DueUtc, manual, manual ? null : record.BlockedSessionId);
        using (ExecutionContext.SuppressFlow())
        {
            running[entry.Id] = Task.Run(() => DispatchAsync(dispatch, entry.Draft, entry.Paused));
        }
    }

    private async Task DispatchAsync(AutomationDispatch request, AutomationDraft draft, bool paused)
    {
        var token = lifetime.Token;
        var outcome = AutomationRunStatus.NotSubmitted;
        async Task BindAsync(HostId<SessionIdentity> session, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var current = await FindClaimAsync(request, cancellationToken).ConfigureAwait(false);
                // Skip advances the next occurrence and revision, but does not revoke the current claim.
                if (current is null || current.Entry.Draft != draft || current.Entry.Paused != paused
                    || current.Entry.History[0].DueUtc != request.DueUtc)
                { throw new InvalidOperationException("The automation changed before the session could start."); }
                await SaveAsync(AutomationOccurrences.Bind(current, session), "automation.bind",
                    () => admission.CanDispatch && !token.IsCancellationRequested, cancellationToken).ConfigureAwait(false);
            }
            finally { gate.Release(); }
            Changed?.Invoke(this, EventArgs.Empty);
            // Submission is possible only once the dispatcher has successfully awaited this callback.
            outcome = AutomationRunStatus.Uncertain;
        }
        try
        {
            if (admission.CanDispatch && !token.IsCancellationRequested)
            {
                outcome = (await dispatcher.DispatchAsync(request, BindAsync, token).ConfigureAwait(false)).Status;
            }
        }
        catch (OperationCanceledException) { DispatchStopped(nameof(OperationCanceledException), outcome); }
        catch (Exception error) when (IsOperational(error)) { DispatchStopped(error.GetType().Name, outcome); }
        try
        {
            await gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (await FindClaimAsync(request, CancellationToken.None).ConfigureAwait(false) is { } record)
                {
                    var terminal = AutomationOccurrences.Finish(record, outcome,
                        AutomationDraft.SamePinnedModel(record.Entry.Draft.Model, request.Model));
                    await SaveAsync(terminal, "automation.finish", () => admission.CanDispatch, CancellationToken.None).ConfigureAwait(false);
                }
            }
            finally { gate.Release(); }
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error) when (IsOperational(error)) { SchedulingFailed(error.GetType().Name); }
        finally { RequestCheck(); }
    }

    private async Task<AutomationRecord?> FindClaimAsync(AutomationDispatch request, CancellationToken token) =>
        (await ledger.ReadAsync(token).ConfigureAwait(false)).SingleOrDefault(record =>
            record.Entry.Id == request.AutomationId && record.ClaimId == request.ClaimId);

    private static bool IsOperational(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or TimeoutException;

    public Task StopAsync()
    {
        lock (lifecycle) { return shutdown ??= JoinAsync(); }
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private async Task JoinAsync()
    {
        try
        {
            await lifetime.CancelAsync().ConfigureAwait(false);
            await gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            Task[] jobs;
            try { jobs = [worker ?? Task.CompletedTask, .. running.Values]; }
            finally { gate.Release(); }
#pragma warning disable VSTHRD003 // Join the owned reconciliation loop and every dispatch before releasing resources.
            await Task.WhenAll(jobs).ConfigureAwait(false);
#pragma warning restore VSTHRD003
        }
        finally
        {
            gate.Dispose();
            lifetime.Dispose();
        }
    }
}
