using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Hosting;

public sealed class SlowOnDeviceAnswerWatchTests
{
    private static readonly HostRequest Request = HostRequest.Create(RequestOrigin.LocalUi);

    [Fact]
    public void FlagsOnceAfterThirtySecondsOfActiveTime()
    {
        var clock = new OrdinaryTurnCheckInsTests.Clock();
        var presented = 0;
        using var watch = new SlowOnDeviceAnswerWatch(new(Request, clock), clock, () => presented++);
        clock.Timers.Single().Due.Should().Be(TimeSpan.FromSeconds(30));
        clock.Advance(TimeSpan.FromSeconds(30));
        clock.Timers.Single().Fire();
        clock.Timers.Single().Fire();
        presented.Should().Be(1);
    }

    [Fact]
    public void HostWaitsDoNotCountAsSlowAnswering()
    {
        var clock = new OrdinaryTurnCheckInsTests.Clock();
        var lifetime = new ModelTurnLifetime(Request, clock);
        var presented = 0;
        using var watch = new SlowOnDeviceAnswerWatch(lifetime, clock, () => presented++);
        using (lifetime.BeginHostWait()) { clock.Advance(TimeSpan.FromSeconds(25)); }
        clock.Advance(TimeSpan.FromSeconds(5));
        clock.Timers.Single().Fire();
        presented.Should().Be(0, "only 5 seconds of the 30 were spent answering");
        clock.Timers.Single().Due.Should().Be(TimeSpan.FromSeconds(25));
        clock.Advance(TimeSpan.FromSeconds(25));
        clock.Timers.Single().Fire();
        presented.Should().Be(1);
    }

    [Fact]
    public void FinishedTurnIsNeverFlagged()
    {
        var clock = new OrdinaryTurnCheckInsTests.Clock();
        var presented = 0;
        var watch = new SlowOnDeviceAnswerWatch(new(Request, clock), clock, () => presented++);
        watch.Dispose();
        clock.Advance(TimeSpan.FromMinutes(5));
        clock.Timers.Single().Fire();
        presented.Should().Be(0);
    }
}
