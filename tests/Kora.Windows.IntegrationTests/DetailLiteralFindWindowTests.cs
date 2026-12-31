using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Controls;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;
using Kora.NativeUxFixture;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DetailLiteralFindWindowTests
{
    private static readonly string[] HiddenOnOpeningMessage =
    [
        "RenderStatus", "SourceToggle", "ReadingTextToggle", "CopySelection", "CopyAll", "CopySource",
        "DisclosureConfirmation", "FirstMatch", "NextMatch", "PreviousMatch", "CancelFind", "ClearFind",
        "RevealMatch", "FindSummary",
    ];

    [Fact]
    public Task ActivatedFindUsesTheNativeOwnedBufferButCannotRetargetActivityHistory() => HeadlessSession.RunAsync(async () =>
    {
        var speech = new ExternalBrowserTests.BrowserSpeech();
        using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true) { SpeechOverride = speech };
        await native.InitializeAsync();
        await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
        var owner = new Window { Width = 900, Height = 1000 };
        using var editor = new CustomizationView(static _ => { }, native.Main, owner);
        editor.SetSource(new("file.example", Kora.Core.Customizations.CustomizationKind.Instruction,
            Kora.Core.Customizations.CustomizationScope.Kora, "example", "owned", "example.instructions.md"), recovery: false);
        editor.BindBufferFind(() => static () => true, native.Main);
        owner.Content = editor;
        owner.Show();
        HeadlessSession.SetActivation(owner, true);
        try
        {
            editor.Editor.Text = "alpha alpha";
            editor.Editor.Focus().Should().BeTrue();
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text alpha");
            editor.Editor.SelectionStart.Should().Be(0);
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find next match");
            editor.Editor.SelectionStart.Should().Be(6);
            native.Main.BindLiteralFindVoice(new object(), new LiteralFindVoiceTarget(
                static () => false, (_, _) => throw new InvalidOperationException("No unrelated Find.")));
            editor.BufferFindPrevious.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editor.Editor.SelectionStart.Should().Be(0);
            editor.Editor.Text.Should().Be("alpha alpha");
            editor.Dispose();

            var model = new EvidenceViewModel(native.Evidence, () => native.Main.CanRevealPrivatePresentation,
                NullLogger<EvidenceViewModel>.Instance) { Source = Kora.Core.Diagnostics.EvidenceSource.AuthorityAudit };
            using var evidence = new EvidenceView(model, owner, () => native.Main.CanRevealPrivatePresentation, native.Main);
            owner.Content = evidence;
            owner.UpdateLayout();
            await model.SearchAsync();
            model.HasPage.Should().BeTrue();
            var page = model.Records;
            var current = model.CaptureVoicePage();
            evidence.FindControl<Expander>("RawData").Should().BeNull();
            owner.UpdateLayout();
            evidence.FindControl<TextBox>("LiteralQuery").Should().BeNull();
            evidence.FindControl<TextBox>("SearchText")!.Focus().Should().BeTrue();
            var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName is nameof(native.Main.Transcript)
                    && native.Main.Transcript.StartsWith("Literal Find refused", StringComparison.Ordinal))
                { refused.TrySetResult(); }
            }
            native.Main.PropertyChanged += Changed;
            try
            {
                await ExternalBrowserTests.SendBrowserVoice(native, native.Main.AssistantName + ", find text Status");
                await refused.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }
            finally { native.Main.PropertyChanged -= Changed; }
            evidence.FindControl<NamedTextBlock>("LiteralMatch").Should().BeNull();
            native.Main.Transcript.Should().Contain("No other request was dispatched");
            model.Records.Should().BeSameAs(page);
            current().Should().BeTrue();
            speech.Text.Should().NotContain("Status");
            model.Close();
        }
        finally { owner.Close(); }
    });

    [Fact]
    public Task ActivatedFindKeepsTheExactFocusedDetailAndComparisonPaneSeparate() => HeadlessSession.RunAsync(async () =>
    {
        var speech = new ExternalBrowserTests.BrowserSpeech();
        using var native = new NativeUxFixtureSession(Path.GetFullPath("."), syntheticVoice: true) { SpeechOverride = speech };
        await native.InitializeAsync();
        await ClipboardLiteralFindWindowTests.AdmitFindVoice(native);
        var content = Content();
        var state = new DetailViewerState(content);
        var rendered = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        state.CompleteRender(state.Generation, rendered.SemanticText, rendered.Status, rendered.IsFallback);
        var view = new DetailContentView(state, rendered, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."), native.Main);
        var owner = new Window { Content = view, Width = 900, Height = 1000 };
        owner.Show();
        HeadlessSession.SetActivation(owner, true);
        try
        {
            view.DocumentPanel.FocusDocument().Should().BeTrue();
            owner.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            owner.KeyRelease(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            Required<TextBox>(view, "SearchInput").IsFocused.Should().BeTrue("Ctrl+F opens Find and focuses it");
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text alpha");
            state.MatchStart.Should().Be(6);
            Required<NamedTextBlock>(view, "FindSpan").IsFocused.Should().BeTrue();
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find next match");
            state.MatchStart.Should().Be(12);
            Click(view, "PreviousMatch");
            state.MatchStart.Should().Be(6);
            speech.Text.Should().NotContain("alpha");
            view.ClearPresentation();

            using var left = new SnapshotComparisonFindPane("Left", "left alpha alpha", static () => true,
                () => throw new InvalidOperationException("No retirement expected."), native.Main);
            using var right = new SnapshotComparisonFindPane("Right", "right alpha", static () => true,
                () => throw new InvalidOperationException("No retirement expected."), native.Main);
            var panes = new StackPanel();
            panes.Children.Add(left);
            panes.Children.Add(right);
            owner.Content = panes;
            owner.UpdateLayout();
            var leftQuery = left.GetVisualDescendants().OfType<TextBox>().Single(box => !box.IsReadOnly);
            var rightQuery = right.GetVisualDescendants().OfType<TextBox>().Single(box => !box.IsReadOnly);
            leftQuery.Focus().Should().BeTrue();
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text alpha");
            rightQuery.Text.Should().BeNullOrEmpty();
            left.GetVisualDescendants().OfType<NamedTextBlock>().Single(block => block.Focusable).Text.Should().Be("alpha");
            rightQuery.Focus().Should().BeTrue();
            await ClipboardLiteralFindWindowTests.SendFindVoice(native, "find text right");
            leftQuery.Text.Should().Be("alpha");
            right.GetVisualDescendants().OfType<NamedTextBlock>().Single(block => block.Focusable).Text.Should().Be("right");
        }
        finally { view.ClearPresentation(); owner.Close(); }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SelectAllInFindEditsOnlyTheQueryWithoutChangingTheAdmittedProjection(bool exactSource) => HeadlessSession.RunAsync(() =>
    {
        var content = Content();
        var state = new DetailViewerState(content);
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback);
        var writes = 0;
        var window = new DetailWindow(state, result, (_, _, _, _) => { writes++; return Task.CompletedTask; });
        window.Show();
        try
        {
            Required<CheckBox>(window, "SourceToggle").IsChecked = exactSource;
            var query = Required<TextBox>(window, "SearchInput");
            var reader = Required<TextBox>(window, "ContentReader");
            query.Text = "alpha";
            Click(window, "FirstMatch");
            query.Focus().Should().BeTrue();
            query.CaretIndex = query.Text.Length;
            query.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.A, KeyModifiers = KeyModifiers.Control,
            });

            query.IsFocused.Should().BeTrue("Select all belongs to the focused Find query, not the result body");
            query.SelectedText.Should().Be("alpha");
            Required<CheckBox>(window, "ReadingTextToggle").IsChecked.Should().NotBeTrue();
            state.IsSource.Should().Be(exactSource);
            state.Content.Should().BeSameAs(content);
            state.MatchStart.Should().Be(6);
            state.MatchCount.Should().Be(2);
            query.Copy();
            query.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.V, KeyModifiers = KeyModifiers.Control,
            });
            query.Text.Should().Be("alpha", "query selection grants no clipboard read or write authority");
            writes.Should().Be(0);

            query.SelectedText = "USER";
            state.SearchQuery.Should().Be("USER");
            state.MatchCount.Should().BeNull("editing retires the previous search without running another");
            reader.Text.Should().Be(content.Source);
            query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            state.MatchStart.Should().Be(content.Source.IndexOf("USER", StringComparison.Ordinal));

            reader.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.A, KeyModifiers = KeyModifiers.Control,
            });
            reader.IsFocused.Should().BeTrue();
            reader.SelectedText.Should().Be(content.Source);
            query.Text.Should().Be("USER");
            writes.Should().Be(0);
        }
        finally { window.ClearAndClose(); }
    });

    [Theory]
    [InlineData(75)]
    [InlineData(100)]
    [InlineData(200)]
    public async Task MaximumLiteralMatchHasBoundedScrollableViewportAndKeepsReaderAvailable(int percent)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new NativeUxFixtureSession(Path.GetTempPath());
            await fixture.InitializeAsync();
            var content = Content(new('a', 256));
            var state = new DetailViewerState(content);
            var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
            state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback);
            var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."), fixture.Main)
            { Width = 640, Height = 500 };
            window.Show();
            try
            {
                using var typography = HeadlessTestApp.Typography.Bind(fixture.Main);
                fixture.Main.ReaderTextScalePercent = percent;
                await fixture.Main.AppearanceUpdate;
                Required<CheckBox>(window, "ReadingTextToggle").IsChecked = true;
                Required<TextBox>(window, "SearchInput").Text = content.Source;
                Click(window, "FirstMatch");
                window.UpdateLayout();
                var span = Required<NamedTextBlock>(window, "FindSpan");
                var viewport = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => ReferenceEquals(view.Content, span));
                viewport.MaxHeight.Should().Be(100);
                viewport.Bounds.Height.Should().BeLessThanOrEqualTo(100);
                span.Text.Should().Be(content.Source);
                span.IsFocused.Should().BeTrue();
                Required<TextBox>(window, "ContentReader").Bounds.Height.Should().BeGreaterThan(0);
                state.MatchStart.Should().Be(0);
                state.MatchLength.Should().Be(256);
                state.MatchCount.Should().Be(1);
                state.MatchOrdinal.Should().Be(1);
            }
            finally { window.ClearAndClose(); }
        });
    }

    [Fact]
    public Task KeyboardFindAndProjectionChangesPreserveNativeFocusAndEscapeClosure() => HeadlessSession.RunAsync(() =>
    {
        var content = Content();
        var state = new DetailViewerState(content);
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback);
        var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."));
        window.Show();
        try
        {
            var query = Required<TextBox>(window, "SearchInput");
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F, KeyModifiers = KeyModifiers.Control });
            query.IsFocused.Should().BeTrue();
            query.Text = "alpha";
            query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            state.MatchStart.Should().Be(6);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F3 });
            state.MatchStart.Should().Be(12);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F3, KeyModifiers = KeyModifiers.Shift });
            state.MatchStart.Should().Be(6);
            Required<CheckBox>(window, "SourceToggle").IsChecked = true;
            query.Text.Should().BeEmpty();
            state.CanNavigateFind.Should().BeFalse();
            Required<NamedTextBlock>(window, "FindSpan").IsVisible.Should().BeFalse();
            query.Text = "USER";
            Click(window, "FirstMatch");
            Required<CheckBox>(window, "FindHostToggle").IsChecked = true;
            query.Text.Should().BeEmpty();
            state.MatchStart.Should().Be(-1);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            window.IsVisible.Should().BeTrue("the first Escape closes only the open Find bar");
            window.Reader.DocumentPanel.IsFindOpen.Should().BeFalse();
            state.Content.Should().BeSameAs(content);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            window.IsVisible.Should().BeFalse();
            state.Content.Should().BeNull();
            state.HostText.Should().BeEmpty();
        }
        finally { window.ClearAndClose(); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task MessageOpensOnExactTextWithOnlyRelevantActionsAndPersistentFallback(bool available) =>
        HeadlessSession.RunAsync(() =>
        {
            var content = Content();
            var state = new DetailViewerState(content);
            var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance, available: available)
                .Render(content.Source, content.Kind);
            state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback);
            var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."))
            { Width = 640, Height = 500 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var reader = Required<TextBox>(window, "ContentReader");
                reader.IsEffectivelyVisible.Should().BeTrue();
                reader.Text.Should().Be(content.Source);
                reader.Bounds.Height.Should().BeGreaterThan(window.Bounds.Height / 2);
                var actionsViewport = Required<ScrollViewer>(window, "ActionsViewport");
                reader.TranslatePoint(new Point(0, reader.Bounds.Height), window)!.Value.Y.Should()
                    .BeLessThanOrEqualTo(actionsViewport.TranslatePoint(default, window)!.Value.Y);
                var chrome = string.Join("\n", window.GetVisualDescendants().OfType<TextBlock>()
                    .Where(block => block.IsEffectivelyVisible).Select(block => block.Text));
                chrome.Should().Contain(content.Title).And.NotContain(content.Provenance).And.NotContain(content.Reference.ItemId.Value.ToString("D"))
                    .And.NotContain(content.Digest).And.NotContain("Revision:").And.NotContain("UTF-8 bytes:");
                Required<TextBlock>(window, "ProvenanceLabel").IsEffectivelyVisible.Should().BeFalse();
                Required<TextBlock>(window, "ConversationHostLabel").GetVisualAncestors().Should()
                    .Contain(Required<ScrollViewer>(window, "ActionsViewport"));
                var warning = Required<NamedTextBlock>(window, "RendererStatus");
                warning.IsEffectivelyVisible.Should().Be(!available);
                if (!available) { warning.Text.Should().Be(result.Status); }
                foreach (var name in HiddenOnOpeningMessage)
                {
                    Required<Control>(window, name).IsEffectivelyVisible.Should().BeFalse(name);
                }
                Required<TextBox>(window, "SearchInput").Text = "alpha";
                Required<Button>(window, "FirstMatch").IsEffectivelyVisible.Should().BeTrue();
                Click(window, "FirstMatch");
                Required<Button>(window, "NextMatch").IsEffectivelyVisible.Should().BeTrue();
                Required<Button>(window, "RevealMatch").IsEffectivelyVisible.Should().BeTrue();
                Click(window, "ClearFind");
                Required<Button>(window, "NextMatch").IsEffectivelyVisible.Should().BeFalse();
                state.ReportStatus("The clipboard copy failed.");
                Required<NamedTextBlock>(window, "RenderStatus").Text.Should().Be(state.Status);
                warning.IsEffectivelyVisible.Should().Be(!available);
            }
            finally { window.ClearAndClose(); }
        });

    [Fact]
    public Task ExactUserAndSeparateTypedHostNavigationIsInertNonwrappingAndNeverCopies() => HeadlessSession.RunAsync(() =>
    {
        var admitted = Content();
        var state = new DetailViewerState(admitted);
        var renderer = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance);
        var result = renderer.Render(admitted.Source, admitted.Kind, admitted.Reference);
        state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback);
        var writes = 0;
        var window = new DetailWindow(state, result, (_, _, _, _) => { writes++; return Task.CompletedTask; });
        window.Show();
        try
        {
            var query = Required<TextBox>(window, "SearchInput");
            var span = Required<NamedTextBlock>(window, "FindSpan");
            var summary = Required<NamedTextBlock>(window, "FindSummary");
            var summaryPeer = ControlAutomationPeer.CreatePeerForElement(summary)!;
            AutomationProperties.GetLiveSetting(summary).Should().Be(AutomationLiveSetting.Off);
            summaryPeer.GetName().Should().Contain("Count unavailable");
            query.Text = "alpha";
            summaryPeer.GetName().Should().Contain("Count unavailable");
            Click(window, "FirstMatch");
            summaryPeer.GetName().Should().Contain("Match 1 of 2").And.Contain("current admitted text only");
            span.Text.Should().Be("alpha");
            span.IsFocused.Should().BeTrue();
            state.MatchStart.Should().Be(6);
            var peer = ControlAutomationPeer.CreatePeerForElement(span)!;
            peer.GetAutomationControlType().Should().Be(AutomationControlType.Text);
            peer.GetName().Should().Contain("Exact inert admitted detail literal match").And.Contain("alpha");
            Click(window, "NextMatch");
            state.MatchStart.Should().Be(12);
            summary.Text.Should().Be("Match 2 of 2 in this exact admitted text.");
            Click(window, "NextMatch");
            state.Status.Should().Contain("End of forward direction").And.Contain("no wrap");
            span.IsVisible.Should().BeFalse();
            summary.Text.Should().Be("Match 2 of 2 in this exact admitted text.");
            Click(window, "PreviousMatch");
            state.MatchStart.Should().Be(6);
            Click(window, "PreviousMatch");
            state.Status.Should().Contain("End of backward direction");
            summary.Text.Should().Be("Match 1 of 2 in this exact admitted text.");
            query.Text = "ALPHA";
            Required<Button>(window, "NextMatch").IsEnabled.Should().BeFalse();
            Click(window, "FirstMatch");
            state.MatchStart.Should().Be(0);
            query.Text = "missing";
            Click(window, "FirstMatch");
            state.Status.Should().Contain("No literal match");
            summaryPeer.GetName().Should().Contain("0 matches");
            Required<CheckBox>(window, "FindHostToggle").IsChecked = true;
            summary.Text.Should().Contain("Count unavailable");
            query.Text = "Check work";
            Click(window, "FirstMatch");
            span.Text.Should().Be("Check work");
            summaryPeer.GetName().Should().Contain("Match 1 of 1");
            Required<TextBox>(window, "ContentReader").Text.Should().Be(admitted.Source);
            var displayed = Required<TextBlock>(window, "ConversationHostLabel").Text!;
            displayed.Should().Be(state.HostText).And.NotContain("HOST").And.NotContain("IntentRecorded");
            state.MatchStart.Should().Be(displayed.IndexOf("Check work", StringComparison.Ordinal));
            displayed.Substring(state.MatchStart, state.MatchLength).Should().Be(span.Text);
            Click(window, "CancelFind");
            query.Text.Should().Be("Check work");
            query.IsFocused.Should().BeTrue();
            span.Text.Should().BeNull();
            summary.Text.Should().Contain("Count unavailable");
            Click(window, "ClearFind");
            query.Text.Should().BeEmpty();
            Required<Button>(window, "CopySource").IsEnabled.Should().BeFalse();
            Required<Button>(window, "CopySelection").IsEnabled.Should().BeFalse();
            query.Text = "private query";
            query.RaiseEvent(new RoutedEventArgs(TextBox.CopyingToClipboardEvent) { Source = query });
            query.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.C, KeyModifiers = KeyModifiers.Control });
            writes.Should().Be(0);
            state.Content.Should().BeSameAs(admitted);
            state.Content!.Source.Should().Be("ALPHA alpha alpha\r\nexact USER");
        }
        finally { window.ClearAndClose(); }
    });

    [Theory]
    [InlineData("")]
    [InlineData("a\nb")]
    [InlineData("\u202ealpha")]
    [InlineData("surrogate")]
    [InlineData("characters")]
    [InlineData("bytes")]
    public Task InvalidQueriesRemainExactAndVisiblyUnavailable(string input) => HeadlessSession.RunAsync(() =>
    {
        var content = Content();
        var state = new DetailViewerState(content);
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."));
        window.Show();
        try
        {
            var query = input switch { "characters" => new string('a', 257), "bytes" => new string('界', 171),
                "surrogate" => new string('\ud800', 1), _ => input };
            Required<TextBox>(window, "SearchInput").Text = query;
            Click(window, "FirstMatch");
            state.SearchQuery.Should().Be(query);
            state.Status.Should().Be("Enter a nonempty, single-line Find query within the allowed size, without unsupported control characters or invalid Unicode. Nothing was shortened.");
            Required<NamedTextBlock>(window, "FindSpan").IsVisible.Should().BeFalse();
            state.MatchCount.Should().BeNull();
            state.MatchOrdinal.Should().BeNull();
            Required<NamedTextBlock>(window, "FindSummary").Text.Should().Contain("Count unavailable");
        }
        finally { window.ClearAndClose(); }
    });

    [Theory]
    [InlineData("admission-revoked")]
    [InlineData("replacement")]
    [InlineData("close")]
    [InlineData("query-select-all")]
    public Task RevocationOrClosureClearsQuerySpanHostAndCannotPublishOnOldControls(string reason) => HeadlessSession.RunAsync(() =>
    {
        var content = Content();
        var current = content;
        var allowed = true;
        var state = new DetailViewerState(content, () => allowed && ReferenceEquals(current, content));
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."));
        window.Show();
        var reader = Required<TextBox>(window, "ContentReader");
        reader.Focus().Should().BeTrue();
        reader.SelectionStart = 0;
        reader.SelectionEnd = 5;
        Required<TextBox>(window, "SearchInput").Text = "alpha";
        Click(window, "FirstMatch");
        reader.SelectedText.Should().Be("ALPHA");
        if (string.Equals(reason, "close", StringComparison.Ordinal)) { window.Close(); }
        else
        {
            if (string.Equals(reason, "replacement", StringComparison.Ordinal)) { current = Content(); }
            else { allowed = false; }
            if (string.Equals(reason, "query-select-all", StringComparison.Ordinal))
            {
                Required<TextBox>(window, "SearchInput").RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent, Key = Key.A, KeyModifiers = KeyModifiers.Control,
                });
            }
            else { Click(window, "NextMatch"); }
        }
        window.IsVisible.Should().BeFalse();
        state.Content.Should().BeNull();
        state.SearchQuery.Should().BeEmpty();
        reader.Text.Should().BeEmpty();
        reader.SelectedText.Should().BeEmpty();
        Required<TextBlock>(window, "ConversationHostLabel").Text.Should().BeEmpty();
        Required<NamedTextBlock>(window, "FindSpan").Text.Should().BeNull();
        Required<NamedTextBlock>(window, "FindSummary").Text.Should().BeEmpty();
        state.MatchCount.Should().BeNull();
        state.MatchOrdinal.Should().BeNull();
        Click(window, "FirstMatch");
        state.MatchStart.Should().Be(-1);
        window.ClearAndClose();
    });

    [Fact]
    public Task FailedNativeFocusRetiresCountAndOrdinalRatherThanClaimingAMatch() => HeadlessSession.RunAsync(() =>
    {
        var content = Content();
        var state = new DetailViewerState(content);
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(content.Source, content.Kind);
        var window = new DetailWindow(state, result, (_, _, _, _) => throw new InvalidOperationException("No clipboard authority."));
        window.Show();
        try
        {
            Required<NamedTextBlock>(window, "FindSpan").Focusable = false;
            Required<TextBox>(window, "SearchInput").Text = "alpha";
            Click(window, "FirstMatch");
            state.Status.Should().Contain("focus unavailable");
            state.MatchCount.Should().BeNull();
            state.MatchOrdinal.Should().BeNull();
            Required<NamedTextBlock>(window, "FindSummary").Text.Should().Contain("Count unavailable");
            Required<NamedTextBlock>(window, "FindSpan").IsVisible.Should().BeFalse();
        }
        finally { window.ClearAndClose(); }
    });

    private static AdmittedDetailContent Content(string body = "ALPHA alpha alpha\r\nexact USER")
    {
        var message = new ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi), new(1), 1, 1,
            DateTimeOffset.UnixEpoch, body, null, null);
        return new(new(new(message.Request.RequestId.Value), 1), DetailContentKind.PlainText,
            DetailContentOrigin.RetainedConversation, DetailSensitivity.DisclosureConfirmationRequired,
            "Your original message", "Private retained original", message.Body, conversationMessage: message);
    }

    private static T Required<T>(Control window, string name) where T : Control =>
        (window is DetailWindow detail ? detail.FindControl<T>(name) : window.FindControl<T>(name))
        ?? throw new InvalidOperationException("Missing native control.");

    private static void Click(Control window, string name) =>
        Required<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
