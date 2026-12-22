using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnswerReadNativeSelectionIsPassiveAndExactExplicitControlsShareOneWorkflow(bool compact)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var playback = new NativeAnswerPlayback();
            await using var composed = new Composition(f, adapter: new AnswerAdapter(), answerPlayback: playback);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Generate a retained answer";
            await model.SubmitConversationAsync();
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            var source = model.ConversationMessages.Single();
            await using var hosted = await OpenHostedActionAsync(model, expanded: !compact);
            try
            {
                hosted.Window.IsExpanded.Should().Be(!compact);
                model.SelectedAnswerRecord.Should().BeNull();
                playback.Calls.Should().Be(0, "presenting the answer cannot autoplay");
                if (!compact) { SessionPermissionControlsTests.PrepareChatPopupTheme(hosted.Window, dark: false); }
                hosted.Window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var read = hosted.Chat.GetVisualDescendants().OfType<Button>().Single(button =>
                    button.Name is "ReadSelectedAnswer" && ReferenceEquals(button.DataContext, source) && button.IsEffectivelyVisible);
                read.BringIntoView();
                if (compact) { ActivateAnswerReview(hosted.Window, read, "enter"); }
                else
                {
                    var window = hosted.Window;
                    var message = read.GetVisualAncestors().OfType<StackPanel>().Single(panel => panel.Classes.Contains("message"));
                    var actions = read.GetVisualAncestors().OfType<WrapPanel>().Single(panel => panel.Classes.Contains("message-actions"));

                    void Render() => SessionPermissionControlsTests.RenderChatPopup(window);
                    void AssertActionBackground(string resource)
                    {
                        SessionPermissionControlsTests.ChatResourceColor(window, resource).A.Should().BeGreaterThan(0);
                        var presenter = SessionPermissionControlsTests.ChatRowPresenter(read);
                        presenter.IsEffectivelyVisible.Should().BeTrue();
                        SessionPermissionControlsTests.ChatBrushColor(presenter.Background).A.Should().BeGreaterThan(0);
                    }

                    Point VisibleCentre(Control target)
                    {
                        ReferenceEquals(TopLevel.GetTopLevel(target), window).Should().BeTrue();
                        var bounds = new Rect(target.TranslatePoint(default, window)!.Value, target.Bounds.Size);
                        var visible = bounds.Intersect(new Rect(window.ClientSize));
                        foreach (var clip in target.GetVisualAncestors().Where(item => item.ClipToBounds || item is ScrollContentPresenter))
                        {
                            visible = visible.Intersect(new Rect(clip.TranslatePoint(default, window)!.Value, clip.Bounds.Size));
                        }
                        var scroll = hosted.Chat.FindControl<ScrollViewer>("ConversationScroll")!;
                        var geometry = $"bounds {bounds}, clipped {visible}, client {window.ClientSize}, viewport {scroll.Viewport}, offset {scroll.Offset}";
                        (visible.Width > 0 && visible.Height > 0).Should().BeTrue("the target must be in view: {0}", geometry);
                        var hit = window.InputHitTest(visible.Center) as Visual;
                        (hit?.GetSelfAndVisualAncestors().Contains(target) == true).Should().BeTrue(
                            "the visible centre must hit the target or its child: {0}, hit {1}", geometry, hit?.GetType().Name);
                        return visible.Center;
                    }

                    Render();
                    window.MouseMove(VisibleCentre(message));
                    Render();
                    message.IsPointerOver.Should().BeTrue();
                    actions.Opacity.Should().Be(1, "hovering the message reveals its actions");
                    read.IsEffectivelyVisible.Should().BeTrue();
                    read.IsEffectivelyEnabled.Should().BeTrue();
                    var point = VisibleCentre(read);
                    Point? delivered = null;
                    Visual? moveTarget = null;
                    void ObserveMove(object? sender, PointerEventArgs args)
                    {
                        delivered = args.GetPosition(window);
                        moveTarget = args.Source as Visual;
                    }

                    read.AddHandler(InputElement.PointerMovedEvent, ObserveMove,
                        Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
                    try { window.MouseMove(point); }
                    finally { read.RemoveHandler(InputElement.PointerMovedEvent, ObserveMove); }
                    delivered.Should().Be(point, "the move must reach the original read action");
                    Render();
                    (moveTarget?.GetSelfAndVisualAncestors().Contains(read) == true).Should().BeTrue();
                    var renderedHit = window.InputHitTest(point);
                    ReferenceEquals(renderedHit, moveTarget).Should().BeTrue("the hover hit changed from {0} to {1}",
                        moveTarget?.GetType().Name, renderedHit?.GetType().Name);
                    AssertActionBackground("KoraSurfaceAltBrush");
                    ReferenceEquals(TopLevel.GetTopLevel(read), window).Should().BeTrue();
                    var current = hosted.Chat.GetVisualDescendants().OfType<Button>().Single(button =>
                        button.Name is "ReadSelectedAnswer" && ReferenceEquals(button.DataContext, source) && button.IsEffectivelyVisible);
                    ReferenceEquals(current, read).Should().BeTrue();
                    model.SelectedAnswerRecord.Should().BeNull();
                    playback.Calls.Should().Be(0, "hovering must not start playback");
                    bool ReleaseHit() => window.TranslatePoint(point, read) is { } local
                        && read.GetVisualsAt(local).Any(visual => ReferenceEquals(visual, read) || read.IsVisualAncestorOf(visual));
                    var clicks = 0;
                    void OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => clicks++;
                    read.Click += OnClick;
                    try
                    {
                        window.MouseDown(point, MouseButton.Left);
                        try
                        {
                            read.IsPressed.Should().BeTrue();
                            var before = ReleaseHit();
                            Render();
                            read.IsPressed.Should().BeTrue();
                            AssertActionBackground("KoraBorderBrush");
                            ReleaseHit().Should().BeTrue(
                                "the pressed action at {0} must remain hittable after render (before={1}, hit={2})",
                                point, before, window.InputHitTest(point)?.GetType().Name);
                        }
                        finally { window.MouseUp(point, MouseButton.Left); }
                    }
                    finally { read.Click -= OnClick; }
                    clicks.Should().Be(1);
                }
                await hosted.Chat.Operation;
                model.SelectedAnswerRecord.Should().BeSameAs(source);
                playback.Calls.Should().Be(1);
                playback.Body.Should().Be(source.AssistantResponse!.Body);
                playback.Request!.SessionId.Should().Be(source.Request.SessionId);
                model.AnswerReadStatus.Should().Contain("fake completed once");
                var once = model.CaptureSelectedAnswerRead()!;
                using var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                    HostActivityLayer.Desktop, HostOperation.Request);
                await once(f.Token);
                playback.Calls.Should().Be(2, "another deliberate request may read the same exact source");
                await once(f.Token);
                playback.Calls.Should().Be(2, "a captured input callback is consumed once");
                model.AnswerReadStatus.Should().Contain("couldn't read that answer");
                model.SelectedAnswerRecord = source with { Revision = source.Revision };
                model.SelectedAnswerRecord.Should().BeNull("equal records supplied by a caller are not observed native selections");
                await model.ReadSelectedAnswerAsync();
                playback.Calls.Should().Be(2);
            }
            finally { hosted.Window.Hide(); }
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("refresh")]
    [InlineData("close")]
    [InlineData("privacy")]
    [InlineData("channel")]
    public async Task AnswerReadNativeRetiresNoncooperativeLateCompletionWithoutReplay(string retirement)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var release = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var playback = new NativeAnswerPlayback { Release = release };
            await using var composed = new Composition(f, adapter: new AnswerAdapter(), answerPlayback: playback);
            var model = composed.Model;
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Generate one answer";
            await model.SubmitConversationAsync();
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            model.SelectedAnswerRecord = model.ConversationMessages.Single();
            var channel = true;
            var once = model.CaptureSelectedAnswerRead(() => channel)!;
            using var original = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            var pending = once(f.Token);
            await playback.Entered.Task;
            model.CanCancelAnswerRead.Should().BeTrue();
            await model.ReadSelectedAnswerAsync();
            playback.Calls.Should().Be(1);
            if (retirement is "cancel") { model.CancelAnswerRead(); }
            if (retirement is "selection") { model.SelectedAnswerRecord = null; }
            if (retirement is "refresh") { await model.ReadConversationAsync(); }
            if (retirement is "close") { model.Close(); }
            if (retirement is "privacy") { composed.Access.CanInspect = false; }
            if (retirement is "channel") { channel = false; }
            playback.Admitted!().Should().BeFalse();
            release.SetResult("late success must never publish");
            await pending;
            model.AnswerReadStatus.Should().NotContain("late success").And.Contain("stopped before the end");
            model.CanCancelAnswerRead.Should().BeFalse();
            await once(f.Token);
            playback.Calls.Should().Be(1);
        });
    }

    private sealed class NativeAnswerPlayback : ISessionAnswerPlayback
    {
        internal int Calls { get; private set; }
        internal string? Body { get; private set; }
        internal Kora.Core.Hosting.HostRequest? Request { get; private set; }
        internal Func<bool>? Admitted { get; private set; }
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<string>? Release { get; init; }
        public async Task<string> ReadAnswerOnceAsync(ConversationMessage source, Func<bool> admitted,
            Func<CancellationToken, Task> validateSource, CancellationToken token)
        {
            Calls++;
            Request = HostActivity.RequireCurrent().Request;
            Admitted = admitted;
            await validateSource(token);
            Body = source.AssistantResponse!.Body;
            Entered.TrySetResult();
            return Release is null ? "fake completed once" : await Release.Task;
        }
    }
}
