using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSegmentedEvidenceSink
{
    private readonly Lock priority = new();
    private CancellationTokenSource? preparation;
    private int foregroundWaiters;
    private int preparationPosition;

    private Lock.Scope EnterForeground()
    {
        // Register before waiting on the store. The private unit token is only polled by storage.
        lock (priority)
        {
            foregroundWaiters++;
            preparation?.Cancel();
        }
        try { return gate.EnterScope(); }
        finally { lock (priority) { foregroundWaiters--; } }
    }

    public async Task PrepareHistoryAsync(CancellationToken cancellationToken)
    {
        var owner = HostActivity.RequireCurrent();
        if (owner.Activity!.IsStopped || owner.Request.Origin != RequestOrigin.HostSystem)
        {
            throw new InvalidOperationException("Only the running host can prepare sealed evidence.");
        }

        var clock = time ?? TimeProvider.System;
        using var budget = new CancellationTokenSource(TimeSpan.FromMinutes(2), clock);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(budget.Token, cancellationToken);
        var rest = TimeSpan.FromSeconds(1);
        try
        {
            for (var attempt = 0; attempt < 2 * MaximumSegments; attempt++)
            {
                await Task.Delay(rest, clock, lifetime.Token).ConfigureAwait(false);
                var started = clock.GetTimestamp();
                if (!TryPrepareNext(null, lifetime.Token)) { return; }
                // One connection, no nested row workers, and at least twice the elapsed work time off.
                rest = TimeSpan.FromMilliseconds(Math.Max(100, 2 * clock.GetElapsedTime(started).TotalMilliseconds));
            }
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Budget exhaustion leaves the rest to demand validation.
        }
    }

    internal bool TryPrepareNext(Action<WaitHandle>? admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var unit = CancellationTokenSource.CreateLinkedTokenSource(token);
        lock (priority)
        {
            if (foregroundWaiters != 0 || !gate.TryEnter()) { return true; }
            preparation = unit;
        }
        try
        {
            RequireAvailable();
            for (var visited = 0; visited < segments.Count; visited++)
            {
                var segment = segments[preparationPosition];
                preparationPosition = (preparationPosition + 1) % segments.Count;
                if (!segment.Entry.Sealed || segment.Sink.HasReadProof(segment.Entry.DatabaseDigest!)) { continue; }
                try
                {
                    VerifyInventory();
                    admitted?.Invoke(unit.Token.WaitHandle);
                    segment.PrepareRead(unit.Token);
                    VerifyInventory();
                    lock (priority) { unit.Token.ThrowIfCancellationRequested(); }
                    return true;
                }
                catch
                {
                    // The store gate prevents use of the provisional proof until the final recheck.
                    segment.Sink.ForgetReadProof();
                    throw;
                }
            }
            return false;
        }
        catch (OperationCanceledException) when (unit.IsCancellationRequested && !token.IsCancellationRequested)
        {
            return true;
        }
        finally
        {
            lock (priority) { preparation = null; }
            gate.Exit();
        }
    }
}
