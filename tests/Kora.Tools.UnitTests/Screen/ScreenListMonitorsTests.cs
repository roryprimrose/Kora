using AwesomeAssertions;
using Kora.Core.Tools;
using Kora.Tools.Screen;
using static Kora.Tools.UnitTests.Screen.FakeScreenCaptureSource;

namespace Kora.Tools.UnitTests.Screen;

public sealed class ScreenListMonitorsTests
{
    [Fact]
    public async Task Monitors_are_described_in_display_order_without_capturing()
    {
        var source = new FakeScreenCaptureSource
        {
            Monitors = [Monitor(2, 1920, primary: true) with { OrientationDegrees = 90, ScalePercent = 125 }, Monitor(1, -1920, 200)],
        };

        var reply = await new ScreenListMonitors(source).ExecuteAsync(TestContext.Current.CancellationToken);

        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        reply.Reason.Should().Be(ScreenTools.ListReason);
        reply.Screen!.Monitors.Should().Equal(
            new MonitorObservation(1, "Display 1 (left)", false, -1920, 200, 1920, 1080, 150, 0),
            new MonitorObservation(2, "Display 2 (primary, right)", true, 1920, 0, 1920, 1080, 125, 90));
        reply.Images.Should().BeEmpty();
        source.MonitorCaptures.Should().BeEmpty();
        ScreenTools.Matches(reply, ScreenTools.Monitors, new(null)).Should().BeTrue();
    }

    [Fact]
    public async Task Monitor_list_is_bounded()
    {
        var source = new FakeScreenCaptureSource
        {
            Monitors = [.. Enumerable.Range(1, 20).Select(number => Monitor(number, number * 1920))],
        };

        var reply = await new ScreenListMonitors(source).ExecuteAsync(TestContext.Current.CancellationToken);

        reply.Screen!.Monitors!.Select(item => item.Number).Should().Equal(Enumerable.Range(1, ScreenTools.MaximumMonitors));
        ScreenTools.Matches(reply, ScreenTools.Monitors, new(null)).Should().BeTrue();
        CapabilityReplyWire.IsWithinLimit(reply).Should().BeTrue();
    }

    [Fact]
    public async Task Missing_malformed_or_failed_inventory_is_unavailable()
    {
        var source = new FakeScreenCaptureSource();
        var action = new ScreenListMonitors(source);
        (await action.ExecuteAsync(TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "no-monitors"));
        source.Monitors = [Monitor(1, 0) with { DeviceName = "" }];
        (await action.ExecuteAsync(TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "screen-capture-unavailable"));
        source.Monitors = [Monitor(1, 0)];
        source.MonitorsFailure = new InvalidOperationException("native");
        (await action.ExecuteAsync(TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "screen-capture-unavailable"));
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await FluentActions.Awaiting(() => new ScreenListMonitors(new FakeScreenCaptureSource()).ExecuteAsync(cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }
}
