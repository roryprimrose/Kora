using System.Diagnostics.Metrics;
using Kora.Core.Hosting;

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

    public static CopilotSend? BeginCopilotSend(TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        return Durations.Enabled && HostActivity.Current is { Outcome: HostOperationOutcome.Unknown } host
            ? new(host.Request, time) : null;
    }

    // The SDK can enter the handler without a host scope. Hand off only immutable stamps;
    // emit both intervals after the existing callback has restored the exact host request.
    public sealed class CopilotSend
    {
        private readonly HostRequest request;
        private readonly TimeProvider time;
        private readonly long sent;

        internal CopilotSend(HostRequest request, TimeProvider time)
        {
            this.request = request;
            this.time = time;
            sent = time.GetTimestamp();
        }

        public CopilotHandlerEntry EnterHandler() => new(request, time, sent, time.GetTimestamp());
    }

    public sealed class CopilotHandlerEntry
    {
        private readonly HostRequest request;
        private readonly TimeProvider time;
        private readonly long sent;
        private readonly long entered;

        internal CopilotHandlerEntry(HostRequest request, TimeProvider time, long sent, long entered)
        {
            this.request = request;
            this.time = time;
            this.sent = sent;
            this.entered = entered;
        }

        public void RecordToReview()
        {
            if (HostActivity.Current is not { Outcome: HostOperationOutcome.Unknown } host || !ReferenceEquals(host.Request, request))
            { return; }
            var review = time.GetTimestamp();
            Record(ModelDispatchStage.CopilotSdkSendToHandlerEntry, HostOperationOutcome.Completed, time.GetElapsedTime(sent, entered));
            Record(ModelDispatchStage.CopilotHandlerEntryToReview, HostOperationOutcome.Completed, time.GetElapsedTime(entered, review));
        }
    }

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
        Record(stage, outcome, time.GetElapsedTime(started));
    }

    private static void Record(ModelDispatchStage stage, HostOperationOutcome outcome, TimeSpan elapsed) =>
        Durations.Record(elapsed.TotalMilliseconds, new("stage", stage.ToString()), new("outcome", outcome.ToString()));
}
