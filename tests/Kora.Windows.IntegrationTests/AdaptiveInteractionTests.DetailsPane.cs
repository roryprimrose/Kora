using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResizingDetailsPreservesTheExactReaderAndConversation(bool keyboard)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var view = await OpenDetailsResult(f);
            var window = f.Window!;
            var panes = view.FindControl<Grid>("ReadingPanes")!;
            panes.ColumnDefinitions[0].Width = new(2, GridUnitType.Star);
            panes.ColumnDefinitions[2].Width = new(1, GridUnitType.Star);
            // Finish the headless window resize before measuring the split, not during the first Find.
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            void AssertTwoToOneSplit() => panes.ColumnDefinitions[2].ActualWidth.Should()
                .BeApproximately((panes.Bounds.Width - panes.ColumnDefinitions[1].ActualWidth) / 3, 1);
            AssertTwoToOneSplit();
            var originalDetailWidth = panes.ColumnDefinitions[2].ActualWidth;
            var originalWindowWidth = window.Width;
            var originalWindowHeight = window.Height;
            var reader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            reader.FindControl<CheckBox>("SourceToggle")!.IsChecked = true;
            var text = reader.FindControl<TextBox>("ContentReader")!;
            text.SelectionStart = 2;
            text.SelectionEnd = 8;
            var search = reader.FindControl<TextBox>("SearchInput")!;
            search.Text = "exact";
            reader.FindControl<Button>("FirstMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertTwoToOneSplit();
            panes.ColumnDefinitions[2].ActualWidth.Should().BeApproximately(originalDetailWidth, 1,
                "showing Find controls must preserve the original split");
            var findSummary = reader.FindControl<TextBlock>("FindSummary")!.Text;
            var conversationScroll = view.FindControl<ScrollViewer>("ConversationScroll")!;
            var originalOffset = conversationScroll.Offset;
            var calls = f.Admission.Calls;
            var divider = view.FindControl<GridSplitter>("DetailsDivider")!;
            divider.IsEffectivelyVisible.Should().BeTrue();
            ControlAutomationPeer.CreatePeerForElement(divider)!.GetName().Should().Be("Resize conversation and Details panes");
            if (keyboard)
            {
                divider.Focus().Should().BeTrue();
                window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            }
            else
            {
                using var frame = window.CaptureRenderedFrame();
                var start = divider.TranslatePoint(new Point(divider.Bounds.Width / 2, divider.Bounds.Height / 2), window)!.Value;
                var end = start - new Vector(100, 0);
                window.MouseMove(start);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(end, RawInputModifiers.LeftMouseButton);
                window.MouseUp(end, MouseButton.Left);
            }
            window.UpdateLayout();
            var resized = panes.ColumnDefinitions[2].ActualWidth;
            resized.Should().BeGreaterThan(originalDetailWidth);
            panes.ColumnDefinitions[0].ActualWidth.Should().BeGreaterThanOrEqualTo(320);
            view.FindControl<TextBox>("SessionComposer")!.IsEffectivelyVisible.Should().BeTrue();

            window.Width = 640;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            divider.IsEffectivelyVisible.Should().BeFalse();
            window.Width = originalWindowWidth;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            divider.IsEffectivelyVisible.Should().BeTrue();
            panes.ColumnDefinitions[2].ActualWidth.Should().BeApproximately(resized, 1);
            window.Width.Should().Be(originalWindowWidth);
            window.Height.Should().Be(originalWindowHeight);
            view.GetVisualDescendants().OfType<DetailContentView>().Single().Should().BeSameAs(reader);
            text.Text.Should().Be("An exact report with wide source and an exact ending.");
            text.SelectionStart.Should().Be(2);
            text.SelectionEnd.Should().Be(8);
            search.Text.Should().Be("exact");
            reader.FindControl<TextBlock>("FindSummary")!.Text.Should().Be(findSummary);
            conversationScroll.Offset.Should().Be(originalOffset);
            f.Model.ComposerBody.Should().Be("independent unsent input");
            f.Model.SelectedSessionRecord.Should().Be(f.Conversation);
            f.Model.ConversationMessages.Should().ContainSingle();
            f.Admission.Calls.Should().Be(calls, "changing a reading split cannot submit or execute work");
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("session")]
    [InlineData("privacy")]
    [InlineData("compact")]
    public async Task RetiredDetailsCaptionCannotRevealContentOrChangeTheHiddenSplit(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var view = await OpenDetailsResult(f);
            var panes = view.FindControl<Grid>("ReadingPanes")!;
            panes.ColumnDefinitions[0].Width = new(2, GridUnitType.Star);
            panes.ColumnDefinitions[2].Width = new(1, GridUnitType.Star);
            f.Window!.UpdateLayout();
            var reader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            var hide = f.Window.FindControl<Button>("HideSessionDetails")!;
            hide.IsEffectivelyVisible.Should().BeTrue();
            if (string.Equals(boundary, "hide", StringComparison.Ordinal)) { view.HideDetails(); }
            else if (string.Equals(boundary, "compact", StringComparison.Ordinal))
            {
                f.Window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                f.Window.IsExpanded.Should().BeFalse();
                f.Window.FindControl<Button>("ExpandSessions")!.IsEffectivelyVisible.Should().BeTrue();
            }
            else if (string.Equals(boundary, "session", StringComparison.Ordinal))
            { await f.Model.SelectAsync(f.Model.Sessions.First(row => row.Authority != f.Conversation.Authority)); }
            else
            {
                f.Native.Main.CloseForObservedPrivacyEvent("Synthetic Details retirement", hidePresentation: true);
                await f.Native.Main.PrivacyClosureTask;
            }
            var hiddenConversationWidth = panes.ColumnDefinitions[0].Width;
            hide.IsVisible.Should().BeFalse();
            hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            f.Window.UpdateLayout();

            view.DetailsVisible.Should().BeFalse();
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            panes.ColumnDefinitions[0].Width.Should().Be(hiddenConversationWidth);
            panes.ColumnDefinitions[2].Width.Should().Be(new GridLength(0));
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(640, true)]
    [InlineData(640, false)]
    [InlineData(1120, true)]
    [InlineData(1120, false)]
    public async Task DocumentTabCloseAndReaderEscapeRestoreFocusWithoutDuplicateActions(int width, bool escape)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var view = await OpenDetailsResult(f, width);
            var window = f.Window!;
            HeadlessSession.SetActivation(window, true);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var reader = DocumentReader(view);
            var tabs = view.FindControl<TabControl>("DocumentTabs")!;
            var close = tabs.GetVisualDescendants().OfType<Button>().Single(button =>
                string.Equals(button.Name, "CloseDocumentTab", StringComparison.Ordinal));
            close.IsEffectivelyVisible.Should().BeTrue();
            view.FindControl<Button>("ShowChatPane")!.IsEffectivelyVisible.Should().Be(width < 1000);
            view.FindControl<TextBlock>("DetailNavigationStatus")!.IsEffectivelyVisible.Should().BeFalse();
            foreach (var redundant in new[] { view.FindControl<Button>("BackToConversation")!, reader.FindControl<Button>("CloseDetail")! })
            {
                redundant.IsEffectivelyVisible.Should().BeFalse();
                redundant.Focus().Should().BeFalse();
            }

            // Find stays hidden until Ctrl+F, so Escape is pressed from the document itself.
            Control target = escape ? reader.FindControl<TextBox>("ContentReader")! : close;
            target.Focus(NavigationMethod.Tab).Should().BeTrue();
            var key = escape ? Key.Escape : Key.Space;
            var physicalKey = escape ? PhysicalKey.Escape : PhysicalKey.Space;
            window.KeyPress(key, RawInputModifiers.None, physicalKey, escape ? null : " ");
            window.KeyRelease(key, RawInputModifiers.None, physicalKey, escape ? null : " ");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            window.IsVisible.Should().BeTrue();
            view.DetailsVisible.Should().BeFalse();
            tabs.ItemCount.Should().Be(escape ? 1 : 0);
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            view.FindControl<TextBox>("SessionComposer")!.IsFocused.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("independent unsent input");
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Theory]
    [InlineData(320, false, true)]
    [InlineData(640, true, false)]
    [InlineData(1120, true, true)]
    [InlineData(1600, false, false)]
    public async Task DetailsCaptionHidesOnlyTheReaderAndRestoresTheOrigin(int width, bool keyboard, bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            var view = await OpenDetailsResult(f, width);
            var window = f.Window!;
            PrepareComposerTheme(window, dark);
            HeadlessSession.SetActivation(window, true);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            window.ClientSize.Width.Should().Be(width);
            var reader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            var hide = window.FindControl<Button>("HideSessionDetails")!;
            var collapse = window.FindControl<Button>("CollapseWorkbench")!;
            hide.IsEffectivelyVisible.Should().BeTrue();
            hide.Content.Should().BeOfType<Avalonia.Controls.Shapes.Path>();
            ControlAutomationPeer.CreatePeerForElement(hide)!.GetName().Should().Be("Hide details");
            ToolTip.GetTip(hide).Should().Be("Hide details");
            WindowDecorationProperties.GetElementRole(hide).Should().Be(WindowDecorationsElementRole.User);
            hide.TranslatePoint(default, window)!.Value.X.Should().BePositive("the caption needs a draggable region");
            hide.Bounds.Right.Should().Be(collapse.Bounds.Left);
            var close = window.FindControl<Button>("CloseWorkbench")!;
            close.TranslatePoint(new Point(close.Bounds.Width, 0), window)!.Value.X.Should().BeLessThanOrEqualTo(width);
            view.FindControl<Button>("ExpandSessionDetails").Should().BeNull();
            view.FindControl<Button>("HideSessionDetails").Should().BeNull();
            var divider = view.FindControl<GridSplitter>("DetailsDivider")!;
            divider.IsEffectivelyVisible.Should().Be(width >= 1120, $"the session view is {view.Bounds.Width} wide");
            if (width >= 1120)
            {
                var panes = view.FindControl<Grid>("ReadingPanes")!;
                panes.ColumnDefinitions[0].ActualWidth.Should().BeGreaterThanOrEqualTo(320);
                panes.ColumnDefinitions[2].ActualWidth.Should().BeGreaterThanOrEqualTo(400);
            }

            ActivateHide(window, hide, keyboard);
            window.UpdateLayout();

            view.DetailsVisible.Should().BeFalse();
            hide.IsEffectivelyVisible.Should().BeFalse();
            window.IsExpanded.Should().BeTrue();
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            ConversationOrigin(view, f.Model.ConversationMessages.Single()).IsFocused.Should().BeTrue();
            f.Model.ComposerBody.Should().Be("independent unsent input");
            f.Admission.Calls.Should().Be(1);
        });
    }

    private static async Task<SessionInteractionView> OpenDetailsResult(Fixture f, int width = 1600)
    {
        await f.Initialize();
        await f.Run("show sessions");
        await f.SelectConversation();
        f.Admission.AllowUnavailable = true;
        f.Model.ComposerBody = "An exact report with wide source and an exact ending.";
        await f.Model.SubmitConversationAsync();
        await f.Model.ReadConversationAsync();
        Dispatcher.UIThread.RunJobs();
        await f.Model.OpenConversationDetailAsync(f.Model.ConversationMessages.Single());
        f.Model.ComposerBody = "independent unsent input";
        f.Window!.Width = width;
        f.Window.Height = 1000;
        f.Window.UpdateLayout();
        return f.Window.SessionView;
    }

    private static void ActivateHide(Window window, Button button, bool keyboard)
    {
        var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().Single();
        if (keyboard)
        {
            button.Focus(NavigationMethod.Tab).Should().BeTrue();
            RenderComposerToolbar(window);
            ComposerColor(presenter.BorderBrush).Should().Be(ComposerResourceColor(window, "KoraAccentBrush"));
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        }
        else
        {
            using var frame = window.CaptureRenderedFrame();
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            var hit = window.InputHitTest(point) as Visual;
            (ReferenceEquals(hit, button) || hit?.GetVisualAncestors().Contains(button) == true)
                .Should().BeTrue($"the Details caption at {point} must be pointer-reachable, not {hit?.GetType().Name}");
            window.MouseMove(point);
            RenderComposerToolbar(window);
            ComposerColor(presenter.Background).Should().Be(ComposerResourceColor(window, "KoraSurfaceAltBrush"));
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
    }
}
