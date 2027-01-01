using System.Text;

using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Documentation;
using Kora.Application.Presentation;
using Kora.Application.Hosting;
using Kora.Core.Hosting;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DetailCopyNativeTests
{
    private static readonly string[] CopyOperations = ["all", "source", "selection"];
    [Fact]
    public Task SpokenCopyUsesTheFocusedNativeRepresentationAndNeverSpeaksTheCopiedText() =>
        HeadlessSession.RunAsync(async () =>
        {
            var speech = new ExternalBrowserTests.BrowserSpeech();
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true) { SpeechOverride = speech };
            await native.InitializeAsync();
            await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
            var documents = new SelectionDocuments();
            using var clipboard = new TransferClipboard();
            DetailWindow? window = null;
            DetailViewerState? observed = null;
            using var controller = new DetailWindowController(documents, () => true,
                new(NullLogger<NativeDetailRenderer>.Instance), clipboard, (state, result, copy) =>
                {
                    observed = state;
                    return window = new(state, result, copy, native.Main);
                }, NullLogger<DetailWindowController>.Instance, voiceHost: native.Main);
            var owner = new Window();
            owner.Show();
            try
            {
                controller.OpenEmbeddedPage(documents.GetStartPage(), owner).Should().Contain("Rendered");
                HeadlessSession.SetActivation(window!, true);
                window!.FindControl<CheckBox>("ReadingTextToggle")!.IsChecked = true;
                window.UpdateLayout();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                var reader = window.FindControl<TextBox>("ContentReader")!;
                reader.Focus().Should().BeTrue();
                var text = observed!.ActiveText;
                var selectedStart = text.IndexOf("selected", StringComparison.Ordinal);
                reader.SelectionStart = selectedStart;
                reader.SelectionEnd = selectedStart + "selected".Length;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                foreach (var operation in CopyOperations)
                {
                    var before = clipboard.Writes;
                    await SendCopyVoice(native, "copy details " + operation, "Details copy readback completed.");
                    clipboard.Writes.Should().Be(before);
                    speech.Text.Should().Contain(operation is "source" ? documents.GetStartPage().Markdown.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : operation is "selection" ? "8 characters" : text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    speech.Text.Should().NotContain("Hidden heading").And.NotContain("quoted").And.NotContain("unselected");
                    window.IsActive.Should().BeTrue("the Details surface must remain active after readback");
                    reader.IsFocused.Should().BeTrue("readback must not move keyboard focus away from Details");
                    await SendCopyVoice(native, "confirm details copy", "Details copied outside", window);
                    clipboard.Writes.Should().Be(before + 1);
                    var transfer = clipboard.Current!;
                    transfer.TryGetText().Should().Be(operation is "source" ? documents.GetStartPage().Markdown
                        : operation is "selection" ? "selected" : text);
                    if (operation is "source") { transfer.Formats.Should().Equal(DataFormat.Text); }
                    else { transfer.Formats.Should().Contain(NativeDetailClipboard.HtmlFormat); }
                    if (operation is "all")
                    {
                        Encoding.UTF8.GetString(transfer.TryGetValue(NativeDetailClipboard.MarkdownFormat)!)
                            .Should().Be(documents.GetStartPage().Markdown);
                    }
                    else { transfer.Formats.Should().NotContain(NativeDetailClipboard.MarkdownFormat); }
                }
                await SendCopyVoice(native, "copy details selection", "Details copy readback completed.");
                reader.SelectionEnd++;
                await SendCopyVoice(native, "confirm details copy", "Details copy wasn't confirmed.");
                clipboard.Writes.Should().Be(3);
                await SendCopyVoice(native, "copy details all", "Details copy readback completed.");
                window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
                window.KeyRelease(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
                window.FindControl<TextBox>("SearchInput")!.IsFocused.Should().BeTrue("Ctrl+F opens Find and focuses it");
                reader.Focus().Should().BeTrue();
                await SendCopyVoice(native, "confirm details copy", "Details copy wasn't confirmed.");
                clipboard.Writes.Should().Be(3, "moving focus away and back does not revive a review");
                await SendCopyVoice(native, "copy details all", "Details copy readback completed.");
                controller.ClearForPrivacy();
                await SendCopyVoice(native, "confirm details copy", "Details copy wasn't confirmed.");
                clipboard.Writes.Should().Be(3);
            }
            finally { window?.ClearAndClose(); owner.Close(); }
        });

    private static async Task SendCopyVoice(NativeUxFixtureSession native, string phrase, string terminal,
        DetailWindow? expectedFocus = null)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName is nameof(native.Main.Transcript)
                && native.Main.Transcript.StartsWith(terminal, StringComparison.Ordinal)) { completed.TrySetResult(); }
        }
        native.Main.PropertyChanged += Changed;
        try
        {
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                await native.Main.BeginPushToTalkAsync();
                await native.Main.EndPushToTalkAsync();
            });
            if (expectedFocus is not null)
            {
                expectedFocus.IsActive.Should().BeTrue("the next deliberate voice capture must leave Details active");
                expectedFocus.Reader.IsKeyboardFocusWithin.Should().BeTrue("voice capture must leave the reviewed Details focused");
            }
            native.Voice.PublishTranscript(native.Main.AssistantName + ", " + phrase);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            try { await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken); }
            catch (TimeoutException exception)
            { throw new InvalidOperationException("Details voice command " + phrase + " did not complete: " + native.Main.Transcript, exception); }
        }
        finally { native.Main.PropertyChanged -= Changed; }
    }

    [Fact]
    public Task EmbeddedDocumentationButtonsPublishCompleteActiveViewAndExactSourceThroughNativeTransfer() =>
        HeadlessSession.RunAsync(() =>
        {
            var documents = new EmbeddedUserDocumentationProvider();
            var page = documents.GetPages().Single(page => string.Equals(page.Id, "getting-started", StringComparison.Ordinal));
            using var clipboard = new TransferClipboard();
            DetailWindow? window = null;
            DetailViewerState? observed = null;
            using var controller = new DetailWindowController(documents, () => true,
                new(NullLogger<NativeDetailRenderer>.Instance), clipboard, (state, result, copy) =>
                {
                    observed = state;
                    return window = new(state, result, copy);
                }, NullLogger<DetailWindowController>.Instance);
            var owner = new Window();
            owner.Show();
            try
            {
                controller.OpenEmbeddedPage(page, owner).Should().Contain("Rendered");
                var state = observed!;
                state.Content!.Source.Should().Be(page.Markdown);
                state.RenderState.Should().Be(DetailRenderState.Rendered);
                var semantic = state.ActiveText;
                semantic.Should().StartWith("Getting started").And.NotBe(page.Markdown)
                    .And.Contain("1. Open Microphone (destination: setting:settings.speech-audio.input.device). "
                        + "Choose System to follow the Windows default, or select a specific microphone.")
                    .And.EndWith("requests that need your attention.");
                var all = window!.FindControl<Button>("CopyAll")!;
                var source = window.FindControl<Button>("CopySource")!;
                ControlAutomationPeer.CreatePeerForElement(all)!.GetName().Should().Contain("complete active view");
                ControlAutomationPeer.CreatePeerForElement(source)!.GetName().Should().Contain("exact original source");
                window.FindControl<CheckBox>("ReadingTextToggle")!.IsChecked = true;
                window.FindControl<CheckBox>("WrapTextToggle")!.IsChecked = false;
                window.FindControl<TextBox>("SearchInput")!.Text = "microphone";
                window.FindControl<Button>("FirstMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.FindControl<Button>("RevealMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var reader = window.FindControl<TextBox>("ContentReader")!;
                reader.SelectedText.Should().Be("microphone");
                clipboard.Writes.Should().Be(0, "revealing a literal match grants no clipboard authority");
                var match = state.MatchStart;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(1);
                var renderedTransfer = clipboard.Current.Should().BeOfType<DataTransfer>().Subject;
                renderedTransfer.TryGetText().Should().Be(semantic);
                renderedTransfer.Formats.Should().BeEquivalentTo<DataFormat>([DataFormat.Text, NativeDetailClipboard.HtmlFormat,
                    NativeDetailClipboard.MarkdownFormat]);
                Encoding.UTF8.GetString(renderedTransfer.TryGetValue(NativeDetailClipboard.MarkdownFormat)!).Should().Be(page.Markdown);
                var html = Encoding.UTF8.GetString(renderedTransfer.TryGetValue(NativeDetailClipboard.HtmlFormat)!);
                html.Should().Contain("<h1>Getting started</h1>").And.Contain("<ol start=\"1\">")
                    .And.Contain("requests that need your attention.").And.NotContain("href=").And.NotContain("SHA-256:");
                state.Status.Should().StartWith("Complete rendered Markdown copied");
                state.MatchStart.Should().Be(match);
                reader.SelectedText.Should().Be("microphone", "Copy all must not replace the revealed selection");
                source.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(2);
                clipboard.Current!.TryGetText().Should().Be(page.Markdown);
                clipboard.Current.Formats.Should().Equal(DataFormat.Text);
                state.Status.Should().StartWith("Exact source copied");
                state.IsSource.Should().BeFalse();
                state.ActiveText.Should().Be(semantic);
                window.FindControl<CheckBox>("SourceToggle")!.IsChecked = true;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(3);
                clipboard.Current!.TryGetText().Should().Be(page.Markdown);
                clipboard.Current.Formats.Should().Equal(DataFormat.Text);
                var previous = clipboard.Current;
                window.FindControl<CheckBox>("SourceToggle")!.IsChecked = false;
                clipboard.Fail = true;
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(4, "a failed rich transfer must not retry as plain text");
                clipboard.Current.Should().BeSameAs(previous);
                state.Status.Should().Contain("failed").And.NotContain("copied");
                controller.ClearForPrivacy();
                source.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                all.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(4);
            }
            finally { window?.ClearAndClose(); owner.Close(); }
        });

    [Fact]
    public Task SelectedDocumentationKeyboardAndButtonShareOneExactRichTransferAndFailureNeverRetries() =>
        HeadlessSession.RunAsync(() =>
        {
            var documents = new SelectionDocuments();
            using var clipboard = new TransferClipboard();
            DetailWindow? window = null;
            DetailViewerState? observed = null;
            using var controller = new DetailWindowController(documents, () => true,
                new(NullLogger<NativeDetailRenderer>.Instance), clipboard, (state, result, copy) =>
                {
                    observed = state;
                    return window = new(state, result, copy);
                }, NullLogger<DetailWindowController>.Instance);
            var owner = new Window();
            owner.Show();
            try
            {
                controller.OpenEmbeddedPage(documents.GetStartPage(), owner).Should().Contain("Rendered");
                var state = observed!;
                window!.FindControl<CheckBox>("ReadingTextToggle")!.IsChecked = true;
                var reader = window.FindControl<TextBox>("ContentReader")!;
                reader.Focus().Should().BeTrue();
                var start = state.ActiveText.IndexOf("é 😀", StringComparison.Ordinal);
                var end = state.ActiveText.IndexOf("code", StringComparison.Ordinal) + "code".Length;
                reader.SelectionStart = start;
                reader.SelectionEnd = end;
                var selected = reader.SelectedText;
                selected.Should().Be(state.ActiveText[start..end]);
                clipboard.Writes.Should().Be(0);
                reader.RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control,
                });
                clipboard.Writes.Should().Be(1);
                var transfer = clipboard.Current.Should().BeOfType<DataTransfer>().Subject;
                transfer.TryGetText().Should().Be(selected);
                transfer.Formats.Should().NotContain(NativeDetailClipboard.MarkdownFormat);
                var html = Encoding.UTF8.GetString(transfer.TryGetValue(NativeDetailClipboard.HtmlFormat)!);
                html.Should().Contain("<strong>" + System.Net.WebUtility.HtmlEncode("é 😀 selected") + "</strong>")
                    .And.Contain("<blockquote><p>&gt; quoted <code>code</code></p></blockquote>")
                    .And.NotContain("Hidden heading").And.NotContain("unselected").And.NotContain(" tail")
                    .And.NotContain("href=").And.NotContain("style=");
                reader.SelectedText.Should().Be(selected);
                state.Status.Should().Contain("selected Markdown formatting");
                window.FindControl<Button>("CopySelection")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(2);
                clipboard.Current!.TryGetText().Should().Be(selected);
                var previous = clipboard.Current;
                clipboard.Fail = true;
                window.FindControl<Button>("CopySelection")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(3, "the failed rich write must not retry");
                clipboard.Current.Should().BeSameAs(previous);
                reader.SelectedText.Should().Be(selected);
                state.Status.Should().Contain("failed").And.NotContain("copied");
                reader.SelectionEnd = reader.SelectionStart;
                window.FindControl<Button>("CopySelection")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(3);
                controller.ClearForPrivacy();
                window.FindControl<Button>("CopySelection")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                clipboard.Writes.Should().Be(3);
                reader.Text.Should().BeNullOrEmpty();
            }
            finally { window?.ClearAndClose(); owner.Close(); }
        });

    private sealed class SelectionDocuments : IUserDocumentationProvider
    {
        public IReadOnlyList<UserDocumentationPage> GetPages() => [GetStartPage()];
        public UserDocumentationPage GetStartPage() => new("selection", "Selection",
            "# Hidden heading\n\nbefore **é 😀 selected** after\n\n> quoted `code` tail\n\nunselected");
    }

    private sealed class TransferClipboard : IDetailClipboard, IDisposable
    {
        internal int Writes { get; private set; }
        internal bool Fail { get; set; }
        internal DataTransfer? Current { get; private set; }

        public Task WriteAsync(IDetailView view, string source, string? htmlFragment, string? markdownSource) =>
            NativeDetailClipboard.WriteDataAsync(transfer =>
            {
                Writes++;
                if (Fail) { throw new IOException("Deterministic native transfer failure."); }
                ((IAsyncDataTransfer?)Current)?.Dispose();
                Current = (DataTransfer)transfer;
                return Task.CompletedTask;
            }, source, htmlFragment, markdownSource);

        public void Dispose() => ((IAsyncDataTransfer?)Current)?.Dispose();
    }
}
