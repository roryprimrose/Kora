using System.Text;

using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class LocalFileLiteralFindWindowTests
{
    [Fact]
    public Task ActivatedFindPreservesNativeMatchCaseAndSearchesOnlyTheDisplayedFile() => HeadlessSession.RunAsync(async () =>
    {
        var speech = new ExternalBrowserTests.BrowserSpeech();
        using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true) { SpeechOverride = speech };
        await native.InitializeAsync();
        await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
        var folder = Folder("alpha unrelated", "ALPHA alpha");
        var shell = new ResponseWindow(native.Main);
        var view = new LocalFilePreviewView(shell, _ => throw new InvalidOperationException("No native failure expected."), native.Main);
        view.ShowFolderRevision(folder, (_, _, _) => throw new InvalidOperationException("No ranked retrieval."),
            static () => true, () => Task.CompletedTask);
        view.Show();
        shell.Activate();
        HeadlessSession.SetActivation(shell, true);
        try
        {
            FileSelector(view).SelectedItem = folder.Files[1];
            view.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, "Match case")).IsChecked = false;
            Query(view).Focus().Should().BeTrue();
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text alpha");
            Status(view).Text.Should().Contain("match 1 of 2").And.Contain("ordinal ignore case");
            Match(view)!.Text.Should().Be("ALPHA");
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find next match");
            Match(view)!.Text.Should().Be("alpha");
            await Press(view, "Find previous");
            Match(view)!.Text.Should().Be("ALPHA");
            Source(view).Text.Should().Be(folder.Files[1].Text);
            speech.Text.Should().NotContain("alpha");
        }
        finally { view.ClearAndClose(); shell.Close(); }
    });

    [Theory]
    [InlineData("file")]
    [InlineData("folder")]
    [InlineData("retained")]
    public async Task NativeFindUsesOnlyCurrentOriginalFileAndOneInertBoundedSpanWithoutRankedSearch(string surface)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var folder = Folder("irrelevant alpha", "α\r\n🙂 alpha alpha ALPHA .*?  ");
            var file = string.Equals(surface, "folder", StringComparison.Ordinal) ? folder.Files[0] : folder.Files[1];
            var failures = new List<string>();
            var window = new LocalFilePreviewWindow(failures.Add);
            var reads = 0;
            static Task<LocalFileSearchResult> Search(string _, LocalFileRetrievalMode mode, CancellationToken token) =>
                throw new InvalidOperationException("Literal navigation must not invoke ranked retrieval.");
            switch (surface)
            {
                case "folder": window.ShowFolderRevision(folder, Search, () => true, () => Task.CompletedTask); break;
                case "retained":
                    window.ShowAttachment(new(file.Review.Request.SessionId, new(1), new(1), file),
                        Search, () => true, () => Task.CompletedTask, resolveCurrent: _ =>
                        {
                            reads++;
                            return Task.FromResult(file);
                        });
                    break;
                default: window.ShowRevision(file, Search, () => true, () => Task.CompletedTask); break;
            }
            window.Show();
            window.UpdateLayout();
            try
            {
                var query = Query(window);
                query.Focus().Should().BeTrue();
                query.Text = "alpha";
                Match(window).Should().BeNull();
                query.IsFocused.Should().BeTrue();
                if (string.Equals(surface, "folder", StringComparison.Ordinal))
                {
                    query.Text = "ALPHA";
                    await Press(window, "Find first");
                    Status(window).Text.Should().Contain("No literal match").And.Contain("total 0; selected ordinal 0");
                    FileSelector(window).SelectedItem.Should().BeSameAs(file);
                    FileSelector(window).SelectedItem = folder.Files[1];
                    file = folder.Files[1];
                    query.Text.Should().BeNull();
                    query.Text = "alpha";
                }
                await Press(window, "Find first");
                var match = Match(window)!;
                match.Text.Should().Be("alpha");
                Status(window).Text.Should().Contain("Literal match 1 of 2").And.Contain("this exact immutable original file only");
                ControlAutomationPeer.CreatePeerForElement(Status(window))!.GetName().Should().Contain("Literal match 1 of 2")
                    .And.Contain("not ranked retrieval");
                match.IsFocused.Should().BeTrue();
                var start = file.Text.IndexOf("alpha", StringComparison.Ordinal);
                Location(window).Text.Should().Contain($"UTF-16 [{start}, {start + 5})")
                    .And.Contain(file.Reference.SourceId.ToString("D")).And.Contain(file.RevisionId.ToString("D"))
                    .And.Contain(file.ItemId.ToString("D")).And.Contain(file.Digest).And.Contain("not a current filesystem");
                var peer = ControlAutomationPeer.CreatePeerForElement(match)!;
                peer.GetAutomationControlType().Should().Be(AutomationControlType.Text);
                peer.GetName().Should().Contain("Exact literal").And.Contain("alpha");
                match.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control });
                match.Text.Should().Be("alpha");
                window.GetVisualDescendants().OfType<TextBox>().Should().NotContain(box =>
                    string.Equals(box.Text, file.Text, StringComparison.Ordinal));
                Source(window).Text.Should().Be(file.Text);
                await Press(window, "Find next");
                Status(window).Text.Should().Contain("Literal match 2 of 2");
                Location(window).Text.Should().Contain($"UTF-16 [{start + 6}, {start + 11})");
                await Press(window, "Find next");
                Status(window).Text.Should().Contain("End of forward direction").And.NotContain("No literal match");
                Status(window).Text.Should().Contain("Total 2").And.Contain("anchor ordinal 2")
                    .And.Contain("no current match selected or focus claimed");
                Match(window).Should().BeNull();
                await Press(window, "Find previous");
                Status(window).Text.Should().Contain("Literal match 1 of 2");
                Location(window).Text.Should().Contain($"UTF-16 [{start}, {start + 5})");
                await Press(window, "Find previous");
                Status(window).Text.Should().Contain("End of backward direction");
                Status(window).Text.Should().Contain("Total 2").And.Contain("anchor ordinal 1");
                await Press(window, "Find first");
                query.Text = " .*? ";
                Match(window).Should().BeNull();
                await Press(window, "Find first");
                Match(window)!.Text.Should().Be(" .*? ");
                Click(window, "Clear literal Find");
                query.Text.Should().BeNull();
                Status(window).Text.Should().BeNull();
                Match(window).Should().BeNull();
                Button(window, "Find next").IsEnabled.Should().BeFalse();
                failures.Should().BeEmpty();
                reads.Should().Be(string.Equals(surface, "retained", StringComparison.Ordinal) ? 7 : 0);
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Theory]
    [InlineData("", "a", 0)]
    [InlineData("alpha", "missing", 0)]
    [InlineData("aaaaaXaa", "aa", 3)]
    public async Task NativeCountUsesCompleteForwardSequenceAndReversesItWithoutOverlappingAlternatives(
        string text, string query, int count)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var file = Folder(text).Files[0];
            var failures = new List<string>();
            var window = new LocalFilePreviewWindow(failures.Add);
            window.ShowRevision(file, (_, _, _) => throw new InvalidOperationException("No ranked retrieval."),
                () => true, () => Task.CompletedTask);
            window.Show();
            window.UpdateLayout();
            try
            {
                Query(window).Text = query;
                Query(window).Focus().Should().BeTrue();
                await Press(window, "Find first");
                if (count == 0)
                {
                    Status(window).Text.Should().Contain("total 0; selected ordinal 0");
                    Match(window).Should().BeNull();
                    Query(window).IsFocused.Should().BeTrue();
                    Button(window, "Find next").IsEnabled.Should().BeFalse();
                    Button(window, "Find previous").IsEnabled.Should().BeFalse();
                }
                else
                {
                    await Press(window, "Find next");
                    await Press(window, "Find next");
                    Status(window).Text.Should().Contain("Literal match 3 of 3");
                    Location(window).Text.Should().Contain("UTF-16 [6, 8)");
                    await Press(window, "Find previous");
                    Status(window).Text.Should().Contain("Literal match 2 of 3");
                    Location(window).Text.Should().Contain("UTF-16 [2, 4)");
                    await Press(window, "Find previous");
                    Location(window).Text.Should().Contain("UTF-16 [0, 2)");
                    await Press(window, "Find previous");
                    Status(window).Text.Should().Contain("Total 3").And.Contain("anchor ordinal 1")
                        .And.Contain("no current match selected or focus claimed");
                    Match(window).Should().BeNull();
                }
                failures.Should().BeEmpty();
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Theory]
    [InlineData("query")]
    [InlineData("match-case")]
    [InlineData("match-case-roundtrip")]
    [InlineData("mode")]
    [InlineData("ranked-query")]
    [InlineData("ranked-search")]
    [InlineData("cancel")]
    [InlineData("clear")]
    [InlineData("source")]
    [InlineData("review")]
    [InlineData("close")]
    [InlineData("revoked")]
    [InlineData("late-failure")]
    public async Task PendingValidatedReadCannotRevealOrFocusAfterExactNativeContextRetires(string change)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var file = Folder("alpha", "alpha alpha").Files[1];
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var current = true;
            CancellationToken captured = default;
            var failures = new List<string>();
            var window = new LocalFilePreviewWindow(failures.Add);
            window.ShowAttachment(new(file.Review.Request.SessionId, new(1), new(1), file),
                (_, mode, _) => Task.FromResult(LocalFileSearchResult.Empty(LocalFileSearchOutcome.NoMatch, DateTimeOffset.UnixEpoch, mode)),
                () => current, () => Task.CompletedTask, resolveCurrent: async token =>
                {
                    captured = token;
                    entered.SetResult();
                    await release.Task;
                    if (string.Equals(change, "late-failure", StringComparison.Ordinal)) { throw new IOException("retired storage callback"); }
                    return file;
                });
            window.Show();
            window.UpdateLayout();
            try
            {
                var query = Query(window);
                query.Text = "alpha";
                query.Focus().Should().BeTrue();
                var status = Status(window);
                var pending = Press(window, "Find first");
                await entered.Task;
                status.Text.Should().BeNull();
                switch (change)
                {
                    case "query": query.Text = "alpha "; query.Text = "alpha"; break;
                    case "match-case": MatchCase(window).IsChecked = false; break;
                    case "match-case-roundtrip": MatchCase(window).IsChecked = false; MatchCase(window).IsChecked = true; break;
                    case "mode": Mode(window).SelectedIndex = 1; break;
                    case "ranked-query": RankedQuery(window).Text = "alpha"; break;
                    case "ranked-search": await Press(window, "Search selected immutable revision locally"); break;
                    case "cancel": Click(window, "Cancel local search and clear citations"); break;
                    case "clear": Click(window, "Clear literal Find"); break;
                    case "close": window.ClearAndClose(); break;
                    case "review": window.ShowReview(file.Review, () => Task.CompletedTask); break;
                    case "revoked": current = false; break;
                    default:
                        // Even the identical instance/body in a new composition cannot inherit an old cursor or query.
                        window.ShowRevision(file, (_, mode, _) => Task.FromResult(LocalFileSearchResult.Empty(
                            LocalFileSearchOutcome.NoMatch, DateTimeOffset.UnixEpoch, mode)), () => true, () => Task.CompletedTask);
                        break;
                }
                captured.IsCancellationRequested.Should().Be(!string.Equals(change, "revoked", StringComparison.Ordinal));
                release.SetResult();
                await pending;
                window.UpdateLayout();
                Match(window).Should().BeNull();
                (status.Text ?? string.Empty).Should().NotContain("Literal match ").And.NotContain("Total ");
                query.IsFocused.Should().Be(change is "query" or "match-case" or "match-case-roundtrip"
                    or "mode" or "ranked-query" or "ranked-search" or "cancel" or "clear" or "revoked");
                failures.Should().BeEmpty();
            }
            finally { release.TrySetResult(); window.ClearAndClose(); }
        });
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("missing")]
    [InlineData("body")]
    [InlineData("failure")]
    [InlineData("no-reader")]
    [InlineData("invalid-query")]
    [InlineData("over-utf16")]
    [InlineData("over-utf8")]
    [InlineData("malformed")]
    public async Task CurrentInvalidOrUnavailableSourceFailsExplicitlyWithoutMatchOrFallback(string failure)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var file = Folder("alpha", "alpha alpha").Files[1];
            var failures = new List<string>();
            var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reads = 0;
            var window = new LocalFilePreviewWindow(message => { failures.Add(message); failed.SetResult(); });
            window.ShowAttachment(new(file.Review.Request.SessionId, new(1), new(1), file),
                (_, mode, _) => Task.FromResult(LocalFileSearchResult.Empty(LocalFileSearchOutcome.NoMatch, DateTimeOffset.UnixEpoch, mode)),
                () => true, () => Task.CompletedTask, resolveCurrent: string.Equals(failure, "no-reader", StringComparison.Ordinal) ? null : _ =>
                {
                    reads++;
                    return failure switch
                    {
                        "foreign" => Task.FromResult(Folder("alpha", file.Text).Files[1]),
                        "missing" => Task.FromException<LocalFileRevision>(new InvalidOperationException("source removed or held")),
                        "body" => Task.FromResult(LocalFileRevision.Restore(file.Review,
                            Encoding.UTF8.GetBytes("other other"), DateTimeOffset.UnixEpoch, file.Reference)),
                        "failure" => Task.FromException<LocalFileRevision>(new IOException("private read or mandatory audit failed")),
                        _ => Task.FromResult(file),
                    };
                });
            window.Show();
            window.UpdateLayout();
            try
            {
                Query(window).Text = failure switch
                {
                    "invalid-query" => "SECRET_QUERY\n",
                    "over-utf16" => new('x', 257),
                    "over-utf8" => new('界', 171),
                    "malformed" => new('\ud800', 1),
                    _ => "alpha",
                };
                Button(window, "Find first").Command!.Execute(null);
                await failed.Task;
                Match(window).Should().BeNull();
                Status(window).Text.Should().Contain("unavailable").And.NotContain("No literal match");
                failures.Should().ContainSingle().Which.Should().NotContain("SECRET_QUERY").And.NotContain(file.Text)
                    .And.NotContain(file.Review.Metadata.CanonicalPath);
                reads.Should().Be(failure is "no-reader" or "invalid-query" or "over-utf16" or "over-utf8" or "malformed" ? 0 : 1);
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Theory]
    [InlineData("layout")]
    [InlineData("bring")]
    public async Task ExactSourceRevocationBeforeFocusClearsLiteralDisclosure(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var file = Folder("alpha").Files[0];
            var current = true;
            var failures = new List<string>();
            var window = new LocalFilePreviewWindow(failures.Add);
            window.ShowRevision(file, (_, mode, _) => Task.FromResult(LocalFileSearchResult.Empty(
                LocalFileSearchOutcome.NoMatch, DateTimeOffset.UnixEpoch, mode)), () => current, () => Task.CompletedTask);
            window.Show();
            window.UpdateLayout();
            try
            {
                Query(window).Text = "alpha";
                Query(window).Focus().Should().BeTrue();
                window.LayoutUpdated += (_, _) =>
                {
                    if (string.Equals(boundary, "layout", StringComparison.Ordinal) && Match(window) is not null) { current = false; }
                };
                window.AddHandler(Control.RequestBringIntoViewEvent, (_, _) =>
                {
                    if (string.Equals(boundary, "bring", StringComparison.Ordinal) && Match(window) is not null) { current = false; }
                });
                await Press(window, "Find first");
                current.Should().BeFalse();
                Match(window).Should().BeNull();
                Status(window).Text.Should().Contain("stale");
                Query(window).IsFocused.Should().BeTrue();
                failures.Should().BeEmpty();
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Fact]
    public async Task CitationNavigationSwitchesFindSubjectToExactSelectedFolderItemWithoutQueryRetargeting()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var folder = Folder("alpha", "alpha alpha");
            var window = new LocalFilePreviewWindow(_ => { });
            window.ShowFolderRevision(folder, (query, mode, token) => Task.FromResult(new LocalFileLexicalRetrieval()
                .Search(folder, folder.Reference, query, mode, DateTimeOffset.UnixEpoch, token)), () => true, () => Task.CompletedTask);
            window.Show();
            window.UpdateLayout();
            try
            {
                Query(window).Text = "alpha";
                await Press(window, "Find first");
                RankedQuery(window).Text = "alpha";
                Query(window).Text.Should().Be("alpha");
                Match(window).Should().BeNull();
                await Press(window, "Search selected immutable revision locally");
                var rows = window.GetVisualDescendants().OfType<ListBox>().Single();
                rows.SelectedItem = rows.ItemsSource!.Cast<LocalFileCitation>().First(row => row.Source == folder.Files[1].Reference);
                await Press(window, "Show exact cited source span");
                FileSelector(window).SelectedItem.Should().BeSameAs(folder.Files[1]);
                Query(window).Text.Should().BeNull();
                Query(window).Text = "alpha";
                await Press(window, "Find first");
                Location(window).Text.Should().Contain(folder.Files[1].ItemId.ToString("D"));
                rows.ItemsSource.Should().NotBeNull();
                FileSelector(window).SelectedItem = folder.Files[0];
                Query(window).Text.Should().BeNull();
                Match(window).Should().BeNull();
            }
            finally { window.ClearAndClose(); }
        });
    }

    private static TextBox Query(Control window) => window.GetVisualDescendants().OfType<TextBox>().Single(box =>
        AutomationProperties.GetName(box)?.StartsWith("Literal Find in", StringComparison.Ordinal) == true);
    private static CheckBox MatchCase(Window window) => window.GetVisualDescendants().OfType<CheckBox>().Single(box =>
        string.Equals(AutomationProperties.GetName(box), "Match case", StringComparison.Ordinal));
    private static TextBox RankedQuery(Window window) => window.GetVisualDescendants().OfType<TextBox>().Single(box =>
        box.PlaceholderText?.StartsWith("Untrusted lexical query", StringComparison.Ordinal) == true);
    private static ComboBox FileSelector(Control window) => window.GetVisualDescendants().OfType<ComboBox>().Single(box =>
        AutomationProperties.GetName(box)?.StartsWith("Inspect each", StringComparison.Ordinal) == true);
    private static ComboBox Mode(Window window) => window.GetVisualDescendants().OfType<ComboBox>().Single(box =>
        AutomationProperties.GetName(box)?.StartsWith("Run-only", StringComparison.Ordinal) == true);
    private static NamedTextBlock? Match(Control window) => window.GetVisualDescendants().OfType<NamedTextBlock>().SingleOrDefault(block =>
        AutomationProperties.GetName(block)?.StartsWith("Exact literal original", StringComparison.Ordinal) == true);
    private static NamedTextBlock Location(Window window) => window.GetVisualDescendants().OfType<NamedTextBlock>().Single(block =>
        string.Equals(AutomationProperties.GetName(block), "Exact original source identity and end-exclusive location", StringComparison.Ordinal));
    private static NamedTextBlock Source(Control window) => window.GetVisualDescendants().OfType<NamedTextBlock>().Single(block =>
        string.Equals(AutomationProperties.GetName(block), "Untrusted local file plain text content", StringComparison.Ordinal));
    private static NamedTextBlock Status(Control window) => window.GetVisualDescendants().OfType<NamedTextBlock>().Single(block =>
        string.Equals(AutomationProperties.GetName(block), "Literal Find outcome, not ranked retrieval", StringComparison.Ordinal));
    private static Button Button(Control window, string caption) => window.GetVisualDescendants().OfType<Button>().Single(button =>
        string.Equals(button.Content as string, caption, StringComparison.Ordinal));
    private static Task Press(Control window, string caption)
    {
        window.UpdateLayout();
        return ((AsyncCommand)Button(window, caption).Command!).ExecuteAsync();
    }
    private static void Click(Window window, string caption) =>
        Button(window, caption).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    private static LocalFolderRevision Folder(params string[] texts)
    {
        var source = Guid.NewGuid();
        var reviewId = Guid.NewGuid();
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var metadata = texts.Select((text, index) => new LocalFileMetadata($@"C:\Synthetic\{index}.md", $"file-{index}",
            Encoding.UTF8.GetByteCount(text), DateTimeOffset.UnixEpoch)).ToArray();
        var review = new LocalFolderReview(reviewId, source, request, new(@"C:\Synthetic", "folder", metadata));
        return new(review, texts.Select((text, index) => new LocalFileRevision(new(reviewId, source, request, metadata[index]),
            Encoding.UTF8.GetBytes(text), DateTimeOffset.UnixEpoch)));
    }
}