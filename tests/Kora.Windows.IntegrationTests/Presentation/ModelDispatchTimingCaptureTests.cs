using System.Diagnostics;
using System.Diagnostics.Metrics;
using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Windows.IntegrationTests.Presentation;

[Collection("Host tracing")]
public sealed class ModelDispatchTimingCaptureTests
{
    [Fact]
    public void Capture_is_opt_in_only_in_debug()
    {
        ModelDispatchTimingCapture.Start(null).Should().BeNull();
        ModelDispatchTimingCapture.Start("").Should().BeNull();
#if DEBUG
        var invalid = () => ModelDispatchTimingCapture.Start(" 1");
        invalid.Should().Throw<InvalidDataException>().WithMessage("*absent or exactly 1*");
        ModelDispatchTimingCapture.Summary().Should().Be("disabled");
#else
        ModelDispatchTimingCapture.Start("1").Should().BeNull();
        ModelDispatchTimingCapture.Start(" 1").Should().BeNull();
#endif
        ModelDispatchTiming.Instrument.Enabled.Should().BeFalse();
    }

#if DEBUG
    [Fact]
    public async Task Overlapping_requests_and_linked_callbacks_keep_separate_runs_and_stage_outcomes()
    {
        using var listener = Listen();
        using var capture = ModelDispatchTimingCapture.Start("1");
        using var first = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        first.Activity!.SetTag("untrusted", "private prompt");
        var restore = HostActivity.CaptureContinuation(HostActivityLayer.Windows, HostOperation.Policy);
        var clock = new Clock();
        using var inclusive = ModelDispatchTiming.Begin(ModelDispatchStage.CopilotSdkStartupInclusive, CancellationToken.None, clock)!;
        clock.Milliseconds = 2;
        using (restore())
        {
            using var nested = ModelDispatchTiming.Begin(ModelDispatchStage.CopilotPermissionRead, CancellationToken.None, clock)!;
            clock.Milliseconds = 5;
            nested.Complete();
        }
        var other = HostRequest.Create(RequestOrigin.LocalUi);
        await Task.Run(() =>
        {
            using var second = HostActivity.BeginRoot(other, HostActivityLayer.Desktop, HostOperation.Request);
            using var cancel = new CancellationTokenSource();
            using var cancelled = ModelDispatchTiming.Begin(ModelDispatchStage.OllamaProcessProof, cancel.Token, clock);
            clock.Milliseconds = 9;
            cancel.Cancel();
        }, TestContext.Current.CancellationToken);
        using (ModelDispatchTiming.Begin(ModelDispatchStage.CopilotSource, CancellationToken.None, clock))
        {
            clock.Milliseconds = 10;
        }
        inclusive.Complete();
        var summary = ModelDispatchTimingCapture.Summary();
        summary.Split(Environment.NewLine).Should().Equal(
            "snapshot samples=4 rejected=False overflow=False",
            "run=1 CopilotPermissionRead Completed count=1 ms=3",
            "run=2 OllamaProcessProof Cancelled count=1 ms=4",
            "run=1 CopilotSource Failed count=1 ms=1",
            "run=1 CopilotSdkStartupInclusive Completed count=1 ms=10");
        ModelDispatchTimingCapture.Summary().Should().Be(summary);
    }

    [Fact]
    public void Lookalike_instruments_unbound_and_malformed_samples_cannot_contribute_data()
    {
        using var listener = Listen();
        using var capture = ModelDispatchTimingCapture.Start("1");
        using var spoof = new Meter("Kora.ModelDispatch", "1.0.0");
        spoof.CreateHistogram<double>("kora.model.dispatch.duration", "ms")
            .Record(12, new("stage", "CopilotSource"), new("outcome", "Completed"));
        ModelDispatchTimingCapture.Summary().Should().Be("incomplete samples=0 rejected=False overflow=False");
        var actual = ModelDispatchTiming.Instrument.Should().BeOfType<Histogram<double>>().Subject;
        actual.Record(13, new("stage", "CopilotSource"), new("outcome", "Completed"));
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        actual.Record(14, new("stage", "private text"), new("outcome", "Completed"));
        actual.Record(15, new("stage", "1"), new("outcome", "Completed"));
        actual.Record(16, new("stage", "CopilotSource"), new("outcome", "private text"));
        actual.Record(17, new("stage", "CopilotSource"), new("outcome", "Completed"), new("path", "private text"));
        actual.Record(double.NaN, new("stage", "CopilotSource"), new("outcome", "Completed"));
        actual.Record(-1, new("stage", "CopilotSource"), new("outcome", "Completed"));
        ModelDispatchTimingCapture.Summary().Should().Be("incomplete samples=0 rejected=True overflow=False");
    }

    [Fact]
    public void Overflow_keeps_a_bounded_prefix_and_teardown_forgets_the_capture()
    {
        using var listener = Listen();
        using var host = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);
        using (ModelDispatchTimingCapture.Start("1"))
        {
            var duplicate = () => ModelDispatchTimingCapture.Start("1");
            duplicate.Should().Throw<InvalidOperationException>();
            var clock = new Clock();
            for (var i = 0; i <= ModelDispatchTimingCapture.Capacity; i++)
            {
                using var stage = ModelDispatchTiming.Begin(ModelDispatchStage.OllamaMetadataRead, CancellationToken.None, clock)!;
                clock.Milliseconds += i == ModelDispatchTimingCapture.Capacity ? 99 : 1;
                stage.Complete();
            }
            ModelDispatchTimingCapture.Summary().Should().Be(
                $"incomplete samples=1024 rejected=False overflow=True{Environment.NewLine}run=1 OllamaMetadataRead Completed count=1024 ms="
                + string.Join(',', Enumerable.Repeat("1", ModelDispatchTimingCapture.Capacity)));
        }
        ModelDispatchTiming.Instrument.Enabled.Should().BeFalse();
        ModelDispatchTimingCapture.Summary().Should().Be("disabled");
        using var next = ModelDispatchTimingCapture.Start("1");
        ModelDispatchTimingCapture.Summary().Should().Be("incomplete samples=0 rejected=False overflow=False");
    }

    private static ActivityListener Listen()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private sealed class Clock : TimeProvider
    {
        internal long Milliseconds { get; set; }
        public override long GetTimestamp() => Milliseconds;
        public override long TimestampFrequency => 1000;
    }
#endif
}
