using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ComposerToolbarFitsBothLayoutsWithCompactTargetsAndCentredGlyphs(bool dark, bool narrow)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var view = window.SessionView;
            PrepareComposerTheme(window, dark);
            f.Model.ComposerBody = "unsent compact toolbar message";
            var composer = view.FindControl<TextBox>("SessionComposer")!;
            var border = view.FindControl<Kora.Controls.PresenceBorder>("SessionComposerBorder")!;
            var permission = view.FindControl<ToggleButton>("PermissionChip")!;
            var model = view.FindControl<ToggleButton>("ModelChip")!;
            var modelName = AutomationProperties.GetName(model);
            const string modelLabel = "On-device · Synthetic original model · Synthetic effort";
            model.SetCurrentValue(ContentControl.ContentProperty, modelLabel);
            Button[] actions =
            [
                view.FindControl<Button>("ToolsButton")!,
                view.FindControl<ToggleButton>("AttachmentButton")!,
                view.FindControl<Button>("SessionPushToTalk")!,
                view.FindControl<Button>("StopLocalAnswer")!,
                view.FindControl<Button>("SubmitMessage")!,
                view.FindControl<Button>("SubmitOptions")!,
            ];
            view.FindControl<Button>("StopLocalAnswer")!.IsVisible = true;

            foreach (var expanded in ComposerLayoutModes)
            {
                window.ShowSessions(expanded, activate: false);
                await view.Operation;
                window.Width = narrow ? (expanded ? 320 : 480) : 1120;
                Dispatcher.UIThread.RunJobs();
                RenderComposerToolbar(window);
                window.IsExpanded.Should().Be(expanded);
                var toolbar = (Grid)permission.Parent!.Parent!;
                toolbar.Bounds.Height.Should().Be(28, "the footer preserves a usable minimum action target");
                var controls = new Control[] { permission, model }.Concat(actions).ToArray();
                Rect? previous = null;
                foreach (var control in controls)
                {
                    control.IsEffectivelyVisible.Should().BeTrue();
                    control.Bounds.Height.Should().Be(28);
                    control.Bounds.Width.Should().BeGreaterThanOrEqualTo(28, "every toolbar target stays usable");
                    var bounds = new Rect(control.TranslatePoint(default, border)!.Value, control.Bounds.Size);
                    bounds.Left.Should().BeGreaterThanOrEqualTo(border.BorderThickness.Left + border.Padding.Left);
                    bounds.Right.Should().BeLessThanOrEqualTo(border.Bounds.Width - border.BorderThickness.Right - border.Padding.Right);
                    bounds.Bottom.Should().BeLessThanOrEqualTo(border.Bounds.Height - border.BorderThickness.Bottom - border.Padding.Bottom);
                    if (previous is { } earlier)
                    {
                        bounds.Left.Should().BeGreaterThanOrEqualTo(earlier.Right, "the model label cannot cover another action");
                        bounds.Center.Y.Should().BeApproximately(earlier.Center.Y, 0.01);
                    }
                    previous = bounds;
                }
                foreach (var chip in new[] { permission, model })
                {
                    var label = chip.GetVisualDescendants().OfType<TextBlock>().Single();
                    var centre = label.TranslatePoint(new Rect(label.Bounds.Size).Center, chip)!.Value;
                    centre.Y.Should().BeApproximately(14, 0.5, "the label must be centred within the hit area");
                    label.Bounds.Height.Should().BeLessThan(chip.Bounds.Height - 2, "the text line must not stretch to the top of the target");
                }
                foreach (var action in actions)
                {
                    action.Bounds.Size.Should().Be(new Size(28, 28));
                    var glyph = (Control)action.Content!;
                    var side = action.Name switch
                    {
                        "SubmitOptions" => 10,
                        "ToolsButton" or "AttachmentButton" or "SessionPushToTalk" => 14,
                        _ => 16,
                    };
                    glyph.Bounds.Size.Should().Be(new Size(side, side));
                    glyph.TranslatePoint(new Point(side / 2.0, side / 2.0), action)!.Value.Should().Be(new Point(14, 14));
                    AutomationProperties.GetName(action).Should().NotBeNullOrWhiteSpace();
                    ToolTip.GetTip(action).Should().NotBeNull();
                }
                var send = view.FindControl<Button>("SubmitMessage")!;
                AutomationProperties.GetName(send).Should().Be("Send to this conversation");
                ToolTip.GetTip(send).Should().Be(AutomationProperties.GetName(send));
                var options = view.FindControl<Button>("SubmitOptions")!;
                options.TranslatePoint(default, border)!.Value.X.Should().Be(send.TranslatePoint(new Point(send.Bounds.Width, 0), border)!.Value.X,
                    "Send and its options share one edge as a split control without overlapping targets");
                foreach (var target in new[] { send, options })
                {
                    foreach (var edge in new Point[] { new(1, 1), new(27, 27), new(1, 14), new(27, 14) })
                    {
                        var hit = window.InputHitTest(target.TranslatePoint(edge, window)!.Value) as Visual;
                        hit?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault().Should().BeSameAs(target,
                            "each target includes its unpainted edges and the divider must not intercept clicks");
                    }
                }
                composer.Text.Should().Be("unsent compact toolbar message");
                model.Content.Should().Be(modelLabel, "narrow layout must not replace the selected model identity");
                AutomationProperties.GetName(model).Should().Be(modelName);
            }
            f.Admission.Calls.Should().Be(0);
            f.Native.Voice.StartCalls.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ComposerToolbarKeepsFlatStatesVisibleKeyboardFocusAndDisabledGeometry(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var window = f.Window!;
            var view = window.SessionView;
            PrepareComposerTheme(window, dark);
            f.Model.ComposerBody = "kept while focusing toolbar";
            var permission = view.FindControl<ToggleButton>("PermissionChip")!;
            var send = view.FindControl<Button>("SubmitMessage")!;
            var options = view.FindControl<Button>("SubmitOptions")!;
            permission.IsEnabled = true;
            foreach (var expanded in ComposerLayoutModes)
            {
                window.ShowSessions(expanded, activate: false);
                await view.Operation;
                HeadlessSession.SetActivation(window, true);
                window.MouseMove(new Point(1, 1));
                RenderComposerToolbar(window);
                AssertSendSurface(window, send);
                foreach (var control in new Button[] { permission, view.FindControl<Button>("ToolsButton")!, view.FindControl<ToggleButton>("AttachmentButton")!, send, options })
                {
                    var bounds = control.Bounds;
                    var presenter = ComposerPresenter(control);
                    var other = control == send ? options : control == options ? send : null;
                    var idle = other is null ? Colors.Transparent : ComposerResourceColor(window, "KoraAccentBrush");
                    ComposerColor(presenter.BorderBrush ?? Brushes.Transparent).Should().Be(Colors.Transparent);
                    ComposerColor(presenter.Background).Should().Be(idle,
                        "{0} keeps its idle style (enabled: {1}, control background: {2})",
                        control.Name, control.IsEnabled, control.Background);
                    var point = control.TranslatePoint(new Point(12, 1), window)!.Value;
                    window.MouseMove(point);
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.Background).Should().Be(ComposerResourceColor(window,
                        other is null ? "KoraSurfaceAltBrush" : "KoraPrimaryBrush"));
                    if (other is not null) { ComposerColor(ComposerPresenter(other).Background).Should().Be(idle); }
                    window.MouseDown(point, MouseButton.Left);
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.Background).Should().Be(ComposerResourceColor(window,
                        other is null ? "KoraBorderBrush" : "KoraForegroundBrush"));
                    window.MouseMove(new Point(1, 1));
                    window.MouseUp(new Point(1, 1), MouseButton.Left);
                    window.FocusManager!.Focus(null);
                    control.Focus(NavigationMethod.Tab).Should().BeTrue();
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.BorderBrush).Should().Be(ComposerResourceColor(window,
                        other is null ? "KoraAccentBrush" : "KoraAccentForegroundBrush"));
                    if (other is not null) { ComposerColor(ComposerPresenter(other).BorderBrush).Should().Be(Colors.Transparent); }
                    presenter.BorderThickness.Should().Be(new Thickness(1));
                    control.Bounds.Should().Be(bounds, "focus and pointer states must not resize the toolbar");
                    window.FocusManager.Focus(null);
                    control.IsEnabled = false;
                    RenderComposerToolbar(window);
                    control.Opacity.Should().Be(0.45);
                    ComposerColor(presenter.Background).Should().Be(other is null ? Colors.Transparent
                        : ComposerResourceColor(window, "KoraMutedForegroundBrush"));
                    control.Bounds.Should().Be(bounds);
                    control.IsEnabled = true;
                }
                permission.IsChecked = true;
                RenderComposerToolbar(window);
                var openPresenter = ComposerPresenter(permission);
                ComposerColor(openPresenter.Background).Should().Be(ComposerResourceColor(window, "KoraSurfaceAltBrush"));
                permission.IsChecked = false;
                Dispatcher.UIThread.RunJobs();
                f.Model.ComposerBody.Should().Be("kept while focusing toolbar");
            }
            f.Admission.Calls.Should().Be(0);
            f.Native.Voice.StartCalls.Should().Be(0);
        });
    }

    private static ContentPresenter ComposerPresenter(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>()
            .Single(value => string.Equals(value.Name, "PART_ContentPresenter", StringComparison.Ordinal));

    private static void AssertSendSurface(Window window, Button send)
    {
        using var frame = window.CaptureRenderedFrame();
        frame.Should().NotBeNull();
        using var stream = new MemoryStream();
        frame!.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        using var pixels = SKBitmap.Decode(stream);
        var origin = send.TranslatePoint(default, window)!.Value;
        SKColor Pixel(int x, int y) => pixels.GetPixel((int)((origin.X + x) * window.RenderScaling),
            (int)((origin.Y + y) * window.RenderScaling));
        var accent = ComposerResourceColor(window, "KoraAccentBrush");
        var fill = new SKColor(accent.R, accent.G, accent.B, accent.A);
        foreach (var x in new[] { 23, 32 })
        {
            Enumerable.Range(0, 28).Where(y => Pixel(x, y) == fill).Should().Equal(Enumerable.Range(2, 24),
                "both halves paint a centred 24px surface inside 28px targets");
        }
        Pixel(0, 2).Should().NotBe(fill, "the outside corners are rounded");
        Pixel(55, 2).Should().NotBe(fill);
        Pixel(27, 4).Should().Be(fill);
        Pixel(27, 14).Should().NotBe(fill, "a short divider separates Send and its menu");
        Pixel(27, 23).Should().Be(fill);
        Pixel(14, 18).Should().NotBe(fill, "the up arrow has a vertical stem");
        Pixel(42, 15).Should().NotBe(fill, "the menu chevron points down");
    }

    private static void PrepareComposerTheme(Window window, bool dark)
    {
        var presentation = new Avalonia.Application();
        NativeUxFixtureHost.LoadPresentation(presentation);
        var resources = presentation.Resources;
        presentation.Resources = new ResourceDictionary();
        window.Resources = resources;
        var styles = presentation.Styles.ToArray();
        presentation.Styles.Clear();
        for (var index = styles.Length - 1; index >= 0; index--) { window.Styles.Insert(0, styles[index]); }
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    private static void RenderComposerToolbar(Window window)
    {
        window.UpdateLayout();
        using (window.CaptureRenderedFrame()) { }
    }

    private static Color ComposerResourceColor(Window window, string key)
    {
        window.TryGetResource(key, window.ActualThemeVariant, out var resource).Should().BeTrue();
        return ComposerColor(resource.Should().BeAssignableTo<IBrush>().Which);
    }

    private static Color ComposerColor(IBrush? brush) =>
        brush.Should().BeAssignableTo<ISolidColorBrush>().Which.Color;

    [Fact]
    public async Task TrayNewSessionBypassesRecentSelectionAndCreatesExactlyOneChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            f.Sessions.ShowStartupWorkspace(false, static () => true);
            var window = f.Window!;
            var before = await f.Native.Interactions.ReadMetadataPageAsync(null, 25, f.Native.Token);
            var selected = new HashSet<Guid>();
            f.Model.PropertyChanged += (_, _) =>
            {
                if (f.Model.SelectedSessionRecord is { } row) { selected.Add(row.Authority.SessionId.Value); }
            };
            window.Hide();
            await window.StartNewSessionAsync();
            var created = f.Model.SelectedSessionRecord!;
            var after = await f.Native.Interactions.ReadMetadataPageAsync(null, 25, f.Native.Token);
            after.Records.Length.Should().Be(before.Records.Length + 1);
            before.Records.Should().NotContain(row => row.Authority.SessionId == created.Authority.SessionId);
            selected.Should().Equal(created.Authority.SessionId.Value);
            window.IsExpanded.Should().BeFalse();
            window.IsSessionWorkspacePresented.Should().BeTrue();
            f.Model.CanCompose.Should().BeTrue();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task AttachmentMenuEscapeAndChangedSessionRetireTheOriginalGesture()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var view = window.SessionView;
            var catalogue = 0;
            view.BindAttachmentCatalogue(() => catalogue++);
            var toggle = view.FindControl<ToggleButton>("AttachmentButton")!;
            var browse = view.FindControl<Button>("BrowseAttachments")!;
            HeadlessSession.SetActivation(window, true);
            toggle.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            browse.Focus().Should().BeTrue();
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            toggle.IsChecked.Should().BeFalse();
            toggle.IsFocused.Should().BeTrue();
            window.IsVisible.Should().BeTrue();
            toggle.IsChecked = true;
            await f.Model.OpenAsync(f.Model.Sessions.First(row => row != f.Model.SelectedSessionRecord && row.Authority.IsActive));
            toggle.IsChecked.Should().BeFalse();
            browse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            catalogue.Should().Be(0);
            toggle.IsChecked = true;
            browse.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            catalogue.Should().Be(1);
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task NewChatOpensAnEmptySessionInPlaceAndKeepsTheOtherSessionsUnsentInput()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Model.ComposerBody = "kept for the first topic";
            var windows = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => windows++);
            var view = f.Window!.SessionView;
            view.FindControl<Button>("NewConversation")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await view.Operation;
            Dispatcher.UIThread.RunJobs();

            var created = f.Model.SelectedSessionRecord!;
            created.Metadata!.Name.Value.Should().Be(SessionsViewModel.NewChatName);
            created.Authority.IsActive.Should().BeTrue();
            created.Authority.SessionId.Should().NotBe(f.Conversation.Authority.SessionId);
            f.Model.Sessions.Should().Contain(created, "the new session is listed immediately");
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.ComposerBody.Should().BeEmpty();
            f.Model.CanCompose.Should().BeTrue("the new session is ready to type into");
            f.Window.IsSessionWorkspacePresented.Should().BeTrue();
            windows.Should().Be(0, "a new session opens in place");

            await f.SelectConversation();
            f.Model.ComposerBody.Should().Be("kept for the first topic");
        });
    }

    [Fact]
    public async Task RetiredDraftCommandDoesNotWriteOrSendFromChat()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            var count = f.Model.Sessions.Count;
            const string input = "open new request private extra text";
            f.Model.ComposerBody = input;

            await f.Model.SubmitConversationAsync();

            f.Model.ConversationStatus.Should().Contain("no longer available").And.Contain("New session");
            f.Model.ComposerBody.Should().Be(input);
            f.Model.KoraEntries.Should().BeEmpty();
            f.Model.ConversationMessages.Should().BeEmpty();
            f.Model.Sessions.Should().HaveCount(count);
            f.Admission.Calls.Should().Be(0);
            var saved = await f.Native.Interactions.ReadConversationDraftAsync(f.Conversation.Authority.SessionId, f.Native.Token);
            saved.Draft.Body.Should().BeNull();
        });
    }

    [Fact]
    public async Task ChatMicrophoneIsPushToTalkRatherThanDictation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            Dispatcher.UIThread.RunJobs();
            var view = f.Window!.SessionView;
            var microphone = view.FindControl<Button>("SessionPushToTalk")!;
            f.Native.Main.IsPushToTalkVisible.Should().BeTrue("this fixture has no wake-word listener");
            microphone.IsEffectivelyVisible.Should().BeTrue();
            microphone.IsEnabled.Should().Be(f.Native.Main.CanPushToTalk);
            Avalonia.Automation.AutomationProperties.GetName(microphone).Should().Be("Push to talk; hold while speaking");
            view.GetVisualDescendants().OfType<SessionDictationButton>().Should().BeEmpty(
                "the primary session offers push-to-talk, not literal dictation");
        });
    }
}
