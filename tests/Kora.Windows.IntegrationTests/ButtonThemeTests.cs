using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ButtonThemeTests
{
    private static readonly string[] ActivityRows = ["Active session", "Done session"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ActivityInputsStyleTheRenderedFluentBordersAndKeepFocusValidationAndDisabledStates(bool dark) =>
        HeadlessSession.RunAsync(() =>
        {
            var button = new Button { Content = "Outside input" };
            var window = StyledWindow(button, dark);
            window.Height = 330;
            window.Styles.Add(new StyleInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Controls/ActivityWorkspaceStyles.axaml") });
            var text = new TextBox { Classes = { "activity-input" }, PlaceholderText = "Optional words", Width = 260 };
            var choice = new ComboBox { Classes = { "activity-input" }, ItemsSource = ActivityRows, PlaceholderText = "Any session", Width = 260 };
            var unstyled = new TextBox { Width = 260 };
            var panel = (StackPanel)window.Content!;
            panel.Spacing = 10;
            panel.Children.Add(text);
            panel.Children.Add(choice);
            panel.Children.Add(unstyled);
            try
            {
                window.Show();
                window.MouseMove(new Point(1, 1));
                button.Focus(NavigationMethod.Tab);
                Render(window);
                var textBorder = InputBorder(text, "PART_BorderElement");
                var choiceBorder = InputBorder(choice, "Background");
                foreach (var border in new[] { textBorder, choiceBorder })
                {
                    border.CornerRadius.Should().Be(new CornerRadius(7));
                    border.BorderThickness.Should().Be(new Thickness(1));
                    ColorOf(border.Background).Should().Be(ResourceColor(window, "KoraSurfaceBrush"));
                    ColorOf(border.BorderBrush).Should().Be(ResourceColor(window, "KoraBorderBrush"));
                }
                text.Bounds.Height.Should().Be(32);
                choice.Bounds.Height.Should().Be(32);
                text.Padding.Should().Be(new Thickness(10, 4));
                choice.Padding.Should().Be(new Thickness(10, 4));
                unstyled.CornerRadius.Should().NotBe(new CornerRadius(7), "the input styling is opt-in, not a global change");
                var watermarks = text.GetVisualDescendants().OfType<TextBlock>().Where(block =>
                    string.Equals(block.Text, "Optional words", StringComparison.Ordinal) && block.IsEffectivelyVisible).ToArray();
                watermarks.Should().NotBeEmpty();
                foreach (var watermark in watermarks)
                {
                    ColorOf(watermark.Foreground).Should().Be(ResourceColor(window, "KoraMutedForegroundBrush"), watermark.Name);
                    watermark.Opacity.Should().Be(1);
                }
                var placeholder = choice.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                    string.Equals(block.Text, "Any session", StringComparison.Ordinal));
                ColorOf(placeholder.Foreground).Should().Be(ResourceColor(window, "KoraMutedForegroundBrush"));
                var bounds = text.Bounds;
                var point = text.TranslatePoint(new Point(bounds.Width / 2, bounds.Height / 2), window)!.Value;
                window.MouseMove(point);
                Render(window);
                ColorOf(textBorder.Background).Should().Be(ResourceColor(window, "KoraSurfaceAltBrush"));
                window.MouseMove(new Point(1, 1));
                text.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(textBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                text.Classes.Add("invalid");
                Render(window);
                ColorOf(textBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraErrorBrush"));
                window.MouseMove(point);
                Render(window);
                ColorOf(textBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraErrorBrush"));
                text.Classes.Remove("invalid");
                DataValidationErrors.SetErrors(text, [new InvalidOperationException("Invalid test input")]);
                Render(window);
                ColorOf(textBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraErrorBrush"));
                DataValidationErrors.SetErrors(text, null);
                window.MouseMove(new Point(1, 1));
                choice.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(choiceBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                choice.IsDropDownOpen = true;
                Render(window);
                ColorOf(choiceBorder.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                choice.IsDropDownOpen = false;
                text.IsEnabled = false;
                choice.IsEnabled = false;
                Render(window);
                text.Opacity.Should().Be(0.55);
                choice.Opacity.Should().Be(0.55);
                ColorOf(textBorder.Background).Should().Be(ResourceColor(window, "KoraSurfaceAltBrush"));
                ColorOf(choiceBorder.Background).Should().Be(ResourceColor(window, "KoraSurfaceAltBrush"));
                text.Bounds.Should().Be(bounds);
            }
            finally { window.Close(); }
        });

    private static Border InputBorder(Control control, string name) =>
        control.GetVisualDescendants().OfType<Border>().Single(border => string.Equals(border.Name, name, StringComparison.Ordinal));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ActivityWorkspaceKeepsSecondaryActionsLightweightAndSelectionDistinctFromFocus(bool dark) =>
        HeadlessSession.RunAsync(() =>
        {
            var clicks = 0;
            var button = new Button { Content = "Refresh sessions" };
            button.Click += (_, _) => clicks++;
            var window = StyledWindow(button, dark);
            window.Styles.Add(new StyleInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Controls/ActivityWorkspaceStyles.axaml") });
            var list = new ListBox { ItemsSource = ActivityRows, Height = 100 };
            ((StackPanel)window.Content!).Children.Add(list);
            window.Height = 260;
            try
            {
                window.Show();
                window.MouseMove(new Point(1, 1));
                Render(window);
                button.BorderThickness.Should().Be(default(Thickness));
                ColorOf(Presenter(button).Background).Should().Be(Colors.Transparent);
                button.Bounds.Height.Should().Be(28);
                button.Bounds.Width.Should().BeLessThan(list.Bounds.Width, "secondary text actions are content-sized");
                ColorOf(list.Background).Should().Be(Colors.Transparent);
                list.BorderThickness.Should().Be(default(Thickness));
                var row = (ListBoxItem)list.ContainerFromIndex(0)!;
                row.Padding.Should().Be(new Thickness(8, 6));
                row.Bounds.Height.Should().BeGreaterThanOrEqualTo(44);
                list.SelectedIndex = 0;
                Render(window);
                ColorOf(row.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                var presenter = row.GetVisualDescendants().OfType<ContentPresenter>()
                    .Single(value => string.Equals(value.Name, "PART_ContentPresenter", StringComparison.Ordinal));
                ColorOf(presenter.Background).Should().Be(ResourceColor(window, "KoraSurfaceAltBrush"));
                var bounds = row.Bounds;
                row.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                presenter.BorderThickness.Should().Be(new Thickness(1));
                ColorOf(presenter.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                row.Bounds.Should().Be(bounds);
                button.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(row.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"),
                    "selection remains identifiable after keyboard focus moves away");
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                clicks.Should().Be(1);
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task ApplicationButtonsAreSlimFlatAndKeepTheirKeyboardCommand(bool dark, bool primary) =>
        HeadlessSession.RunAsync(() =>
        {
            var clicks = 0;
            var button = new Button { Content = "Confirm selection" };
            if (primary) { button.Classes.Add("primary"); }
            button.Click += (_, _) => clicks++;
            AutomationProperties.SetName(button, "Confirm selection");
            var window = StyledWindow(button, dark);
            try
            {
                window.Show();
                window.MouseMove(new Point(1, 1));
                Render(window);
                button.Bounds.Height.Should().Be(28);
                button.Padding.Should().Be(new Thickness(8, 3));
                button.CornerRadius.Should().Be(new CornerRadius(3));
                button.BorderThickness.Should().Be(new Thickness(1));
                button.FontSize.Should().Be(13);
                button.FontWeight.Should().Be(FontWeight.Normal);
                var presenter = Presenter(button);
                ColorOf(presenter.Background).Should().Be(primary
                    ? ResourceColor(window, "KoraPrimaryBrush") : Colors.Transparent);
                var bounds = button.Bounds;
                var point = button.TranslatePoint(new Point(bounds.Width / 2, bounds.Height / 2), window)!.Value;

                window.MouseMove(point);
                Render(window);
                ColorOf(presenter.Background).Should().Be(ResourceColor(window,
                    primary ? "KoraAccentBrush" : "KoraSurfaceAltBrush"));
                ColorOf(presenter.Foreground).Should().Be(ResourceColor(window,
                    primary ? "KoraAccentForegroundBrush" : "KoraForegroundBrush"));
                window.MouseDown(point, MouseButton.Left);
                Render(window);
                ColorOf(presenter.Background).Should().Be(ResourceColor(window,
                    primary ? "KoraPrimaryBrush" : "KoraBorderBrush"));
                button.Bounds.Should().Be(bounds);
                window.MouseUp(point, MouseButton.Left);
                window.MouseMove(new Point(1, 1));
                window.FocusManager!.Focus(null);
                button.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(presenter.BorderBrush).Should().Be(ResourceColor(window,
                    primary ? "KoraAccentForegroundBrush" : "KoraAccentBrush"));
                ControlAutomationPeer.CreatePeerForElement(button)!.GetName().Should().Be("Confirm selection");
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                clicks.Should().Be(2);
                button.IsEnabled = true;
                window.RequestedThemeVariant = dark ? ThemeVariant.Light : ThemeVariant.Dark;
                Render(window);
                ColorOf(presenter.Background).Should().Be(primary
                    ? ResourceColor(window, "KoraPrimaryBrush") : Colors.Transparent);
                ColorOf(presenter.Foreground).Should().Be(ResourceColor(window,
                    primary ? "KoraAccentForegroundBrush" : "KoraForegroundBrush"));
                button.Bounds.Should().Be(bounds);
                button.IsEnabled = false;
                Render(window);
                button.Opacity.Should().Be(0.45);
                button.Bounds.Should().Be(bounds);
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                clicks.Should().Be(2);
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false, "response-link")]
    [InlineData(true, "response-link")]
    [InlineData(false, "toolbar")]
    [InlineData(true, "toolbar")]
    [InlineData(false, "pending")]
    [InlineData(true, "pending")]
    public Task SupportingButtonVariantsKeepFlatStatesAndVisibleFocus(bool dark, string variant) =>
        HeadlessSession.RunAsync(() =>
        {
            var button = new Button { Content = "Review choice" };
            button.Classes.Add(variant);
            var window = StyledWindow(button, dark);
            try
            {
                window.Show();
                window.MouseMove(new Point(1, 1));
                Render(window);
                var bounds = button.Bounds;
                bounds.Height.Should().Be(28);
                var presenter = Presenter(button);
                ColorOf(presenter.Background).Should().Be(variant is "pending"
                    ? ResourceColor(window, "KoraPrimaryBrush") : Colors.Transparent);
                var point = button.TranslatePoint(new Point(bounds.Width / 2, bounds.Height / 2), window)!.Value;
                window.MouseMove(point);
                Render(window);
                ColorOf(presenter.Background).Should().Be(variant switch
                {
                    "response-link" => Colors.Transparent,
                    "pending" => ResourceColor(window, "KoraAccentBrush"),
                    _ => ResourceColor(window, "KoraSurfaceAltBrush"),
                });
                ColorOf(presenter.BorderBrush).Should().Be(Colors.Transparent);
                window.MouseMove(new Point(1, 1));
                button.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(presenter.BorderBrush).Should().Be(ResourceColor(window,
                    variant is "pending" ? "KoraAccentForegroundBrush" : "KoraAccentBrush"));
                button.Bounds.Should().Be(bounds);
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CompactGlyphButtonsAreUnboxedAndKeyboardOverflowStillWorks(bool dark) =>
        HeadlessSession.RunAsync(() =>
        {
            var button = new Button
            {
                Classes = { "compact-action" },
                Content = new PathIcon { Data = Geometry.Parse("M 2,2 L 14,2 L 14,14 L 2,14 Z") },
                Flyout = new MenuFlyout { Items = { new MenuItem { Header = "Current response details" } } },
            };
            AutomationProperties.SetName(button, "More response actions");
            ToolTip.SetTip(button, "More response actions");
            var window = StyledWindow(button, dark);
            try
            {
                window.Show();
                window.MouseMove(new Point(1, 1));
                Render(window);
                button.Bounds.Size.Should().Be(new Size(28, 28));
                var presenter = Presenter(button);
                ColorOf(presenter.Background).Should().Be(Colors.Transparent);
                ColorOf(presenter.BorderBrush).Should().Be(Colors.Transparent);
                ((PathIcon)button.Content).Bounds.Size.Should().Be(new Size(16, 16));
                ControlAutomationPeer.CreatePeerForElement(button)!.GetName().Should().Be("More response actions");
                ToolTip.GetTip(button).Should().Be("More response actions");
                button.Focus(NavigationMethod.Tab).Should().BeTrue();
                Render(window);
                ColorOf(presenter.BorderBrush).Should().Be(ResourceColor(window, "KoraAccentBrush"));
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                Render(window);
                button.Flyout.IsOpen.Should().BeTrue();
                button.Flyout.Hide();
            }
            finally { window.Close(); }
        });

    private static Window StyledWindow(Button button, bool dark)
    {
        var window = new Window
        {
            Width = 400,
            Height = 160,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            Content = new StackPanel { Margin = new Thickness(24), Children = { button } },
        };
        var presentation = new Avalonia.Application();
        NativeUxFixtureHost.LoadPresentation(presentation);
        var resources = presentation.Resources;
        presentation.Resources = new ResourceDictionary();
        window.Resources = resources;
        var styles = presentation.Styles.ToArray();
        presentation.Styles.Clear();
        foreach (var style in styles) { window.Styles.Add(style); }
        return window;
    }

    private static void Render(Window window)
    {
        window.UpdateLayout();
        using (window.CaptureRenderedFrame()) { }
    }

    private static ContentPresenter Presenter(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().Single(presenter =>
            string.Equals(presenter.Name, "PART_ContentPresenter", StringComparison.Ordinal));

    private static Color ResourceColor(Window window, string key)
    {
        window.TryGetResource(key, window.ActualThemeVariant, out var resource).Should().BeTrue();
        return ColorOf(resource.Should().BeAssignableTo<IBrush>().Which);
    }

    private static Color ColorOf(IBrush? brush) =>
        brush.Should().BeAssignableTo<ISolidColorBrush>().Which.Color;
}
