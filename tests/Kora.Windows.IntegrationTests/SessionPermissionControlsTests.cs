using Avalonia;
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
using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Authorization.SessionPermission;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging.Abstractions;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionPermissionControlsTests
{
    private static readonly string[] ChatPermissionRows = ["PermissionReviewAll", "PermissionModelReview", "PermissionApproveAll"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Chat_permission_rows_highlight_the_whole_row_without_changing_the_policy(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "unsent permission hover check";
            var before = await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            PrepareChatPopupTheme(window, dark);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                Dispatcher.UIThread.RunJobs();
                var chip = view.FindControl<ToggleButton>("PermissionChip")!;
                chip.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var popup = view.FindControl<Popup>("PermissionMenu")!;
                var backing = (Border)popup.Child!;
                var root = TopLevel.GetTopLevel(backing)!;
                ChatBrushColor(backing.Background).Should().Be(ChatResourceColor(window, "KoraSurfaceBrush"));
                ChatBrushColor(backing.Background).A.Should().Be(255, "the menu must not reveal the conversation behind it");
                var clicks = 0;
                foreach (var name in ChatPermissionRows)
                {
                    var row = view.FindControl<Button>(name)!;
                    row.Click += (_, _) => clicks++;
                    var opening = row.Bounds;
                    var text = ((StackPanel)row.Content!).Children.OfType<TextBlock>().ToArray();
                    var presenter = ChatRowPresenter(row);
                    root.FocusManager!.Focus(null);
                    root.MouseMove(new Point(1, 1));
                    RenderChatPopup(root);
                    ChatBrushColor(presenter.Background).Should().Be(Colors.Transparent);
                    var bounds = row.Bounds;
                    bounds.Should().Be(opening, "the neutral render must not resize the opening row");
                    foreach (var target in new Control[] { text[0], text[1], row })
                    {
                        var point = target.TranslatePoint(new Point(target.Bounds.Width - 5, target.Bounds.Height / 2), root)!.Value;
                        root.MouseMove(point);
                        RenderChatPopup(root);
                        ChatBrushColor(presenter.Background).Should().Be(ChatResourceColor(window, "KoraAccentBrush"));
                        foreach (var label in text)
                        {
                            ChatBrushColor(label.Foreground).Should().Be(ChatResourceColor(window, "KoraAccentForegroundBrush"));
                        }
                        AssertChatRowPixels(root, row, ChatResourceColor(window, "KoraAccentBrush"));
                        presenter.BorderThickness.Should().Be(row.BorderThickness);
                        row.Bounds.Should().Be(bounds, "hover must not move or resize either line");
                    }
                    var pressed = row.TranslatePoint(new Point(row.Bounds.Width - 5, row.Bounds.Height / 2), root)!.Value;
                    root.MouseDown(pressed, MouseButton.Left);
                    RenderChatPopup(root);
                    row.Bounds.Should().Be(bounds);
                    ChatBrushColor(presenter.Background).Should().Be(ChatResourceColor(window, "KoraPrimaryBrush"));
                    root.MouseMove(new Point(1, 1));
                    root.MouseUp(new Point(1, 1), MouseButton.Left);
                    root.FocusManager.Focus(null);
                    RenderChatPopup(root);
                    ChatBrushColor(presenter.Background).Should().Be(Colors.Transparent);
                    ChatBrushColor(text[1].Foreground).Should().Be(ChatResourceColor(window, "KoraMutedForegroundBrush"));
                    row.Focus(NavigationMethod.Tab).Should().BeTrue();
                    RenderChatPopup(root);
                    ChatBrushColor(presenter.Background).Should().Be(ChatResourceColor(window, "KoraAccentBrush"));
                    ChatBrushColor(presenter.BorderBrush).Should().Be(ChatResourceColor(window, "KoraAccentForegroundBrush"));
                    presenter.BorderThickness.Should().Be(new Thickness(1));
                    row.Bounds.Should().Be(bounds);
                    root.FocusManager.Focus(null);
                    row.IsEnabled = false;
                    root.MouseMove(pressed);
                    RenderChatPopup(root);
                    ChatBrushColor(presenter.Background).Should().Be(Colors.Transparent);
                    ChatBrushColor(presenter.Foreground).Should().Be(ChatResourceColor(window, "KoraMutedForegroundBrush"));
                    row.Focus(NavigationMethod.Tab).Should().BeFalse();
                    presenter.BorderThickness.Should().Be(row.BorderThickness);
                    row.Bounds.Should().Be(bounds);
                    AssertChatRowPixels(root, row, ChatResourceColor(window, "KoraSurfaceBrush"));
                    row.IsEnabled = true;
                }
                clicks.Should().Be(0);
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Should().BeEquivalentTo(before);
                model.PermissionChipLabel.Should().Be("Review all");
                model.ComposerBody.Should().Be("unsent permission hover check");
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
                popup.IsOpen.Should().BeTrue();
                chip.IsChecked = false;
            }
            finally { window.Close(); model.Close(); }
        });
    }

    internal static void PrepareChatPopupTheme(Window window, bool dark)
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

    internal static void RenderChatPopup(TopLevel root)
    {
        root.UpdateLayout();
        using (root.CaptureRenderedFrame()) { }
    }

    internal static ContentPresenter ChatRowPresenter(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().Single(presenter =>
            string.Equals(presenter.Name, "PART_ContentPresenter", StringComparison.Ordinal));

    internal static Color ChatResourceColor(Window window, string key)
    {
        window.TryGetResource(key, window.ActualThemeVariant, out var resource).Should().BeTrue();
        return ChatBrushColor(resource.Should().BeAssignableTo<IBrush>().Which);
    }

    internal static Color ChatBrushColor(IBrush? brush) =>
        brush.Should().BeAssignableTo<ISolidColorBrush>().Which.Color;

    private static void AssertChatRowPixels(TopLevel root, Button row, Color expected)
    {
        using var frame = root.CaptureRenderedFrame();
        frame.Should().NotBeNull();
        using var stream = new MemoryStream();
        frame!.Save(stream, PngBitmapEncoderOptions.Default);
        stream.Position = 0;
        using var pixels = SKBitmap.Decode(stream);
        Point[] samples =
        [
            new(5, 5),
            new(row.Bounds.Width - 5, row.Bounds.Height / 2),
            new(row.Bounds.Width - 5, row.Bounds.Height - 5),
        ];
        foreach (var sample in samples)
        {
            var point = row.TranslatePoint(sample, root)!.Value;
            pixels.GetPixel((int)(point.X * root.RenderScaling), (int)(point.Y * root.RenderScaling))
                .Should().Be(new SKColor(expected.R, expected.G, expected.B, expected.A),
                    "the highlight must cover the label and description as one opaque row");
        }
    }

    [Theory]
    [InlineData(RequestOrigin.LocalUi)]
    [InlineData(RequestOrigin.ActivatedVoice)]
    public async Task AppliedChatLevelFollowsExactOriginalChannelCommitWithoutManualPolicyReload(RequestOrigin origin)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time,
                    NullLogger<DurableEvidenceQuery>.Instance), access, NullLogger<SessionsViewModel>.Instance);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.CurrentSessionPermission.Should().Be("Permission level: Review all");
                var commands = new SessionPermissionCommandService(workspace, access, f.Time);
                var id = f.Request.SessionId.Value;
                await commands.ExecuteAsync(new(SessionCommandOperation.PermissionReview, id)
                    { PermissionLevel = SessionPermissionLevel.ApproveAll }, origin, static () => true, f.Token);
                model.CurrentSessionPermission.Should().Be("Permission level: Review all");
                await commands.ExecuteAsync(new(SessionCommandOperation.PermissionConfirm, id),
                    origin, static () => true, f.Token);
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(static () => { });
                model.CurrentSessionPermission.Should().Be("Permission level: Approve all");
                model.PermissionChoice.Should().Be((int)SessionPermissionLevel.ApproveAll);
                model.CanConfirmPermission.Should().BeFalse();
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            finally { model.Close(); }
        });
    }

    [Fact]
    public async Task Native_controls_review_cancel_and_confirm_the_exact_session_without_selection_authority()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var control = new SessionPermissionControls { DataContext = model };
            var window = new Window { Content = control };
            window.Show();
            try
            {
                ((Expander)control.Content!).IsExpanded = true;
                control.FindControl<Button>("ReadPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await control.Operation;
                control.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = 2;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
                control.FindControl<Button>("ReviewPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.CanConfirmPermission.Should().BeTrue();
                control.FindControl<Button>("CancelPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                model.CanConfirmPermission.Should().BeFalse();
                control.FindControl<Button>("ReviewPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                control.FindControl<Button>("ConfirmPolicy")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await control.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ApproveAll);
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task Chat_permission_menu_applies_the_picked_level_to_the_exact_session_in_one_step()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(WindowsSqliteSessionWorkspaceTests.Service(f, access),
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            window.Show();
            try
            {
                window.UpdateLayout();
                model.PermissionChipLabel.Should().Be("Review all");
                view.FindControl<Button>("PermissionApproveAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ApproveAll);
                model.PermissionChipLabel.Should().Be("Approve all");
                model.CanConfirmPermission.Should().BeFalse("nothing is left awaiting a separate confirmation");
                (await f.Store.ReadGrantsAsync(f.Token)).Should().BeEmpty("a permission level is session policy, not a grant");
                view.FindControl<Button>("PermissionReviewAll")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.Operation;
                (await f.Store.ReadSessionPermissionAsync(f.Request.SessionId, f.Token)).Level.Should().Be(SessionPermissionLevel.ReviewAll);
            }
            finally { window.Close(); model.Close(); }
        });
    }
}
