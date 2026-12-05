using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;
using Kora.ScriptFileAccess;

namespace Kora.Windows.IntegrationTests.ScriptFileAccess;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class FileAccessCardWindowTests
{
    private static readonly Guid Volume = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static FileAccessLocation At(string path) => new(Volume, FileAccessPath.Parse(path));

    private static FileAccessCardViewModel Card(Clock clock) => new(new(new(new("user.scripts", "photo-tidy", new string('a', 64)),
        At(@"C:\Data\photos\a.jpg"), FileAccessTargetKind.File, FileAccessKind.Read),
        new([At(@"C:\Kora")], [At(@"C:\Users\me")], [At(@"C:\Windows")]), true), new NoBroker(), new NoPicker(), clock);

    private static Button Answer(Window window, string label) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, label));

    [Fact]
    public async Task AnswersStayUnarmedUntilPresentedForTheDelayAndApplyTheChosenScope()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var clock = new Clock();
            var card = Card(clock);
            var window = new FileAccessCardWindow(card);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            Dispatcher.UIThread.RunJobs();
            string[] labels = ["Allow once", "Allow this session", "Always allow", "Never allow", "Deny"];
            labels.Select(label => Answer(window, label).IsEnabled).Should().AllBeEquivalentTo(false);
            Answer(window, "Allow once").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            card.IsCompleted.Should().BeFalse();

            clock.Now += FileAccessCardViewModel.ArmingDelay;
            card.Choice = FileAccessScopeChoice.ParentFolder;
            Dispatcher.UIThread.RunJobs();
            labels.Select(label => Answer(window, label).IsEnabled).Should().AllBeEquivalentTo(true);
            window.GetVisualDescendants().OfType<RadioButton>().Single(radio => radio.IsChecked == true)
                .Content.Should().Be(@"Parent folder: C:\Data\photos");
            Answer(window, "Always allow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var answer = await card.Completion;
            answer!.Answer.Should().Be(new FileAccessAnswer(FileAccessDecision.AllowAlways, FileAccessScopeChoice.ParentFolder));
            answer.Channel.Should().Be(RequestOrigin.LocalUi);
            window.IsVisible.Should().BeFalse();
        });
    }

    [Fact]
    public async Task ClosingTheCardOrThePromptWithoutAnAnswerAnswersNothing()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var direct = Card(new());
            var window = new FileAccessCardWindow(direct);
            window.Show();
            window.Close();
            (await direct.Completion).Should().BeNull();

            var prompt = new NativeFileAccessPrompt();
            var card = Card(new());
            var presentation = prompt.PresentAsync(card, CancellationToken.None);
            Dispatcher.UIThread.RunJobs();
            prompt.CurrentWindow.Should().NotBeNull();
            card.Cancel();
            Dispatcher.UIThread.RunJobs();
            await presentation;
            prompt.CurrentWindow.Should().BeNull();
            (await card.Completion).Should().BeNull();
        });
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class NoPicker : IFileAccessFolderPicker
    {
        public Task<string?> PickFolderAsync(FileAccessLocation start, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class NoBroker : IFileAccessBroker
    {
        public ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken) => ValueTask.FromResult(FileAccessResolution.Failed(FileAccessResolutionStatus.Unsupported));
        public ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken) =>
            ValueTask.FromResult<FileAccessLocation?>(null);
        public ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
            CancellationToken cancellationToken) => throw new IOException("Synthetic broker has no files.");
        public FileAccessLocations ReadLocations() => throw new InvalidDataException("Synthetic broker has no locations.");
    }
}
