using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Configuration;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class AssistantNameDisplayTests
{
    [Theory]
    [InlineData("Sessions", "Nova - Sessions")]
    [InlineData("Nova", "Nova")]
    [InlineData("nova settings - 1.0", "nova settings - 1.0")]
    [InlineData("Novak notes", "Nova - Novak notes")]
    [InlineData("  ", "Nova")]
    [InlineData(null, "Nova")]
    public void TitleComposerAddsAssistantNameOnlyWhenTheTitleDoesNotAlreadyStartWithIt(string? source, string expected) =>
        AssistantWindowTitles.Compose(source, "Nova").Should().Be(expected);

    [Fact]
    public Task WindowTitlesFollowRenameKeepBoundSourcesAndStopAfterDispose() =>
        HeadlessSession.RunAsync(() =>
        {
            var display = new AssistantNameDisplay();
            var literal = new Window { Title = "Sessions" };
            var bound = new Window();
            bound.Bind(Window.TitleProperty, new Binding(nameof(AssistantNameDisplay.Name)) { Source = display });
            var titles = AssistantWindowTitles.Install(() => [literal, bound], display);
            try
            {
                literal.Title.Should().Be("Kora - Sessions");
                bound.Title.Should().Be("Kora");
                literal.Title = "Settings";
                literal.Title.Should().Be("Kora - Settings");

                display.Update("Nova");

                literal.Title.Should().Be("Nova - Settings", "the retained source is recomposed with the new name");
                bound.Title.Should().Be("Nova", "the original binding still drives a title that is already the name");
            }
            finally { titles.Dispose(); }
            literal.Title = "Plain";
            literal.Title.Should().Be("Plain");
        });

    [Fact]
    public Task BoundTitleFollowsRenameWhenTheNameDisplayUpdatesBeforeTheBinding() =>
        HeadlessSession.RunAsync(() =>
        {
            // The desktop host updates the display from the view model's change notification, and it subscribes
            // before any window binds its title to the same view model, so the titles are recomposed first.
            var display = new AssistantNameDisplay();
            var source = new NameSource();
            source.PropertyChanged += (_, _) => display.Update(source.AssistantName);
            var window = new Window { DataContext = source };
            window.Bind(Window.TitleProperty, new Binding(nameof(NameSource.AssistantName)));
            var titles = AssistantWindowTitles.Install(() => [window], display);
            try
            {
                window.Title.Should().Be("Kora");

                source.AssistantName = "Nova";

                window.Title.Should().Be("Nova");
                source.AssistantName = "Sam";
                window.Title.Should().Be("Sam");
            }
            finally { titles.Dispose(); }
        });

    private sealed class NameSource : System.ComponentModel.INotifyPropertyChanged
    {
        private string assistantName = AssistantNameRules.DefaultName;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public string AssistantName
        {
            get => assistantName;
            set
            {
                assistantName = value;
                PropertyChanged?.Invoke(this, new(nameof(AssistantName)));
            }
        }
    }

    [Fact]
    public Task XamlAssistantReferencesFollowTheConfiguredName() =>
        HeadlessSession.RunAsync(() =>
        {
            var window = new Window { Content = new CaptionDisplaySelector() };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                Text(window, "restarts").Should().Be("Caption screen — until Kora restarts");

                AssistantNameDisplay.Current.Update("Nova");
                Dispatcher.UIThread.RunJobs();

                Text(window, "restarts").Should().Be("Caption screen — until Nova restarts");
            }
            finally
            {
                AssistantNameDisplay.Current.Update(AssistantNameRules.DefaultName);
                window.Close();
            }
        });

    private static string Text(Window window, string fragment) =>
        window.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => block.Text?.Contains(fragment, StringComparison.Ordinal) == true).Text!;
}
