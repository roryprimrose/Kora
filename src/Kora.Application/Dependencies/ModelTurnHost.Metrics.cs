using System.Runtime.ExceptionServices;

using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    private async Task<ModelProviderReply> RunMeasuredAdapterAsync(ModelTurn turn, CancellationToken token)
    {
        var started = time.GetTimestamp();
        var storage = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Storage);
        using var children = CancellationTokenSource.CreateLinkedTokenSource(token, turn.ToolIoToken);
        ModelProviderReply reply = null!;
        Exception? providerFailure = null;
        try
        {
            reply = await RunAdapterAsync(turn, children.Token).ConfigureAwait(false);
        }
        catch (Exception exception) { providerFailure = exception; }
        var elapsed = time.GetElapsedTime(started);
        if (providerFailure is not null || reply is { Outcome: ModelTurnOutcome.TimedOut })
        {
            // A provider can time out before our deadline. Retire its children, not the wait or the terminal write.
            turn.IsRunning = false;
            try { await turn.CloseToolIoAsync().ConfigureAwait(false); }
            catch (AggregateException failure)
            {
                // The cached failed join still prevents settlement. Don't replace the provider's result with it.
                Fault(logger, failure.GetType().Name);
            }
        }
        try { await RecordUsageAsync(turn, reply, elapsed, storage).ConfigureAwait(false); }
        catch (Exception storageFailure) when (providerFailure is not null)
        { throw new AggregateException(providerFailure, storageFailure); }
        if (providerFailure is not null) { ExceptionDispatchInfo.Throw(providerFailure); }
        return reply;
    }

    private async Task RecordUsageAsync(ModelTurn turn, ModelProviderReply? reply, TimeSpan elapsed, Func<HostActivity> storage)
    {
        using var observation = HostActivity.Current is { Activity.IsStopped: false, Outcome: HostOperationOutcome.Unknown }
            ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Storage) : storage();
        try
        {
            await metrics.RecordAsync(turn.Provenance, turn.Profile, reply, elapsed).ConfigureAwait(false);
            observation.Complete(HostOperationOutcome.Completed);
        }
        catch
        {
            observation.Complete(HostOperationOutcome.Unknown);
            throw;
        }
    }
}
