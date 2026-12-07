using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using AwesomeAssertions;
using Kora.Application;
using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class FeedbackActionsViewTests
{
    [Fact]
    public async Task Exit_owns_the_tray_feedback_during_the_exact_menu_dismissal_delay()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, () => fixture.Main.SetVoiceConsentAsync(false));
            var time = new MenuDismissalTime();
            using var tray = new SystemTrayController(fixture.Main, NullLogger<SystemTrayController>.Instance,
                timeProvider: time);
            var navigation = new FeedbackNavigation();
            fixture.Main.BindSettingsSectionNavigation(navigation);
            var closeRequests = 0;
            fixture.Main.WindowActionRequested += (_, requested) =>
            { if (requested == WindowAction.Close) { closeRequests++; } };
            var input = TrayIcon.GetIcons(Avalonia.Application.Current!)!.Single().Menu!.Items
                .OfType<NativeMenuItem>().First();
            input.IsEnabled.Should().BeTrue();
            ((INativeMenuItemExporterEventsImplBridge)input).RaiseClicked();
            time.DueTime.Should().Be(TimeSpan.FromMilliseconds(50));
            var native = tray.WhenIdleAsync();
            native.IsCompleted.Should().BeFalse();
            var closing = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.Main.ExitAsync);
            try
            {
                closing.IsCompleted.Should().BeFalse();
                closeRequests.Should().Be(0);
            }
            finally
            {
                time.Fire();
                await native.WaitAsync(TestContext.Current.CancellationToken);
                await closing.WaitAsync(TestContext.Current.CancellationToken);
            }
            closeRequests.Should().Be(1);
            navigation.Filters.Should().BeEmpty();
            fixture.Voice.StartCalls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exit_joins_a_retired_inline_click_until_its_native_continuation_finishes(bool dispose)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            var dispatcher = new DeferredFeedbackDispatcher();
            await fixture.InitializeAsync(null, dispatcher: dispatcher);
            var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
            var view = new FeedbackActionsView { Model = fixture.Main, Feedback = new([action], static () => true) };
            var window = new Window { Content = view };
            var navigation = new FeedbackNavigation();
            fixture.Main.BindSettingsSectionNavigation(navigation);
            var closeRequests = 0;
            fixture.Main.WindowActionRequested += (_, requested) =>
            { if (requested == WindowAction.Close) { closeRequests++; } };
            Task closing = Task.CompletedTask;
            try
            {
                window.Show();
                HeadlessSession.SetActivation(window, true);
                window.UpdateLayout();
                dispatcher.DeferNext = true;
                view.Children.OfType<HyperlinkButton>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await dispatcher.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
                if (dispose) { view.Dispose(); }
                else { window.Content = null; }
                var native = view.WhenIdleAsync();
                native.IsCompleted.Should().BeFalse("detaching requests cancellation but does not finish the dispatcher continuation");
                closing = HostRequestRunner.RunAsync(RequestOrigin.LocalUi, fixture.Main.ExitAsync);
                closing.IsCompleted.Should().BeFalse();
                closeRequests.Should().Be(0);

                dispatcher.Release.SetResult();
                await native.WaitAsync(TestContext.Current.CancellationToken);
                await closing.WaitAsync(TestContext.Current.CancellationToken);
                navigation.Filters.Should().BeEmpty();
                closeRequests.Should().Be(1);
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally
            {
                dispatcher.Release.TrySetResult();
                await view.WhenIdleAsync().WaitAsync(TestContext.Current.CancellationToken);
                await closing.WaitAsync(TestContext.Current.CancellationToken);
                window.Close();
            }
        });
    }

    [Theory]
    [InlineData("none", 1)]
    [InlineData("source", 0)]
    [InlineData("rebind", 0)]
    [InlineData("detach", 0)]
    [InlineData("hide-reshow", 0)]
    public async Task Inline_links_require_the_original_live_message_and_native_view(string loss, int navigations)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            var sourceCurrent = true;
            var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review microphone", "settings.speech-audio.input.device");
            var failures = new List<Exception>();
            var view = new FeedbackActionsView
            {
                Model = fixture.Main,
                Feedback = new([action], () => sourceCurrent),
                ReportFailure = failures.Add,
            };
            var window = new Window { Content = view };
            var navigation = new FeedbackNavigation();
            fixture.Main.BindSettingsSectionNavigation(navigation);
            var title = fixture.Main.ResponseTitle;
            var body = fixture.Main.ResponseBody;
            try
            {
                window.Show();
                HeadlessSession.SetActivation(window, true);
                window.UpdateLayout();
                var button = view.Children.OfType<HyperlinkButton>().Single();
                button.Content.Should().Be("Review microphone");
                AutomationProperties.GetName(button).Should().Be("Review microphone");
                button.Focusable.Should().BeTrue();
                navigation.BeforeCapture = () =>
                {
                    switch (loss)
                    {
                        case "source": sourceCurrent = false; break;
                        case "rebind": view.Feedback = new([action], static () => true); break;
                        case "detach": window.Content = null; break;
                        case "hide-reshow":
                            window.Hide();
                            window.Show();
                            HeadlessSession.SetActivation(window, true);
                            break;
                    }
                };

                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.WhenIdleAsync();

                navigation.Filters.Should().HaveCount(navigations);
                navigation.Origins.Should().OnlyContain(origin => origin == RequestOrigin.LocalUi);
                fixture.Main.ResponseTitle.Should().Be(title);
                fixture.Main.ResponseBody.Should().Be(body);
                fixture.Voice.StartCalls.Should().Be(0);
                fixture.Main.IsPowerShellSetupActive.Should().BeFalse();
                failures.Should().BeEmpty();
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task Retained_entry_links_are_inert_until_the_current_host_factory_admits_them()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            var action = new ResponseAction(ResponseActionKind.OpenSettings, "Review Readiness", "settings.readiness");
            var request = HostRequest.Create(RequestOrigin.LocalUi);
            var admission = new KoraEntryAdmission(request, new(1), 0, 0, DateTimeOffset.UnixEpoch, "Check setup");
            var entry = KoraConversationEntry.Create(admission, 1, DateTimeOffset.UnixEpoch,
                KoraEntryRetention.Content, KoraEntryOutcome.Information, "Setup needs review", "Review setup.",
                [new(action.Label, action.SettingsPath!)]);
            var accepted = false;
            var view = new FeedbackActionsView
            {
                Model = fixture.Main,
                Entry = entry,
                FeedbackFactory = candidate => ReferenceEquals(candidate, entry) && accepted
                    ? new([action], () => accepted) : null,
            };
            var window = new Window { Content = view };
            try
            {
                window.Show();
                HeadlessSession.SetActivation(window, true);
                view.Children.Should().BeEmpty();
                accepted = true;
                view.FeedbackFactory = candidate => ReferenceEquals(candidate, entry)
                    ? new([action], () => accepted) : null;
                view.Children.OfType<HyperlinkButton>().Should().ContainSingle();
                view.Entry = null;
                view.Children.Should().BeEmpty();
                await view.WhenIdleAsync();
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    private sealed class MenuDismissalTime : TimeProvider
    {
        private TimerCallback? callback;
        private object? state;
        internal TimeSpan DueTime { get; private set; }

        public override ITimer CreateTimer(TimerCallback timerCallback, object? timerState,
            TimeSpan dueTime, TimeSpan period)
        {
            callback = timerCallback;
            state = timerState;
            DueTime = dueTime;
            return new MenuTimer(() => { callback = null; state = null; });
        }

        internal void Fire() => (callback ?? throw new InvalidOperationException("The menu delay never started."))(state);

        private sealed class MenuTimer(Action dispose) : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() => dispose();
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }

    private sealed class DeferredFeedbackDispatcher : IUiDispatcher
    {
        private readonly AvaloniaUiDispatcher inner = new();
        internal bool DeferNext { get; set; }
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task InvokeAsync(Func<Task> action)
        {
            if (DeferNext)
            {
                DeferNext = false;
                Started.TrySetResult();
                await Release.Task.WaitAsync(TestContext.Current.CancellationToken);
            }
            await inner.InvokeAsync(action);
        }

        public void Post(Action action) => inner.Post(action);
    }

    private sealed class FeedbackNavigation : ISettingsSectionNavigation
    {
        internal Action? BeforeCapture { get; set; }
        internal List<string> Filters { get; } = [];
        internal List<RequestOrigin> Origins { get; } = [];

        public Func<bool> CaptureLifetime()
        {
            BeforeCapture?.Invoke();
            return static () => true;
        }

        public void Navigate(SettingsSection section, Func<bool> admitted) =>
            throw new InvalidOperationException("The inline link must use the existing exact filter route.");

        public void ShowFilter(string query, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            Filters.Add(query);
            Origins.Add(HostActivity.RequireCurrent().Request.Origin);
        }
    }
}
