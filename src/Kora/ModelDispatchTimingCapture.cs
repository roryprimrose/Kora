#if DEBUG
using System.Collections.Frozen;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
#endif

namespace Kora;

internal static class ModelDispatchTimingCapture
{
    internal static IDisposable? Start(string? setting)
    {
#if DEBUG
        if (setting is null or "") { return null; }
        if (setting is not "1") { throw new InvalidDataException("KORA_MODEL_DISPATCH_TIMING must be absent or exactly 1."); }
        var capture = new Capture();
        if (Interlocked.CompareExchange(ref active, capture, null) is not null)
        {
            capture.Dispose();
            throw new InvalidOperationException("Model dispatch timing is already active.");
        }
        return capture;
#else
        return null;
#endif
    }

#if DEBUG
    internal const int Capacity = 1024;
    private static Capture? active;

    // Evaluated on demand in the debugger, never on a model callback.
    internal static string Summary() => Volatile.Read(ref active)?.Snapshot() ?? "disabled";

    private sealed class Capture : IDisposable
    {
        private static readonly FrozenDictionary<string, ModelDispatchStage> Stages =
            Enum.GetValues<ModelDispatchStage>().ToFrozenDictionary(stage => stage.ToString(), StringComparer.Ordinal);
        private readonly MeterListener listener = new();
        private readonly Lock gate = new();
        private readonly ConditionalWeakTable<HostRequest, Run> runs = new();
        private readonly List<Sample> samples = new(Capacity);
        private int nextRun;
        private bool closed;
        private bool rejected;
        private bool overflow;

        private sealed record Run(int Number);
        [StructLayout(LayoutKind.Auto)]
        private readonly record struct Sample(int Run, ModelDispatchStage Stage, HostOperationOutcome Outcome, double Milliseconds);

        internal Capture()
        {
            listener.SetMeasurementEventCallback<double>(CaptureMeasurement);
            listener.EnableMeasurementEvents(ModelDispatchTiming.Instrument);
        }

        private void CaptureMeasurement(Instrument instrument, double value,
            ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
        {
            var outcome = tags.Length == 2 && tags[1].Key is "outcome" ? tags[1].Value switch
            {
                nameof(HostOperationOutcome.Completed) => HostOperationOutcome.Completed,
                nameof(HostOperationOutcome.Failed) => HostOperationOutcome.Failed,
                nameof(HostOperationOutcome.Cancelled) => HostOperationOutcome.Cancelled,
                _ => HostOperationOutcome.Unknown,
            } : HostOperationOutcome.Unknown;
            lock (gate)
            {
                if (closed) { return; }
                if (samples.Count == Capacity) { overflow = true; return; }
                if (HostActivity.Current is not { Activity.IsStopped: false } host
                    || !double.IsFinite(value) || value < 0 || outcome == HostOperationOutcome.Unknown
                    || tags[0].Key is not "stage" || tags[0].Value is not string label || !Stages.TryGetValue(label, out var stage))
                {
                    rejected = true;
                    return;
                }
                if (!runs.TryGetValue(host.Request, out var run))
                {
                    run = new(++nextRun);
                    runs.Add(host.Request, run);
                }
                samples.Add(new(run.Number, stage, outcome, value));
            }
        }

        internal string Snapshot()
        {
            // The debugger may have suspended another thread inside CaptureMeasurement.
            if (!gate.TryEnter()) { return "busy: resume and pause again"; }
            Sample[] copy;
            bool invalid;
            bool full;
            try
            {
                if (closed) { return "disabled"; }
                copy = [.. samples];
                invalid = rejected;
                full = overflow;
            }
            finally { gate.Exit(); }

            var status = invalid || full || copy.Length == 0 ? "incomplete" : "snapshot";
            var text = new StringBuilder().Append(CultureInfo.InvariantCulture,
                $"{status} samples={copy.Length} rejected={invalid} overflow={full}");
            foreach (var group in copy.GroupBy(item => (item.Run, item.Stage, item.Outcome)))
            {
                text.AppendLine().Append(CultureInfo.InvariantCulture,
                    $"run={group.Key.Run} {group.Key.Stage} {group.Key.Outcome} count={group.Count()} ms=");
                text.AppendJoin(',', group.Select(item => item.Milliseconds.ToString("0.####", CultureInfo.InvariantCulture)));
            }
            return text.ToString();
        }

        public void Dispose()
        {
            listener.Dispose();
            lock (gate)
            {
                closed = true;
                runs.Clear();
                samples.Clear();
            }
            Interlocked.CompareExchange(ref active, null, this);
        }
    }
#endif
}
