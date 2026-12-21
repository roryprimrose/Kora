using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application;
using Kora.Application.Configuration;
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
    [Theory]
    [InlineData(Key.Space, PhysicalKey.Space, " ")]
    [InlineData(Key.Enter, PhysicalKey.Enter, "\r")]
    public async Task First_launch_decline_is_a_native_greeting_action_not_a_reusable_link(Key key, PhysicalKey physical, string text)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            await using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync(null, firstLaunch: true);
            var consent = new LocalVoiceConsentPreferences(fixture, NullLogger<LocalVoiceConsentPreferences>.Instance);
            consent.Load().Should().BeNull();
            var frame = fixture.Main.ResponseFeedback!;
            var detached = new FeedbackActionsView { Model = fixture.Main, Feedback = frame };
            var other = new Window { Content = detached };
            try
            {
                other.Show();
                HeadlessSession.SetActivation(other, true);
                other.UpdateLayout();
                detached.Children.OfType<HyperlinkButton>().First().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await detached.WhenIdleAsync();
                consent.Load().Should().BeNull("another surface cannot reuse the greeting to decline");
            }
            finally { other.Close(); }
            var window = new ResponseWindow(fixture.Main, null, null);
            try
            {
                window.ShowResponse();
                HeadlessSession.SetActivation(window, true);
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                frame.IsCurrent.Should().BeTrue();
                fixture.Main.NeedsVoiceConsent.Should().BeTrue();
                fixture.Main.IsProtectedCall.Should().BeFalse();
                var feedback = window.GetVisualDescendants().OfType<FeedbackActionsView>()
                    .Single(view => ReferenceEquals(view.Feedback, frame));
                var links = feedback.Children.OfType<HyperlinkButton>().ToArray();
                feedback.Parent.Should().BeSameAs(window.FindControl<TextBlock>("ResponseBodyText")!.Parent);
                links.Select(AutomationProperties.GetName).Should().Equal("Continue without voice", "Review listening permission");
                links[0].IsEffectivelyEnabled.Should().BeTrue();
                links[0].Focus().Should().BeTrue();
                var clicks = 0;
                links[0].Click += (_, _) => clicks++;
                window.KeyPress(key, RawInputModifiers.None, physical, text);
                window.KeyRelease(key, RawInputModifiers.None, physical, text);
                clicks.Should().Be(1);
                await feedback.WhenIdleAsync();
                consent.Load().Should().BeFalse(fixture.Main.ResponseTitle + " / " + fixture.Main.Transcript);
                fixture.Main.HasResponseActions.Should().BeFalse();
                fixture.Main.HasVoiceConsent.Should().BeFalse();
                fixture.Voice.StartCalls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(320, false)]
    [InlineData(640, true)]
    public async Task Response_recovery_link_stays_inside_its_alert_with_message_typography(int width, bool keyboard)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath(), syntheticVoice: true);
            await fixture.InitializeAsync();
            var action = new ResponseAction(ResponseActionKind.OpenSettings,
                "Review Allow voice to turn it on", "settings.calls.input.voice-activation-voice-enablement");
            fixture.Main.ReportHostInteractionFailure("The setting change could not be confirmed.",
                "The change to Allow voice to turn it on could not be confirmed. Review the setting before changing it again.",
                [action]);
            fixture.Main.CommandText = "Unsent fixture input";
            var navigation = new FeedbackNavigation();
            fixture.Main.BindSettingsSectionNavigation(navigation);
            var window = new ResponseWindow(fixture.Main, null, null,
                _ => (new PixelRect(0, 0, width, 800), 1));
            try
            {
                window.ShowResponse();
                HeadlessSession.SetActivation(window, true);
                window.UpdateLayout();
                using (window.CaptureRenderedFrame()) { }
                var alert = window.FindControl<Border>("KoraStatusLine")!;
                var body = window.FindControl<TextBlock>("ResponseBodyText")!;
                var feedback = window.GetVisualDescendants().OfType<FeedbackActionsView>()
                    .Single(view => ReferenceEquals(view.Feedback, fixture.Main.ResponseFeedback));
                var link = feedback.Children.OfType<HyperlinkButton>().Should().ContainSingle().Subject;
                link.GetVisualAncestors().Should().Contain(alert,
                    "the recovery action belongs to the message inside the alert, not a separate activity row");
                var label = link.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Text, action.Label, StringComparison.Ordinal));
                label.FontSize.Should().Be(body.FontSize);
                label.FontFamily.Should().Be(body.FontFamily);
                label.FontWeight.Should().Be(body.FontWeight);
                label.TextLayout.TextLines[0].Height.Should().BeApproximately(body.TextLayout.TextLines[0].Height, 0.1);
                label.TextWrapping.Should().Be(TextWrapping.Wrap);
                label.TextTrimming.Should().Be(TextTrimming.None);
                label.TextLayout.Height.Should().BeLessThanOrEqualTo(label.Bounds.Height + 0.5);
                label.TextLayout.Width.Should().BeLessThanOrEqualTo(label.Bounds.Width + 0.5);
                link.Bounds.Height.Should().BeApproximately(label.Bounds.Height, 0.5,
                    "the link must not add oversized button padding or minimum height");
                var linkBounds = new Rect(link.TranslatePoint(default, alert)!.Value, link.Bounds.Size);
                new Rect(alert.Bounds.Size).Contains(linkBounds).Should().BeTrue();
                var bodyBottom = body.TranslatePoint(new Point(0, body.Bounds.Height), alert)!.Value;
                linkBounds.Left.Should().BeApproximately(bodyBottom.X, 0.5);
                (linkBounds.Top - bodyBottom.Y).Should().BeApproximately(2, 0.5);
                window.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Where(button => string.Equals(AutomationProperties.GetName(button), action.Label, StringComparison.Ordinal))
                    .Should().ContainSingle();
                AutomationProperties.GetName(link).Should().Be(action.Label);
                link.Focusable.Should().BeTrue();
                link.Focus().Should().BeTrue();
                if (keyboard)
                {
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                    window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                }
                else { link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                await feedback.WhenIdleAsync();
                navigation.Filters.Should().Equal(action.SettingsPath!);
                navigation.Origins.Should().Equal(RequestOrigin.LocalUi);
                fixture.Main.CommandText.Should().Be("Unsent fixture input");
                fixture.Voice.StartCalls.Should().Be(0);
                alert.IsEffectivelyVisible.Should().BeTrue();
                window.FindControl<Button>("DismissKoraStatus")!.IsEffectivelyVisible.Should().BeTrue();
            }
            finally { window.Close(); }
        });
    }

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
                button.Content.Should().BeOfType<TextBlock>().Which.Text.Should().Be("Review microphone");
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
