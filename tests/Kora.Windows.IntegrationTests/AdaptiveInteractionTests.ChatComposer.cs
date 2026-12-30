using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;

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
                foreach (var action in actions)
                {
                    action.Bounds.Size.Should().Be(new Size(28, 28));
                    var glyph = (Control)action.Content!;
                    var side = action.Name is "SubmitOptions" ? 10 : 16;
                    glyph.Bounds.Size.Should().Be(new Size(side, side), "the send options chevron is a smaller secondary glyph");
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
                send.BorderThickness.Right.Should().Be(0, "the options button's left border is the only divider");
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
                foreach (var control in new Button[] { permission, view.FindControl<Button>("ToolsButton")!, view.FindControl<ToggleButton>("AttachmentButton")!, send, options })
                {
                    var bounds = control.Bounds;
                    var presenter = control.GetVisualDescendants().OfType<ContentPresenter>()
                        .Single(value => string.Equals(value.Name, "PART_ContentPresenter", StringComparison.Ordinal));
                    var outlined = ReferenceEquals(control, send) || ReferenceEquals(control, options);
                    ComposerColor(presenter.BorderBrush ?? Brushes.Transparent).Should().Be(outlined
                        ? ComposerResourceColor(window, "KoraBorderBrush") : Colors.Transparent,
                        "Send and its options read as one outlined split control while the other actions stay flat");
                    ComposerColor(presenter.Background).Should().Be(Colors.Transparent,
                        "{0} keeps its idle style (enabled: {1}, control background: {2})",
                        control.Name, control.IsEnabled, control.Background);
                    var point = control.TranslatePoint(new Point(12, 12), window)!.Value;
                    window.MouseMove(point);
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.Background).Should().Be(ComposerResourceColor(window, "KoraSurfaceAltBrush"));
                    window.MouseDown(point, MouseButton.Left);
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.Background).Should().Be(ComposerResourceColor(window, "KoraBorderBrush"));
                    window.MouseMove(new Point(1, 1));
                    window.MouseUp(new Point(1, 1), MouseButton.Left);
                    window.FocusManager!.Focus(null);
                    control.Focus(NavigationMethod.Tab).Should().BeTrue();
                    RenderComposerToolbar(window);
                    ComposerColor(presenter.BorderBrush).Should().Be(ComposerResourceColor(window, "KoraAccentBrush"));
                    presenter.BorderThickness.Should().Be(new Thickness(1));
                    control.Bounds.Should().Be(bounds, "focus and pointer states must not resize the toolbar");
                    window.FocusManager.Focus(null);
                    control.IsEnabled = false;
                    RenderComposerToolbar(window);
                    control.Opacity.Should().Be(0.45);
                    ComposerColor(presenter.Background).Should().Be(Colors.Transparent);
                    control.Bounds.Should().Be(bounds);
                    control.IsEnabled = true;
                }
                permission.IsChecked = true;
                RenderComposerToolbar(window);
                var openPresenter = permission.GetVisualDescendants().OfType<ContentPresenter>()
                    .Single(value => string.Equals(value.Name, "PART_ContentPresenter", StringComparison.Ordinal));
                ComposerColor(openPresenter.Background).Should().Be(ComposerResourceColor(window, "KoraSurfaceAltBrush"));
                permission.IsChecked = false;
                Dispatcher.UIThread.RunJobs();
                f.Model.ComposerBody.Should().Be("kept while focusing toolbar");
            }
            f.Admission.Calls.Should().Be(0);
            f.Native.Voice.StartCalls.Should().Be(0);
        });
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
