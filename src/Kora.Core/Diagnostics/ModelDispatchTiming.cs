using System.Diagnostics.Metrics;

namespace Kora.Core.Diagnostics;

/// <summary>Opt-in local measurements. A listener can correlate with the ambient host activity, never metric labels.</summary>
public sealed class ModelDispatchTiming : IDisposable
{
    private static readonly Meter Meter = new("Kora.ModelDispatch", "1.0.0");
    private static readonly Histogram<double> Durations = Meter.CreateHistogram<double>("kora.model.dispatch.duration", "ms");
    private readonly ModelDispatchStage stage;
    private readonly CancellationToken token;
    private readonly TimeProvider time;
    private readonly long started;
    private bool ended;

    private ModelDispatchTiming(ModelDispatchStage stage, TimeProvider time, CancellationToken token)
    {
        this.stage = stage;
        this.token = token;
        this.time = time;
        started = time.GetTimestamp();
    }

    public static Instrument Instrument => Durations;

    public static ModelDispatchTiming? Begin(ModelDispatchStage stage, CancellationToken token, TimeProvider? time = null)
    {
        if (!Enum.IsDefined(stage)) { throw new ArgumentOutOfRangeException(nameof(stage)); }
        return Durations.Enabled && HostActivity.Current is not null ? new(stage, time ?? TimeProvider.System, token) : null;
    }

    public void Complete() => End(HostOperationOutcome.Completed);

    public void Dispose() => End(token.IsCancellationRequested ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);

    private void End(HostOperationOutcome outcome)
    {
        if (ended) { return; }
        ended = true;
        Durations.Record(time.GetElapsedTime(started).TotalMilliseconds,
            new("stage", stage.ToString()), new("outcome", outcome.ToString()));
    }
}
