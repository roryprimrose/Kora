using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Visuals;
using Kora.Controls;
using Kora.Core;
using Kora.Core.Presentation;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PresenceProjectionParityTests
{
    private static readonly int[] Densities = [25, 100, 200];
    [Theory]
    [InlineData(AssistantState.Listening)]
    [InlineData(AssistantState.Calculating)]
    [InlineData(AssistantState.Waiting)]
    [InlineData(AssistantState.Executing)]
    [InlineData(AssistantState.Success)]
    [InlineData(AssistantState.Failure)]
    [InlineData(AssistantState.Information)]
    public async Task AvaloniaControlAdvancesTheSharedFieldExactlyLikeTheNativeWorker(AssistantState state)
    {
        await HeadlessSession.RunAsync(() =>
        {
            foreach (var density in Densities)
            {
                var scheduler = new Scheduler();
                using var control = new PresenceControl(scheduler)
                {
                    IsPresentationEligible = true,
                    State = state,
                    DotDensityPercent = density,
                    DotSizePercent = 200,
                    MovementSpeedPercent = 200,
                };
                var field = new PresenceParticleField();
                var window = new Window { Width = 360, Height = 360, Content = control };
                window.Show();
                window.UpdateLayout();
                try
                {
                    var peer = ControlAutomationPeer.CreatePeerForElement(control)!;
                    peer.GetName().Should().Be($"Kora presence: {state.ToString().ToLowerInvariant()}; speech playback inactive");
                    peer.GetLiveSetting().Should().Be(AutomationLiveSetting.Polite);
                    scheduler.Advance(PresenceParticleField.QuietFrameInterval);
                    field.Advance(state, PresenceParticleField.QuietFrameInterval, density, 200, false);
                    var projected = new PresenceParticle[300];
                    var count = field.Project(projected, density, 200, 360, 360, 1);
                    var drawn = new PresenceParticle[300];
                    control.ParticleField.Project(drawn, density, 200, 360, 360, 1).Should().Be(count);
                    drawn.Should().Equal(projected);
                    var resting = new PresenceParticle[300];
                    new PresenceParticleField().Project(resting, density, 200, 360, 360, 1);
                    drawn.Should().NotEqual(resting, "the control's dots must actually have moved");
                }
                finally
                {
                    window.Close();
                }
            }
        });
    }

    private sealed class Scheduler : IPresenceFrameScheduler
    {
        private readonly List<Request> requests = [];
        public TimeSpan Now { get; private set; }
        public IDisposable Schedule(TimeSpan delay, Action callback)
        {
            var request = new Request(Now + delay, callback);
            requests.Add(request);
            return request;
        }
        public void Advance(TimeSpan duration)
        {
            var end = Now + duration;
            while (requests.FirstOrDefault(request => !request.Cancelled && request.Due <= end) is { } next)
            {
                Now = next.Due;
                next.Dispose();
                next.Callback();
            }
            Now = end;
        }
        private sealed class Request(TimeSpan due, Action callback) : IDisposable
        {
            public TimeSpan Due { get; } = due;
            public Action Callback { get; } = callback;
            public bool Cancelled { get; private set; }
            public void Dispose() => Cancelled = true;
        }
    }
}