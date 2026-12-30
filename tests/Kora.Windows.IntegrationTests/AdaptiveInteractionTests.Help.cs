using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Controls;

using Microsoft.Extensions.Logging.Abstractions;

using SkiaSharp;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Fact]
    public async Task Help_uses_the_same_shell_and_preserves_conversation_input()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            var window = f.Window!;
            f.Model.ComposerBody = "keep while reading help";
            using var typography = HeadlessTestApp.Typography.Bind(f.Native.Main);
            using var help = new DocumentationWindowController(new Guide(), f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance);
            help.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Help, view));
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<DocumentationWindow>((_, _) => opens++);
            window.FindControl<Button>("HelpActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.ActiveActivity.Should().Be(WorkbenchActivity.Help);
            var view = (DocumentationView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            var heading = view.FindControl<StackPanel>("DocumentPanel")!.Children.OfType<TextBlock>().First();
            heading.FontSize.Should().Be(32);
            f.Native.Main.ReaderTextScalePercent = 75;
            await f.Native.Main.AppearanceUpdate;
            Dispatcher.UIThread.RunJobs();
            heading.FontSize.Should().Be(24);
            heading.LineHeight.Should().Be(24 * 1.55);
            opens.Should().Be(0);
            f.Model.ComposerBody.Should().Be("keep while reading help");
            window.FindControl<Button>("SessionsActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await f.Sessions.InteractionOperation;
            Dispatcher.UIThread.RunJobs();
            f.Window.Should().BeSameAs(window);
            f.Model.ComposerBody.Should().Be("keep while reading help");
            f.Admission.Calls.Should().Be(0);
        });
    }

    [Fact]
    public async Task Help_search_filters_links_by_title_or_readable_text_without_changing_the_open_page()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var guide = new Guide();
            using var help = new DocumentationWindowController(guide, f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance);
            help.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Help, view));
            f.Native.Main.ShowDocumentation();
            var view = (DocumentationView)window.PresentedHostedView!;
            var search = view.FindControl<TextBox>("DocumentationFilter")!;
            var clear = view.FindControl<Button>("ClearDocumentationSearch")!;
            var empty = view.FindControl<TextBlock>("NoMatchingPages")!;
            var links = view.FindControl<ListBox>("NavigationPanel")!;
            IEnumerable<string> Titles() => links.Items.Cast<UserDocumentationPage>().Select(page => page.Title);
            var document = view.FindControl<StackPanel>("DocumentPanel")!;
            var original = document.Children[0];

            void Filter(string text, params string[] titles)
            {
                search.Text = text;
                Dispatcher.UIThread.RunJobs();
                Titles().Should().Equal(titles);
                empty.IsVisible.Should().Be(titles.Length == 0);
            }

            search.Focus().Should().BeTrue();
            window.KeyTextInput("  sTaRT ");
            Dispatcher.UIThread.RunJobs();
            Titles().Should().Equal("Start");
            Filter("  VoIcE   \t controls  ", "Audio");
            document.Children[0].Should().BeSameAs(original);
            window.UpdateLayout();
            links.ContainerFromIndex(0)!.Focus().Should().BeTrue();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var selected = document.Children[0];
            selected.Should().NotBeSameAs(original);
            Filter("hidden-target");
            empty.Text.Should().Contain("clear the search");
            Filter("**");
            clear.IsEnabled.Should().BeTrue();
            clear.Focus().Should().BeTrue();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Dispatcher.UIThread.RunJobs();
            clear.IsEnabled.Should().BeFalse();
            search.IsFocused.Should().BeTrue();
            search.Text.Should().BeEmpty();
            empty.IsVisible.Should().BeFalse();
            Titles().Should().Equal("Start", "Audio");
            links.SelectedIndex.Should().Be(1);
            document.Children[0].Should().BeSameAs(selected);
            guide.PageReads.Should().Be(1);
        });
    }

    [Fact]
    public Task Help_search_click_finds_the_best_section_and_preserves_explicit_link_destinations() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var guide = new SearchGuide();
            var window = new DocumentationWindow(guide, f.Native.Main);
            try
            {
                window.Show();
                var search = window.FindControl<TextBox>("DocumentationFilter")!;
                var navigation = window.FindControl<ListBox>("NavigationPanel")!;
                var reader = window.FindControl<ScrollViewer>("DocumentScrollViewer")!;
                var panel = window.FindControl<StackPanel>("DocumentPanel")!;
                var start = panel.Children[0];
                const string query = "  MiC   voice voice  ";
                search.Text = query;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                navigation.ItemCount.Should().Be(1);
                panel.Children[0].Should().BeSameAs(start);
                reader.Offset.Y.Should().Be(0);

                void ClickResult()
                {
                    var row = navigation.ContainerFromIndex(0)!;
                    var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                ClickResult();
                var heading = panel.Children.OfType<TextBlock>().Last(block => block.Text is "Controls");
                heading.IsFocused.Should().BeTrue();
                reader.Offset.Y.Should().BePositive();
                heading.TranslatePoint(default, reader)!.Value.Y.Should().BeInRange(0, 24);
                search.Text.Should().Be(query);
                var link = panel.GetVisualDescendants().OfType<HyperlinkButton>().Single();
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                panel.Children.OfType<TextBlock>().Single(block => block.Text is "Introduction").IsFocused.Should().BeTrue();
                search.Text.Should().Be(query);
                ClickResult();
                panel.Children.OfType<TextBlock>().Last(block => block.Text is "Controls").IsFocused.Should().BeTrue();
                search.Text = "Handbook";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                reader.Offset.Y.Should().BePositive();
                ClickResult();
                reader.Offset.Y.Should().Be(0);
                guide.PageReads.Should().Be(1);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Help_search_keyboard_opens_a_matching_heading_on_the_current_page_and_clear_keeps_position() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var window = new DocumentationWindow(new SearchGuide(), f.Native.Main);
            try
            {
                window.Show();
                var search = window.FindControl<TextBox>("DocumentationFilter")!;
                var navigation = window.FindControl<ListBox>("NavigationPanel")!;
                var reader = window.FindControl<ScrollViewer>("DocumentScrollViewer")!;
                var panel = window.FindControl<StackPanel>("DocumentPanel")!;
                search.Text = "Start shortcuts";
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var heading = panel.Children.OfType<TextBlock>().Single(block => block.Text is "Shortcuts");
                reader.Offset.Y.Should().Be(0);
                navigation.ContainerFromIndex(0)!.Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                heading.IsFocused.Should().BeTrue();
                var position = reader.Offset.Y;
                position.Should().BePositive();
                window.FindControl<Button>("ClearDocumentationSearch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                search.IsFocused.Should().BeTrue();
                navigation.ItemCount.Should().Be(2);
                reader.Offset.Y.Should().Be(position);
            }
            finally { window.Close(); }
        });

    [Fact]
    public async Task Closing_help_owner_cleans_up_without_recreating_a_shell()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            using var help = new DocumentationWindowController(new Guide(), f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance);
            var resolutions = 0;
            help.BindWorkbench(() => { resolutions++; return window; },
                view => window.ShowHostedView(WorkbenchActivity.Help, view));
            f.Native.Main.ShowDocumentation();
            var view = (DocumentationView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            window.Close();
            view.FindControl<StackPanel>("DocumentPanel")!.Children.Should().BeEmpty();
            resolutions.Should().Be(1);
            window.IsVisible.Should().BeFalse();
        });
    }

    [Fact]
    public Task Help_links_scroll_focus_select_and_ignore_detached_or_external_targets() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var pages = new LinkedGuide();
            var window = new DocumentationWindow(pages, f.Native.Main);
            try
            {
                window.Show();
                var navigation = window.FindControl<ListBox>("NavigationPanel")!;
                var panel = window.FindControl<StackPanel>("DocumentPanel")!;
                var reader = window.FindControl<ScrollViewer>("DocumentScrollViewer")!;
                HyperlinkButton Link(string name) => panel.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Single(button => string.Equals(AutomationProperties.GetName(button), name, StringComparison.Ordinal));
                navigation.SelectedIndex.Should().Be(0);
                panel.GetVisualDescendants().OfType<HyperlinkButton>().Should().HaveCount(4);
                panel.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(block =>
                    block.Text != null && block.Text.Contains("destination:", StringComparison.Ordinal));
                var stale = Link("Next");
                var jump = Link("Jump");
                var point = jump.TranslatePoint(new Point(jump.Bounds.Width / 2, jump.Bounds.Height / 2), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                window.UpdateLayout();
                reader.Offset.Y.Should().BePositive();
                panel.Children.OfType<TextBlock>().Single(block => block.Text is "Local topic").IsFocused.Should().BeTrue();
                stale.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                navigation.SelectedIndex.Should().Be(0);
                Link("Next").Focus().Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.UpdateLayout();
                navigation.SelectedIndex.Should().Be(1);
                reader.Offset.Y.Should().BePositive();
                panel.Children.OfType<TextBlock>().Single(block => block.Text is "Other topic").IsFocused.Should().BeTrue();
                Link("Start").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                navigation.SelectedIndex.Should().Be(0);
                reader.Offset.Y.Should().Be(0);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Help_links_share_the_paragraph_baseline_wrap_and_keep_one_target_per_label() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            using var typography = HeadlessTestApp.Typography.Bind(f.Native.Main);
            const string label = "choose a microphone or speaker and change how you hear Kora during calls and while working with other applications";
            const string body = "First, " + label + ", then read more.";
            var guide = new Guide("# Start\n\n- First, [" + label + "](audio.md), then [read more](#start).");
            var window = new DocumentationWindow(guide, f.Native.Main) { Width = 860, RequestedThemeVariant = ThemeVariant.Dark };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            try
            {
                window.Show();
                var panel = window.FindControl<StackPanel>("DocumentPanel")!;
                var item = panel.Children.Last();
                var text = item.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
                var marker = item.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text is "\u2022");
                var buttons = item.GetVisualDescendants().OfType<HyperlinkButton>().ToArray();
                buttons.Select(AutomationProperties.GetName).Should().Equal(label, "read more");
                var link = text.Inlines!.OfType<Run>().Single(run => run.Text is label);
                var first = body.IndexOf(label, StringComparison.Ordinal);
                Point Centre(Rect range) => text.TranslatePoint(range.Center, window)!.Value;

                for (var percent = 100; percent <= 200; percent += 100)
                {
                    f.Native.Main.ReaderTextScalePercent = percent;
                    await f.Native.Main.AppearanceUpdate;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    using var frame = window.CaptureRenderedFrame();
                    frame.Should().NotBeNull();
                    text.Inlines!.Text.Should().Be(body);
                    text.FontSize.Should().Be(14 * percent / 100d);
                    link.FontSize.Should().Be(text.FontSize);
                    link.FontFamily.Should().Be(text.FontFamily);
                    link.FontWeight.Should().Be(text.FontWeight);
                    text.TextLayout.TextLines.Should().OnlyContain(line => Math.Abs(line.Height - text.LineHeight) < 0.01);
                    var baseline = text.TextLayout.TextLines[0].Baseline;
                    marker.TranslatePoint(new Point(0, marker.TextLayout.TextLines[0].Baseline), text)!.Value.Y
                        .Should().BeApproximately(baseline, 0.5);
                    marker.Bounds.Right.Should().BeLessThan(text.Bounds.Left);
                    var ranges = text.TextLayout.HitTestTextRange(first, label.Length).ToArray();
                    ranges.Should().HaveCountGreaterThan(1);
                    ranges[0].Left.Should().BePositive();
                    ranges[1].Left.Should().BeApproximately(0, 0.1);
                    window.TryGetResource("KoraAccentBrush", window.ActualThemeVariant, out var accent).Should().BeTrue();
                    link.Foreground.Should().BeSameAs(accent);
                    window.MouseMove(Centre(ranges[^1]));
                    buttons[0].IsPointerOver.Should().BeTrue();
                    link.TextDecorations!.Single().StrokeThicknessUnit.Should().Be(TextDecorationUnit.FontRenderingEmSize);
                    var comma = Centre(text.TextLayout.HitTestTextRange(first + label.Length, 1).Single());
                    window.MouseMove(comma);
                    buttons.Should().OnlyContain(button => !button.IsPointerOver);
                    link.TextDecorations.Should().BeSameAs(TextDecorations.Underline);
                    window.MouseDown(comma, MouseButton.Left);
                    window.MouseUp(comma, MouseButton.Left);
                    panel.Children.Last().Should().BeSameAs(item);
                    window.RequestedThemeVariant = ThemeVariant.Light;
                }
                buttons[0].Focus(NavigationMethod.Tab).Should().BeTrue();
                using (var frame = window.CaptureRenderedFrame())
                using (var stream = new MemoryStream())
                {
                    frame!.Save(stream, PngBitmapEncoderOptions.Default);
                    stream.Position = 0;
                    using var pixels = SKBitmap.Decode(stream);
                    var accent = link.Foreground.Should().BeAssignableTo<ISolidColorBrush>().Which.Color;
                    var range = text.TextLayout.HitTestTextRange(first, label.Length).First();
                    var top = text.TranslatePoint(new Point(range.Center.X, range.Top), window)!.Value;
                    pixels.GetPixel((int)(top.X * window.RenderScaling), (int)(top.Y * window.RenderScaling))
                        .Should().Be(new SKColor(accent.R, accent.G, accent.B, accent.A),
                            "the keyboard outline should follow the link, not the whole paragraph");
                }
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
                window.FindControl<ListBox>("NavigationPanel")!.SelectedIndex.Should().Be(1);
                f.Admission.Calls.Should().Be(0);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Help_reader_reflows_with_window_width_and_keyboard_navigation_wraps_long_titles() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            var pages = new LinkedGuide();
            var window = new DocumentationWindow(pages, f.Native.Main) { Width = 900 };
            try
            {
                window.Show();
                var navigation = window.FindControl<ListBox>("NavigationPanel")!;
                var row = (ListBoxItem)navigation.ContainerFromIndex(1)!;
                var title = row.GetVisualDescendants().OfType<TextBlock>().Single(block =>
                    string.Equals(block.Text, pages.GetPages()[1].Title, StringComparison.Ordinal));
                title.Bounds.Height.Should().BeGreaterThan(title.FontSize * 2);
                title.Bounds.Width.Should().BeLessThan(navigation.Bounds.Width);
                navigation.ContainerFromIndex(0)!.Focus();
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.UpdateLayout();
                navigation.SelectedIndex.Should().Be(1);
                var panel = window.FindControl<StackPanel>("DocumentPanel")!;
                var paragraph = panel.Children.OfType<TextBlock>().First(block => block.Text!.StartsWith("Read ", StringComparison.Ordinal));
                var narrowHeight = paragraph.Bounds.Height;
                window.Width = 1560;
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                paragraph.Bounds.Width.Should().BeGreaterThan(1100);
                paragraph.Bounds.Height.Should().BeLessThan(narrowHeight);
                paragraph.Text.Should().Contain("Read this").And.Contain("line" + Environment.NewLine + "break");
                var item = panel.GetVisualDescendants().OfType<SelectableTextBlock>()
                    .Single(block => block.Inlines?.Text is "First item");
                item.Bounds.X.Should().BePositive("wrapped list text must start after the marker gutter");
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task Help_setting_link_requires_an_active_id_and_opens_only_that_row_without_changing_it() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            var window = f.Window!;
            var theme = f.Native.Main.ThemeMode;
            using var settings = new SettingsWindowController(f.Native.Main, NullLogger<SettingsWindowController>.Instance);
            settings.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Settings, view));
            using var help = new DocumentationWindowController(new LinkedGuide(), f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance, settings: settings);
            help.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Help, view));
            f.Native.Main.ShowDocumentation();
            HeadlessSession.SetActivation(window, true);
            window.UpdateLayout();
            var view = (DocumentationView)window.PresentedHostedView!;
            async Task ClickAsync(string label)
            {
                view.GetVisualDescendants().OfType<HyperlinkButton>()
                    .Single(button => string.Equals(AutomationProperties.GetName(button), "Open setting: " + label, StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.SettingNavigation;
            }
            var search = view.FindControl<TextBox>("DocumentationFilter")!;
            search.Text = "Theme";
            Dispatcher.UIThread.RunJobs();
            await ClickAsync("Not a row");
            window.ActiveActivity.Should().Be(WorkbenchActivity.Help);
            search.Text.Should().Be("Theme");
            var status = view.FindControl<TextBlock>("GuideStatus")!;
            status.IsEffectivelyVisible.Should().BeTrue();
            status.Text.Should().Contain("Settings didn't open");
            await ClickAsync("Theme");
            window.ActiveActivity.Should().Be(WorkbenchActivity.Settings, f.Native.Main.Transcript);
            var browser = ((SettingsView)window.PresentedHostedView!).FindControl<SettingsBrowser>("SettingsTabs")!;
            browser.Filter.Should().Be("settings.appearance.theme-and-reading.theme");
            browser.MatchCount.Should().Be(1);
            browser.IsSettingVisible(browser.Filter).Should().BeTrue();
            f.Native.Main.ThemeMode.Should().Be(theme);
            f.Admission.Calls.Should().Be(0);
        });

    private sealed class SearchGuide : IUserDocumentationProvider
    {
        private static readonly string Padding = string.Concat(Enumerable.Repeat("More text.\n\n", 32));
        private readonly UserDocumentationPage[] pages =
        [
            new("start", "Start", "# Start\n\nSee shortcuts below.\n\n" + Padding + "## Shortcuts\n\n" + Padding),
            new("handbook", "Handbook", "# Handbook\n\n## Introduction\n\nVoice [options](mic.md).\n\n"
                + Padding + "## Controls\n\nVoice only.\n\n" + Padding
                + "## Controls\n\nChoose a **mic**.\n\nAdjust `voice` volume.\n\n[Return](#introduction)\n\n" + Padding),
        ];

        public int PageReads { get; private set; }
        public IReadOnlyList<UserDocumentationPage> GetPages()
        {
            PageReads++;
            return pages;
        }

        public UserDocumentationPage GetStartPage() => pages[0];
    }

    private sealed class LinkedGuide : IUserDocumentationProvider
    {
        private static readonly string Padding = string.Concat(Enumerable.Repeat("More text.\n\n", 32));
        private readonly UserDocumentationPage[] pages =
        [
            new("start", "Start", "# Start\n\n[Jump](#local-topic) [Not a row](setting:settings.appearance) "
                + "[Theme](setting:settings.appearance.theme-and-reading.theme) [External](https://example.invalid) "
                + "[File](../other.md) `[literal](other.md)`\n\n" + Padding + "## Local topic\n\n- [**Next**](other.md#other-topic)"),
            new("other", "A long page title with enough words to wrap onto several lines without clipping",
                "# Other\n\nRead\nthis " + string.Concat(Enumerable.Repeat("paragraph ", 65)) + "line  \nbreak\n\n"
                + "- First item\n\n" + Padding + "## Other topic\n\n[Start](start.md)"),
        ];

        public IReadOnlyList<UserDocumentationPage> GetPages() => pages;
        public UserDocumentationPage GetStartPage() => pages[0];
    }

    private sealed class Guide(string markdown = "# Trusted help\nOnly embedded guidance.") : IUserDocumentationProvider
    {
        private readonly UserDocumentationPage page = new("start", "Start", markdown);
        public int PageReads { get; private set; }
        public IReadOnlyList<UserDocumentationPage> GetPages()
        {
            PageReads++;
            return [page, new("audio", "Audio", "# Microphones\nUse **voice** [controls](hidden-target.md).")];
        }

        public UserDocumentationPage GetStartPage() => page;
    }
}
