using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Maintenance;
using Kora.Core.Storage;

namespace Kora.Application.Maintenance;

public sealed partial class MaintenanceCommands(MaintenanceViewModel state, ISessionWorkspaceStore workspace,
    IMaintenanceControlSessionStore sessions, HostTaskCoordinator tasks) : IMaintenanceCommands, IApplicationMaintenance, IApplicationMaintenanceMcp, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Lock disposalGate = new();
    private Task? disposal;
    private WorkSessionAuthorization? session;
    private bool unavailable;
    private bool disposed;
    private long voiceReviewRevision;
    private VoiceReview? voiceReview;

    private sealed record VoiceReview(MaintenanceCommandParser.Request Request, MaintenanceViewModel.CachedTarget Target,
        DateTimeOffset Deadline, Func<bool> Admitted);

    public async Task<string> ExecuteReviewedAsync(MaintenanceCommandParser.Request command, RequestOrigin origin,
        Func<bool> eligible, Func<string, Func<bool>, CancellationToken, Task> speak, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var attempt = Interlocked.Increment(ref voiceReviewRevision);
        var previous = Interlocked.Exchange(ref voiceReview, null);
        if (origin != RequestOrigin.ActivatedVoice || HostActivity.Current is not null
            || command.Command != MaintenanceCommand.Interval && command.IntervalHours is not null)
        { throw new InvalidOperationException("Reviewed maintenance requires new original activated voice input."); }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        var token = linked.Token;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            bool Admitted() => !disposed && !unavailable && eligible()
                && Volatile.Read(ref voiceReviewRevision) == attempt;
            if (!Admitted()) { throw new InvalidOperationException("Maintenance voice admission changed."); }
            var authority = await EnsureControlSessionAsync(origin, Admitted, token).ConfigureAwait(false);
            var request = new HostRequest(new(Guid.NewGuid()), authority.SessionId, new(Guid.NewGuid()), origin);
            using var operation = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            var intent = await workspace.RecordControlIntentAsync(request, token).ConfigureAwait(false);
            var terminal = false;
            var readbackCommitted = false;
            Func<bool>? reviewedCurrent = null;
            try
            {
                string output;
                await RevalidateAsync();
                if (command.Command == MaintenanceCommand.Cancel)
                { output = "Maintenance voice review cancelled. No browser, check or setting action performed."; }
                else if (command.Command == MaintenanceCommand.Confirm)
                {
                    if (previous is null || !previous.Admitted() || !state.IsVoiceTargetCurrent(previous.Target, previous.Deadline))
                    { throw new InvalidOperationException("The original spoken maintenance review is missing, expired or changed. Review again."); }
                    output = await state.ApplyVoiceActionAsync(previous.Request, previous.Target,
                        () => Admitted() && previous.Admitted() && state.IsVoiceReviewUnexpired(previous.Deadline),
                        RevalidateAsync, token).ConfigureAwait(false);
                }
                else
                {
                    var target = state.CaptureCachedTarget();
                    var deadline = state.VoiceReviewDeadline;
                    bool Current() => Admitted() && state.IsVoiceTargetCurrent(target, deadline);
                    reviewedCurrent = Current;
                    var text = state.ReadVoiceAction(command, target);
                    await speak(text, Current, token).ConfigureAwait(false);
                    await RevalidateAsync();
                    if (!Current()) { throw new InvalidOperationException("Maintenance target changed during spoken readback."); }
                    // The captured source excludes the per-command epoch: confirmation is a new utterance.
                    voiceReview = new(command, target, deadline, () => Volatile.Read(ref readbackCommitted) && eligible());
                    output = text;
                }
                await RevalidateAsync();
                try { await tasks.RecordOutcomeAsync(intent, HostTaskState.Succeeded, CancellationToken.None).ConfigureAwait(false); }
                catch { unavailable = true; throw; }
                terminal = true;
                await RevalidateAsync();
                if (reviewedCurrent?.Invoke() == false)
                { throw new InvalidOperationException("Maintenance review changed before its receipt completed."); }
                Volatile.Write(ref readbackCommitted, true);
                operation.Complete(HostOperationOutcome.Completed);
                return output;
            }
            catch (Exception exception)
            {
                Interlocked.Exchange(ref voiceReview, null);
                operation.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                if (!terminal) { await tasks.RecordOutcomeAsync(intent, HostTaskState.Failed, CancellationToken.None).ConfigureAwait(false); }
                throw;
            }

            async Task RevalidateAsync()
            {
                token.ThrowIfCancellationRequested();
                await sessions.WithMaintenanceControlSessionAsync(request, authority.Generation,
                    () => Admitted() ? true : throw new InvalidOperationException("Maintenance voice authority changed."),
                    token).ConfigureAwait(false);
            }
        }
        finally { gate.Release(); }
    }

    public Task<string> CheckForUpdatesAsync(ReleaseVersion? version, RequestOrigin origin,
        Func<bool> admitted, CancellationToken cancellationToken) =>
        ExecuteUpdateAsync(version, origin, admitted, cancellationToken);

    public async Task<string> RequestUpgradeAsync(ReleaseVersion? version, RequestOrigin origin,
        Func<bool> admitted, CancellationToken cancellationToken)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice) || HostActivity.Current is not null)
        { throw new InvalidOperationException("Installer launch requests require fresh original user input."); }
        using var activity = HostActivity.BeginRoot(HostRequest.Create(origin), HostActivityLayer.Application, HostOperation.Request);
        var reply = await InvokeAsync(Kora.Core.Tools.MaintenanceTools.Upgrade,
            Kora.Core.Tools.MaintenanceTools.CreateInput(version), admitted, cancellationToken).ConfigureAwait(false);
        activity.Complete(reply.Outcome == Kora.Core.Tools.CapabilityOutcome.Succeeded
            ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        return reply.Maintenance?.Message ?? "Installer was not started: " + reply.Reason + ". Review native Maintenance settings and retry.";
    }

    private async Task<string> ExecuteUpdateAsync(ReleaseVersion? version, RequestOrigin origin,
        Func<bool> eligible, CancellationToken cancellationToken)
    {
        // Establish/revalidate the same durable control session used by cached maintenance.
        await ExecuteAsync(MaintenanceCommand.Status, origin, eligible, cancellationToken).ConfigureAwait(false);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        var token = linked.Token;
        await gate.WaitAsync(token).ConfigureAwait(false);
        string output;
        try
        {
            bool Admitted() => !disposed && !unavailable && eligible();
            if (!Admitted()) { throw new InvalidOperationException("Maintenance host admission is unavailable."); }
            var authority = session!;
            var request = new HostRequest(new(Guid.NewGuid()), authority.SessionId, new(Guid.NewGuid()), origin);
            using var operation = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            var intent = await workspace.RecordControlIntentAsync(request, token).ConfigureAwait(false);
            var terminal = false;
            try
            {
                await sessions.WithMaintenanceControlSessionAsync(request, authority.Generation,
                    () => Admitted() ? true : throw new InvalidOperationException("Maintenance admission changed."), token).ConfigureAwait(false);
                output = await state.ExecuteUpdateAsync(version, Admitted, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                await sessions.WithMaintenanceControlSessionAsync(request, authority.Generation,
                    () => Admitted() ? true : throw new InvalidOperationException("Maintenance admission changed before receipt."), token).ConfigureAwait(false);
                try { await tasks.RecordOutcomeAsync(intent, HostTaskState.Succeeded, CancellationToken.None).ConfigureAwait(false); }
                catch { unavailable = true; throw; }
                terminal = true;
                token.ThrowIfCancellationRequested();
                if (!Admitted()) { throw new InvalidOperationException("Maintenance result returned after admission closed."); }
                operation.Complete(HostOperationOutcome.Completed);
            }
            catch (Exception exception)
            {
                operation.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                if (!terminal) { await tasks.RecordOutcomeAsync(intent, HostTaskState.Failed, CancellationToken.None).ConfigureAwait(false); }
                throw;
            }
        }
        finally { gate.Release(); }
        return output;
    }

    public async Task<string> ExecuteAsync(MaintenanceCommand command, RequestOrigin origin,
        Func<bool> eligible, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref voiceReviewRevision);
        Interlocked.Exchange(ref voiceReview, null);
        ObjectDisposedException.ThrowIf(disposed, this);
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || HostActivity.Current is not null || command is not (MaintenanceCommand.Status or MaintenanceCommand.Review or MaintenanceCommand.Snooze))
        {
            throw new InvalidOperationException("Cached maintenance requires new exact original user input, not ambient or model authority.");
        }
        var target = state.CaptureCachedTarget();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token);
        var token = linked.Token;
        await gate.WaitAsync(token).ConfigureAwait(false);
        string output;
        try
        {
            token.ThrowIfCancellationRequested();
            bool Admitted() => !disposed && !unavailable && eligible();
            if (!Admitted()) { throw new InvalidOperationException("Maintenance host admission is unavailable."); }
            var authority = await EnsureControlSessionAsync(origin, Admitted, token).ConfigureAwait(false);
            var request = new HostRequest(new(Guid.NewGuid()), authority.SessionId, new(Guid.NewGuid()), origin);
            using var operation = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            var admitted = await workspace.RecordControlIntentAsync(request, token).ConfigureAwait(false);
            var terminalRecorded = false;
            try
            {
                output = await sessions.WithMaintenanceControlSessionAsync(request, authority.Generation, () =>
                {
                    token.ThrowIfCancellationRequested();
                    if (!Admitted() || !ReferenceEquals(HostActivity.RequireCurrent().Request, request))
                    {
                        throw new InvalidOperationException("Maintenance original channel, ownership, privacy or call admission changed.");
                    }

                    return state.ApplyCached(command, target, request, Admitted, token);
                }, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!Admitted() || !state.IsCachedTargetCurrent(target, command))
                {
                    throw new InvalidOperationException("Maintenance admission or exact cached target changed before receipt.");
                }
                try { await tasks.RecordOutcomeAsync(admitted, HostTaskState.Succeeded, CancellationToken.None).ConfigureAwait(false); }
                catch { unavailable = true; throw; }
                terminalRecorded = true;
                token.ThrowIfCancellationRequested();
                if (!Admitted() || !state.IsCachedTargetCurrent(target, command))
                {
                    throw new InvalidOperationException("Maintenance receipt returned after admission or cache changed; no late success is presented.");
                }
                operation.Complete(HostOperationOutcome.Completed);
            }
            catch (Exception exception)
            {
                operation.Complete(exception is OperationCanceledException
                    ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
                if (!terminalRecorded)
                {
                    await tasks.RecordOutcomeAsync(admitted, HostTaskState.Failed, CancellationToken.None).ConfigureAwait(false);
                }
                throw;
            }
        }
        finally { gate.Release(); }
        return output;
    }

    public ValueTask DisposeAsync()
    {
        lock (disposalGate) { return new(disposal ??= CloseAsync()); }
    }

    private async Task CloseAsync()
    {
        disposed = true;
        Interlocked.Increment(ref voiceReviewRevision);
        Interlocked.Exchange(ref voiceReview, null);
        await lifetime.CancelAsync().ConfigureAwait(false);
        await gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        gate.Dispose();
        lifetime.Dispose();
    }
}
