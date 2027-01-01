using System.Reflection;

using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Hosting;
using Kora.Application.Visuals;
using Kora.Controls;
using Kora.Core;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Presentation;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PresenceActivityBindingTests
{
    [Fact]
    public Task Targeted_commands_preserve_the_other_surface_and_the_shared_windows_mode_when_pinned() =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            var preferences = new LocalAppearancePreferences(fixture, NullLogger<LocalAppearancePreferences>.Instance);
            preferences.SavePresenceAlwaysShow(true);
            await fixture.InitializeAsync(null, callState: new FixtureBoundaries.FixtureCallState(CallState.Clear));
            var main = fixture.Main;
            (await main.SetResponseAlwaysVisibleAsync(true)).Should().BeTrue();
            using var responses = new ResponseWindowController(main, NullLogger<ResponseWindowController>.Instance);
            var window = responses.PrepareWorkbenchOwner();
            var presence = new MainWindow(main, NullLogger<MainWindow>.Instance, useNative: false, initializeHost: false,
                NullLogger<PresenceRenderWorker>.Instance, new HeadlessMotion(), _ => new HeadlessPresenceInput(),
                _ => new HeadlessBitmap());
            main.BindVisibilityPresenter((action, admitted) => action is SurfaceVisibility.ShowPresence or SurfaceVisibility.HidePresence
                ? presence.SetPresenceVisible(action == SurfaceVisibility.ShowPresence, admitted)
                : responses.SetWindowVisible(action == SurfaceVisibility.ShowWindow, admitted));
            try
            {
                await main.RunChatCommandAsync("show presence");
                presence.IsVisible.Should().BeTrue();
                window.IsVisible.Should().BeFalse();
                await main.RunChatCommandAsync("show window");
                window.IsVisible.Should().BeTrue();
                window.IsExpanded.Should().BeFalse();
                await main.RunChatCommandAsync("hide presence");
                presence.IsVisible.Should().BeFalse();
                window.IsVisible.Should().BeTrue();
                window.ShowStartupSessions(expanded: true);
                await main.RunChatCommandAsync("hide the window");
                Dispatcher.UIThread.RunJobs();
                window.IsVisible.Should().BeFalse();
                presence.IsVisible.Should().BeFalse();
                await main.RunChatCommandAsync("show response window");
                window.IsVisible.Should().BeTrue();
                window.IsExpanded.Should().BeTrue();
                presence.IsVisible.Should().BeFalse();
                main.IsPresenceAlwaysVisible.Should().BeTrue();
                main.IsResponseAlwaysVisible.Should().BeTrue();
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { ((IPresenceWindow)presence).CloseForReplacement(); }
        });

    [Fact]
    public Task Presence_visibility_switches_idle_hiding_without_affecting_chat_or_overriding_explicit_hide() =>
        HeadlessSession.RunAsync(async () =>
        {
            var time = new InteractionStorageFixture.Clock { UseFrozenTimers = true };
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), timeProvider: time);
            var preferences = new LocalAppearancePreferences(fixture, NullLogger<LocalAppearancePreferences>.Instance);
            preferences.SavePresenceTimeoutSeconds(17);
            preferences.SavePresenceAlwaysShow(true);
            await fixture.InitializeAsync();
            var main = fixture.Main;
            main.CommandText = "what power action is pending";
            await main.RunTypedCommand.ExecuteAsync();
            main.State.Should().Be(AssistantState.Information);
            main.HasResponseActions.Should().BeFalse();
            var host = new MainWindow(main, NullLogger<MainWindow>.Instance, useNative: false, initializeHost: false,
                NullLogger<PresenceRenderWorker>.Instance, new HeadlessMotion(), _ => new HeadlessPresenceInput(),
                _ => new HeadlessBitmap(), timeProvider: time);
            var settings = new SettingsWindow(main);
            try
            {
                var dots = host.FindControl<PresenceControl>("Presence")!;
                main.NotifyPresenceInteraction();
                settings.Show();
                settings.ShowFilter("settings.appearance.presence");
                Dispatcher.UIThread.RunJobs();
                var cards = settings.View.GetLogicalDescendants().OfType<Border>();
                var visibility = cards.Single(card => string.Equals(SettingsSearch.GetId(card),
                        "settings.appearance.presence.always-show", StringComparison.Ordinal))
                    .GetLogicalDescendants().OfType<ComboBox>().Single();
                var timeout = cards.Single(card => string.Equals(SettingsSearch.GetId(card),
                        "settings.appearance.presence.presence-timeout", StringComparison.Ordinal))
                    .GetLogicalDescendants().OfType<SettingsSlider>().Single();
                visibility.SelectedItem!.ToString().Should().Be("Always show");
                timeout.IsEnabled.Should().BeFalse();
                Tick(100);
                dots.IsPresenceVisible.Should().BeTrue();

                visibility.SelectedIndex = 1;
                await main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                timeout.IsEnabled.Should().BeTrue();
                main.CanAutoHidePresence.Should().BeTrue();
                host.IsVisible.Should().BeTrue();
                Tick(16);
                dots.IsPresenceVisible.Should().BeTrue();
                Tick(1);
                dots.IsPresenceVisible.Should().BeFalse();
                visibility.SelectedIndex = 0;
                await main.AppearanceUpdate;
                Dispatcher.UIThread.RunJobs();
                Tick(100);
                dots.IsPresenceVisible.Should().BeTrue();
                host.IsVisible.Should().BeTrue();
                preferences.LoadPresenceTimeoutSeconds().Should().Be(17);
                preferences.LoadPresenceAlwaysShow().Should().BeTrue();
                main.IsResponseAlwaysVisible.Should().BeFalse();

                await main.HideApplicationAsync();
                dots.IsPresenceVisible.Should().BeFalse();
                await main.ResetPresenceAlwaysVisibleCommand.ExecuteAsync();
                main.SelectedPresenceVisibility = main.ResponseVisibilityOptions.Single(choice => choice.AlwaysShow);
                await main.AppearanceUpdate;
                dots.IsPresenceVisible.Should().BeFalse();
                main.IsPresenceDisplayEnabled = false;
                await main.AppearanceUpdate;
                main.ShowApplication();
                host.IsVisible.Should().BeFalse();
                main.IsPresenceDisplayEnabled = true;
                await main.AppearanceUpdate;
                host.IsVisible.Should().BeTrue();
                main.PrivacyClosureRequested += (_, _) => host.Hide();
                fixture.Access.SetLocked();
                await main.PrivacyClosureTask;
                host.IsVisible.Should().BeTrue("a Windows lock stops only voice and leaves presence shown");
                fixture.Access.SetOpen(true);
                main.NotifyPresenceInteraction();
                host.IsVisible.Should().BeTrue();
                fixture.Voice.StartCalls.Should().Be(0);

                // Drive the dispatcher tick against the injected monotonic clock, without waiting for a real timer.
                void Tick(int seconds)
                {
                    time.MonotonicTicks += TimeSpan.FromSeconds(seconds).Ticks;
                    typeof(MainWindow).GetMethod("OnPresenceTimeout", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(host, [null, EventArgs.Empty]);
                }
            }
            finally
            {
                settings.Close();
                ((IPresenceWindow)host).CloseForReplacement();
            }
        });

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
