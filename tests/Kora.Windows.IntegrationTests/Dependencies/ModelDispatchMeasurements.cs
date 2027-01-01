using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Windows.IntegrationTests.Dependencies;

internal sealed class ModelDispatchMeasurements : IDisposable
{
    private readonly MeterListener listener = new();
    private readonly ConcurrentQueue<(HostRequest? Request, double Duration, KeyValuePair<string, object?>[] Tags)> samples = new();

    internal ModelDispatchMeasurements()
    {
        listener.SetMeasurementEventCallback<double>((_, duration, tags, _) =>
            samples.Enqueue((HostActivity.Current?.Request, duration, tags.ToArray())));
        listener.EnableMeasurementEvents(ModelDispatchTiming.Instrument);
    }

    internal (string Stage, string Outcome, double Duration)[] Read(HostRequest request) =>
        samples.Select(sample =>
        {
            sample.Request.Should().BeSameAs(request);
            sample.Tags.Select(tag => tag.Key).Should().Equal("stage", "outcome");
            return ((string)sample.Tags[0].Value!, (string)sample.Tags[1].Value!, sample.Duration);
        }).ToArray();

    public void Dispose() => listener.Dispose();
}
