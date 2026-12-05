using Avalonia.Controls;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Application.Visuals;
using Kora.Controls;
using Kora.Core;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;
using Kora.Windows.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Presentation;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PresenceActivityBindingTests
{
    [Fact]
    public Task PresenceControlFollowsRunningConversationWorkAndReturnsToTheResponseState() => HeadlessSession.RunAsync(async () =>
    {
        using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
        await fixture.InitializeAsync();
        var feed = new Feed();
        fixture.Main.BindPresenceActivity(feed);
        var window = new MainWindow(fixture.Main, NullLogger<MainWindow>.Instance, useNative: false, initializeHost: false,
            NullLogger<PresenceRenderWorker>.Instance, new HeadlessMotion(), _ => new HeadlessPresenceInput(),
            _ => new HeadlessBitmap());
        var presence = window.FindControl<PresenceControl>("Presence")!;
        var response = fixture.Main.State;
        response.Should().BeOneOf(AssistantState.Information, AssistantState.Success);
        presence.State.Should().Be(response);
        var request = new HostRequest(new(Guid.NewGuid()), new(Guid.NewGuid()), new(Guid.NewGuid()), RequestOrigin.LocalUi);
        var turn = new ConversationCancellationTarget(Guid.NewGuid(), request, new(1), new(1),
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(5));

        feed.Raise(new(turn, ConversationExecutionPhase.Running));
        Dispatcher.UIThread.RunJobs();
        presence.State.Should().Be(AssistantState.Executing);

        feed.Raise(new(turn, ConversationExecutionPhase.Terminal));
        Dispatcher.UIThread.RunJobs();
        presence.State.Should().Be(response);
    });

    private sealed class Feed : IConversationExecutionFeed
    {
        public event Action<ConversationExecutionStatus>? RunningConversationChanged;

        public bool IsExecutionProgressCurrent(ConversationExecutionStatus observation) => true;

        public void Raise(ConversationExecutionStatus observation) => RunningConversationChanged?.Invoke(observation);
    }

    private sealed class HeadlessPresenceInput : IWindowsPresenceWindowInput
    {
        public bool InterceptsMouse => false;
        public bool IsGestureActive => false;
        public bool Refresh(bool canInteract) => false;
    }

    private sealed class HeadlessMotion : IMotionPreferenceSource
    {
        public MotionPreference Read() => MotionPreference.ReducedMotion;
        public IDisposable Subscribe(Action changed) => new Subscription();

        private sealed class Subscription : IDisposable
        {
            public void Dispose() { }
        }
    }

    private sealed class HeadlessBitmap : AvaloniaPresencePresenter.IBitmapTarget
    {
        public nint Handle => 0;
        public void Move(int x, int y) { }
        public void CopyFrame(int width, int height, Action<nint, int, int> copyPixels) { }
        public void Present() { }
        public void Hide() { }
        public void ReleaseDrawingResources() { }
        public void Dispose() { }
    }
}
