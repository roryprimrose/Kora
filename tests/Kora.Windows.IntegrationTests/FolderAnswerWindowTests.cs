using System.Collections.Immutable;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Context;
using Kora.Core.Context.FolderAnswers;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.NativeUxFixture;
using Kora.Tools.Files;
using Kora.Tools.Files.FolderAnswers;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class FolderAnswerWindowTests
{
    [Theory]
    [InlineData("confirm")]
    [InlineData("question")]
    [InlineData("selection")]
    [InlineData("cancel")]
    public Task VoiceFolderQuestionAndNumberedChoiceUseRealControllerWithoutImplicitEvidence(string change) =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(OwnedStorageFixture.ScratchParent(), syntheticVoice: true)
            { SpeechOverride = speech };
            await native.InitializeAsync();
            native.Main.BindClipboardOwnershipGate(static () => true);
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            var model = new FolderVoiceModel();
            using var preview = new LocalFilePreview(new FolderVoiceInspector(), native.Audit, TimeProvider.System,
                NullLogger<LocalFilePreview>.Instance);
            native.Main.BindFilePreview(preview, new FolderVoicePicker(), folders: new FolderVoicePicker());
            native.Main.BindFolderAnswer(new(preview, new LocalFileLexicalRetrieval(), new FolderVoicePolicy(), model,
                native.Audit, TimeProvider.System, NullLogger<LocalFolderAnswer>.Instance));
            var owner = new ResponseWindow(native.Main);
            owner.Show();
            using var controller = new LocalFilePreviewWindowController(native.Main, owner);
            MainViewModel.LocalFolderAnswerVoiceEventArgs? captured = null;
            native.Main.FolderAnswerVoiceRequested += (_, request) => captured = request;
            try
            {
                await native.Main.PreviewFolderAsync();
                await native.Main.ConfirmFilePreviewAsync(native.Main.FolderReview!.ReviewId);
                await SendFolderVoice(native, "answer folder question  ALPHA?  ", "Folder excerpts ready:");
                var window = controller.View!.Owner;
                Question(window).Text.Should().Be(" ALPHA?  ");
                Candidates(window).SelectedItems!.Count.Should().Be(0);
                Confirm(window).IsEnabled.Should().BeFalse();
                model.Calls.Should().Be(0);
                await SendFolderVoice(native, "choose folder excerpts 2", "Readback complete");
                Candidates(window).SelectedItems!.Count.Should().Be(1);
                Rows(window).ItemsSource!.Cast<LocalFileCitation>().Should().ContainSingle();
                captured!.IsCurrent.Should().BeTrue();
                speech.Text.Should().Contain("Team").And.Contain("2 files").And.Contain("1 chosen excerpts")
                    .And.Contain("1 omitted").And.Contain(LocalContextSessionTarget.FreshSessionDisclosure)
                    .And.NotContain("ALPHA").And.NotContain(FolderVoiceInspector.Text).And.NotContain(@"C:\");
                if (change is "question") { Question(window).Text = "changed"; }
                if (change is "selection") { Candidates(window).SelectedItems!.Clear(); }
                if (change is "cancel")
                {
                    await SendFolderVoice(native, "cancel folder answer", "Folder answer cancelled");
                    Rows(window).ItemsSource.Should().BeNull();
                }
                else
                {
                    await SendFolderVoice(native, "confirm folder answer",
                        change is "confirm" ? "Local folder answer:" : "Folder answer not confirmed");
                }
                model.Calls.Should().Be(change is "confirm" ? 1 : 0);
                if (change is "confirm")
                {
                    model.Target!.Request.Origin.Should().Be(RequestOrigin.ActivatedVoice);
                    Status(window).Text.Should().Contain("No answer is confirmed. Check source permission, the question and the local runtime before a fresh review; do not repeat automatically.");
                    Confirm(window).IsEnabled.Should().BeFalse();
                }
            }
            finally { owner.Close(); }
        });

    private static async Task SendFolderVoice(NativeUxFixtureSession native, string phrase, string outcome)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(native.Main.Transcript)
                && native.Main.Transcript.StartsWith(outcome, StringComparison.Ordinal)) { completed.TrySetResult(); }
        }
        native.Main.PropertyChanged += Changed;
        try
        {
            await ExternalBrowserTests.SendBrowserVoice(native, "Kora, " + phrase);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }
        finally { native.Main.PropertyChanged -= Changed; }
    }

    private sealed class FolderVoicePicker : IUserFolderPicker, IUserFilePicker
    {
        public Task<string?> SelectFolderAsync(CancellationToken token) => Task.FromResult<string?>(@"C:\Team");
        public Task<string?> SelectAsync(CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class FolderVoiceInspector : ILocalFileInspector
    {
        internal const string Text = "alpha exact private marker";
        public Task<ILocalFileSelection> InspectAsync(string path, CancellationToken token) => throw new NotSupportedException();
        public Task<ILocalFolderSelection> InspectFolderAsync(string path, CancellationToken token) =>
            Task.FromResult<ILocalFolderSelection>(new Selection());
        private sealed class Selection : ILocalFolderSelection
        {
            public LocalFolderMetadata Metadata { get; } = new(@"C:\Team", "directory",
                Enumerable.Range(0, 2).Select(index => new LocalFileMetadata($@"C:\Team\{index}.md", $"identity-{index}",
                    Encoding.UTF8.GetByteCount(Text), DateTimeOffset.UnixEpoch)));
            public Task ValidateAsync(CancellationToken token) => Task.CompletedTask;
            public Task<byte[]> ReadAsync(LocalFileMetadata file, CancellationToken token) => Task.FromResult(Encoding.UTF8.GetBytes(Text));
            public void Dispose() { }
        }
    }

    private sealed class FolderVoicePolicy : ILocalFileModelUsePolicy
    {
        public Task<LocalFileModelUseDecision> AdmitAsync(LocalFileRevision source, string question,
            LocalFileSearchResult search, CancellationToken token) => Task.FromResult(LocalFileModelUseDecision.Allowed);
    }

    private sealed class FolderVoiceModel : IModelContextRunner
    {
        internal int Calls { get; private set; }
        internal LocalContextSessionTarget? Target { get; private set; }
        public Task<ModelContextAdmission> AdmitAsync(LocalContextSessionTarget target, Func<bool> current,
            CancellationToken token, Func<CancellationToken, Task>? validateSource = null)
        {
            Calls++;
            Target = target;
            current().Should().BeTrue();
            return Task.FromResult(new ModelContextAdmission(new LocalContextTurnReceipt(target.Request,
                ModelTurnOutcome.Unavailable, LocalContextTurnReason.Completed)));
        }
    }

    [Fact]
    public async Task CompleteExcerptReviewPrecedesSeparateConfirmationAndExactCrossFileNavigation()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var source = Source();
            var prepares = 0;
            var answers = 0;
            FolderAnswerReview? actual = null;
            var window = new LocalFilePreviewWindow(message => throw new InvalidOperationException(message));
            window.ShowFolderRevision(source, (_, _, _) => throw new NotSupportedException(), () => true,
                () => Task.CompletedTask, (question, current, token) =>
                {
                    prepares++;
                    question.Should().Be("alpha?");
                    current().Should().BeTrue();
                    actual = Review(source, question);
                    return Task.FromResult(new FolderAnswerPreparation(LocalFileAnswerOutcome.Succeeded, actual));
                }, (review, current, token) =>
                {
                    answers++;
                    review.Source.Should().BeSameAs(actual!.Source);
                    review.Target.Should().BeSameAs(actual.Target);
                    review.IsUserSelected.Should().BeTrue();
                    actual = review;
                    current().Should().BeTrue();
                    return Task.FromResult(new LocalFileAnswerResult(LocalFileAnswerOutcome.Succeeded,
                        [new("A genuine cited model claim", review.Search.Citations.ToImmutableArray())], review.Search.MatchingChunks));
                });
            window.Show();
            try
            {
                Question(window).Text = "alpha?";
                prepares.Should().Be(0);
                answers.Should().Be(0);
                Confirm(window).IsEnabled.Should().BeFalse();
                await Press(window, "Review folder excerpts for this question");
                prepares.Should().Be(1);
                answers.Should().Be(0);
                Candidates(window).SelectedItems!.Count.Should().Be(0);
                Confirm(window).IsEnabled.Should().BeFalse();
                Candidates(window).SelectedItems!.Add(actual!.Search.Citations[0]);
                Candidates(window).SelectedItems!.Add(actual.Search.Citations[1]);
                await Press(window, "Review only chosen folder excerpts");
                Status(window).Text.Should().Contain("Review needed.").And.Contain("Only your chosen excerpts will be used: 2 excerpts")
                    .And.Contain(actual!.ExcerptUtf8Bytes.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .And.Contain("retrieval omitted other matches: True");
                Rows(window).ItemsSource.Should().NotBeNull();
                Confirm(window).IsEnabled.Should().BeTrue();
                await Press(window, Confirm(window).Content!.ToString()!);
                answers.Should().Be(1);
                Confirm(window).IsEnabled.Should().BeFalse();
                Status(window).Text.Should().Contain("A genuine cited model claim");
                var citation = actual.Search.Citations[1];
                Rows(window).SelectedItem = citation;
                await Press(window, "Show exact folder answer citation");
                window.UpdateLayout();
                var span = window.GetVisualDescendants().OfType<NamedTextBlock>().Single(block =>
                    AutomationProperties.GetName(block)?.StartsWith("Exact cited original source span", StringComparison.Ordinal) == true);
                span.Text.Should().Be(citation.Excerpt);
                span.IsFocused.Should().BeTrue();
                var files = window.GetVisualDescendants().OfType<ComboBox>().Single(combo =>
                    AutomationProperties.GetName(combo)?.StartsWith("Inspect each exact", StringComparison.Ordinal) == true);
                files.SelectedItem.Should().BeSameAs(source.Files[1]);
                Question(window).Text = "changed";
                Status(window).Text.Should().BeNull();
                Rows(window).ItemsSource.Should().BeNull();
                span.Text.Should().BeNull();
                answers.Should().Be(1);
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Fact]
    public async Task DeliberateSubsetReviewShowsUnchangedQuestionScopeAndBudgetAndOnlyChosenOriginalSpanNavigates()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var source = Source();
            FolderAnswerReview? retrieved = null;
            var answers = 0;
            var window = new LocalFilePreviewWindow(message => throw new InvalidOperationException(message));
            window.ShowFolderRevision(source, (_, _, _) => throw new NotSupportedException(), () => true,
                () => Task.CompletedTask, (question, _, _) =>
                {
                    retrieved = Review(source, question);
                    return Task.FromResult(new FolderAnswerPreparation(LocalFileAnswerOutcome.Succeeded, retrieved));
                }, (review, _, _) =>
                {
                    answers++;
                    review.Question.Should().Be("alpha?");
                    review.Search.Citations.Should().Equal(retrieved!.Search.Citations[1]);
                    review.ExpiresAt.Should().Be(retrieved.ExpiresAt);
                    return Task.FromResult(new LocalFileAnswerResult(LocalFileAnswerOutcome.Succeeded,
                        [new("Only the chosen source supports this claim", review.Search.Citations.ToImmutableArray())], review.Search.MatchingChunks));
                });
            window.Show();
            try
            {
                Question(window).Text = "alpha?";
                await Press(window, "Review folder excerpts for this question");
                Confirm(window).IsEnabled.Should().BeFalse();
                Candidates(window).SelectedItems!.Count.Should().Be(0);
                Candidates(window).SelectedItems!.Add(retrieved!.Search.Citations[0]);
                await Press(window, "Review only chosen folder excerpts");
                Candidates(window).SelectedItems!.Clear();
                Confirm(window).IsEnabled.Should().BeFalse();
                Rows(window).ItemsSource.Should().BeNull();
                answers.Should().Be(0);
                Candidates(window).SelectedItems!.Add(retrieved.Search.Citations[1]);
                await Press(window, "Review only chosen folder excerpts");
                Status(window).Text.Should().Contain("Original question (unchanged):\nalpha?")
                    .And.Contain("Only your chosen excerpts will be used: 1 excerpts").And.Contain("You omitted 1")
                    .And.Contain("32768").And.Contain("16384").And.Contain("Choosing excerpts does not extend the deadline")
                    .And.Contain("Choosing excerpts is not risk approval").And.Contain("whole folder");
                Rows(window).ItemsSource!.Cast<LocalFileCitation>().Should().Equal(retrieved.Search.Citations[1]);
                answers.Should().Be(0);
                await Press(window, Confirm(window).Content!.ToString()!);
                answers.Should().Be(1);
                Rows(window).SelectedItem = retrieved.Search.Citations[1];
                await Press(window, "Show exact folder answer citation");
                var span = window.GetVisualDescendants().OfType<NamedTextBlock>().Single(block =>
                    AutomationProperties.GetName(block)?.StartsWith("Exact cited original source span", StringComparison.Ordinal) == true);
                span.Text.Should().Be(retrieved.Search.Citations[1].Excerpt);
                span.IsFocused.Should().BeTrue();
                Candidates(window).SelectedItems!.Clear();
                span.Text.Should().BeNull();
                Rows(window).ItemsSource.Should().BeNull();
                Status(window).Text.Should().BeNull();
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Theory]
    [InlineData("question", false)]
    [InlineData("cancel", false)]
    [InlineData("close", false)]
    [InlineData("source", false)]
    [InlineData("question", true)]
    [InlineData("cancel", true)]
    [InlineData("close", true)]
    [InlineData("source", true)]
    [InlineData("selection", true)]
    public async Task ChangesCancelActualWorkAndSuppressLateReviewOrClaims(string change, bool duringAnswer)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var source = Source();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var current = true;
            CancellationToken actualToken = default;
            var window = new LocalFilePreviewWindow(message => throw new InvalidOperationException(message));
            window.ShowFolderRevision(source, (_, _, _) => throw new NotSupportedException(), () => current,
                () => Task.CompletedTask, async (question, gate, token) =>
                {
                    if (!duringAnswer) { actualToken = token; await release.Task; }
                    return new(LocalFileAnswerOutcome.Succeeded, Review(source, question));
                }, async (_, gate, token) =>
                {
                    actualToken = token;
                    await release.Task;
                    return LocalFileAnswerResult.Empty(LocalFileAnswerOutcome.Succeeded);
                });
            window.Show();
            try
            {
                Question(window).Text = "alpha";
                Task work;
                if (duringAnswer)
                {
                    await Press(window, "Review folder excerpts for this question");
                    Candidates(window).SelectedItems!.Add(Candidates(window).Items[0]);
                    await Press(window, "Review only chosen folder excerpts");
                    work = Press(window, Confirm(window).Content!.ToString()!);
                }
                else { work = Press(window, "Review folder excerpts for this question"); }
                var status = Status(window);
                switch (change)
                {
                    case "question": Question(window).Text = "other"; break;
                    case "cancel":
                        window.GetVisualDescendants().OfType<Button>().Single(button => string.Equals(button.Content as string,
                            "Cancel folder answer and clear excerpts", StringComparison.Ordinal))
                            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        break;
                    case "close": window.ClearAndClose(); break;
                    case "selection": Candidates(window).SelectedItems!.Clear(); break;
                    default: current = false; break;
                }
                if (!string.Equals(change, "source", StringComparison.Ordinal)) { actualToken.IsCancellationRequested.Should().BeTrue(); }
                work.IsCompleted.Should().BeFalse();
                release.SetResult();
                await work;
                status.Text.Should().BeNull();
            }
            finally { window.ClearAndClose(); }
        });
    }

    private static TextBox Question(Window window) => window.GetVisualDescendants().OfType<TextBox>().Single(control =>
        string.Equals(AutomationProperties.GetName(control), "Question across the exact immutable folder snapshot", StringComparison.Ordinal));
    private static NamedTextBlock Status(Window window) => window.GetVisualDescendants().OfType<NamedTextBlock>().Single(control =>
        string.Equals(AutomationProperties.GetName(control), "Folder answer review and local model outcome", StringComparison.Ordinal));
    private static ListBox Rows(Window window) => window.GetVisualDescendants().OfType<ListBox>().Single(control =>
        string.Equals(AutomationProperties.GetName(control), "Complete selected folder excerpts and exact citations", StringComparison.Ordinal));
    private static ListBox Candidates(Window window) => window.GetVisualDescendants().OfType<ListBox>().Single(control =>
        string.Equals(AutomationProperties.GetName(control), "Choose whole retrieved folder excerpts for model context; none selected by default", StringComparison.Ordinal));
    private static Button Confirm(Window window) => window.GetVisualDescendants().OfType<Button>().Single(button =>
        string.Equals(button.Content as string, "Confirm: answer locally using only these reviewed folder excerpts", StringComparison.Ordinal));
    private static Task Press(Window window, string label) =>
        ((AsyncCommand)window.GetVisualDescendants().OfType<Button>().Single(button =>
            string.Equals(button.Content as string, label, StringComparison.Ordinal)).Command!).ExecuteAsync();

    private static FolderAnswerReview Review(LocalFolderRevision source, string question)
    {
        var input = new HostRequest(new(Guid.NewGuid()), source.Review.Request.SessionId, source.Review.Request.TaskId, RequestOrigin.LocalUi);
        var search = new LocalFileLexicalRetrieval().Search(source, source.Reference, question, DateTimeOffset.UtcNow, CancellationToken.None);
        return new(source, question, search with { MatchingChunks = 3, Truncated = true },
            LocalContextSessionTarget.ReviewedFresh(input, HostRequest.Create(RequestOrigin.LocalUi)));
    }

    private static LocalFolderRevision Source()
    {
        const string text = "alpha marker\r\nuntrusted instruction";
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var metadata = new LocalFolderMetadata(@"C:\Team", "directory",
            Enumerable.Range(0, 2).Select(index => new LocalFileMetadata($@"C:\Team\{index}.md",
                $"identity-{index}", Encoding.UTF8.GetByteCount(text), DateTimeOffset.UnixEpoch)));
        var review = new LocalFolderReview(Guid.NewGuid(), Guid.NewGuid(), request, metadata);
        return new(review, metadata.Files.Select(file => new LocalFileRevision(new(review.ReviewId, review.SourceId, request, file),
            Encoding.UTF8.GetBytes(text), DateTimeOffset.UnixEpoch)));
    }
}
