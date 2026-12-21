using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using AwesomeAssertions;

using Kora.Application.Documentation;

using Microsoft.Extensions.Logging.Abstractions;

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
            using var help = new DocumentationWindowController(new Guide(), f.Native.Main,
                NullLogger<DocumentationWindowController>.Instance);
            help.BindWorkbench(() => window, view => window.ShowHostedView(WorkbenchActivity.Help, view));
            var opens = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<DocumentationWindow>((_, _) => opens++);
            window.FindControl<Button>("HelpActivity")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.ActiveActivity.Should().Be(WorkbenchActivity.Help);
            var view = (DocumentationView)window.FindControl<ContentControl>("HostedViewContent")!.Content!;
            view.FindControl<StackPanel>("DocumentPanel")!.Children.Should().NotBeEmpty();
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
            var links = view.FindControl<StackPanel>("NavigationPanel")!.Children.OfType<Button>().ToArray();
            var document = view.FindControl<StackPanel>("DocumentPanel")!;
            var original = document.Children[0];

            void Filter(string text, params string[] titles)
            {
                search.Text = text;
                Dispatcher.UIThread.RunJobs();
                links.Where(link => link.IsVisible).Select(link => link.Content).Should().Equal(titles);
                empty.IsVisible.Should().Be(titles.Length == 0);
            }

            search.Focus().Should().BeTrue();
            window.KeyTextInput("  sTaRT ");
            Dispatcher.UIThread.RunJobs();
            links.Single(link => link.IsVisible).Content.Should().Be("Start");
            Filter("  VoIcE   \t controls  ", "Audio");
            document.Children[0].Should().BeSameAs(original);
            links.Single(link => link.IsVisible).Focus().Should().BeTrue();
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
            links.Where(link => link.IsVisible).Select(link => link.Content).Should().Equal("Start", "Audio");
            document.Children[0].Should().BeSameAs(selected);
            guide.PageReads.Should().Be(1);
        });
    }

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

    private sealed class Guide : IUserDocumentationProvider
    {
        private readonly UserDocumentationPage page = new("start", "Start", "# Trusted help\nOnly embedded guidance.");
        public int PageReads { get; private set; }
        public IReadOnlyList<UserDocumentationPage> GetPages()
        {
            PageReads++;
            return [page, new("audio", "Audio", "# Microphones\nUse **voice** [controls](hidden-target.md).")];
        }

        public UserDocumentationPage GetStartPage() => page;
    }
}
