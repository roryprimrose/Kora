using System.ComponentModel;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Presentation;
using Kora.Core.Context;
using Kora.Controls;
using Kora.CodeHighlighting;
using static Kora.Application.Presentation.IDetailCopyVoiceTarget;

namespace Kora;

public sealed partial class DetailContentView : UserControl
{
    internal event EventHandler? CloseRequested;
    private readonly DocumentPanel panel;
    private readonly DetailViewerState state;
    private readonly DetailCopy copySource;
    private readonly TextBox reader;
    private readonly TextBox search;
    private readonly CheckBox source;
    private readonly CheckBox readingText;
    private readonly CheckBox wrapText;
    private readonly CheckBox disclosure;
    private readonly StackPanel renderedDocument;
    private readonly ScrollViewer renderedViewport;
    private readonly string renderStatus;
    private readonly bool messageDetails;
    private bool cleared;
    private DetailReadingPosition? pendingReadingPosition;
    private readonly NamedTextBlock findSpan;
    private readonly NativeDocumentInteraction? documentInteraction;
    private readonly NativeFinalDocumentInteraction? finalInteraction;
    private ExternalBrowserReviewWindow? finalBrowserReview;
    private SnapshotLiteralSpan? revealedMatch;

    // XAML tooling requires a public default constructor. It cannot admit or open content.
    public DetailContentView() => throw new InvalidOperationException("Use the explicit host-owned native detail route.");

    internal DetailContentView(DetailViewerState state, NativeDocumentResult result, DetailCopy copySource,
        MainViewModel? typographyHost = null, Diagrams.IMermaidRenderer? mermaidRenderer = null, bool showCloseButton = true)
    {
        this.state = state;
        this.copySource = copySource;
        typographyHost?.EnsureReaderTypographyAvailable();
        AvaloniaXamlLoader.Load(this);
        panel = ComposePanel();
        reader = Required<TextBox>("ContentReader");
        search = Required<TextBox>("SearchInput");
        findSpan = Required<NamedTextBlock>("FindSpan");
        source = Required<CheckBox>("SourceToggle");
        source.IsChecked = state.IsSource;
        readingText = Required<CheckBox>("ReadingTextToggle");
        wrapText = Required<CheckBox>("WrapTextToggle");
        disclosure = Required<CheckBox>("DisclosureConfirmation");
        renderedDocument = Required<StackPanel>("RenderedDocument");
        renderedViewport = Required<ScrollViewer>("RenderedViewport");
        var content = state.Content ?? throw new InvalidOperationException("The detail revision is closed.");
        if (!result.IsFallback && state.CanInteractWithFinalDocument && MarkdownDocumentRenderer.RequiresFinalSourceFallback(result))
        {
            result = result with
            {
                SemanticText = result.Source, Status = MarkdownDocumentRenderer.FinalInteractionFallbackStatus,
                IsFallback = true, Sections = [],
            };
            state.CompleteRender(state.Generation, result.SemanticText, result.Status, fallback: true);
        }
        if (!result.IsFallback && string.Equals(result.Source, content.Source, StringComparison.Ordinal)
            && state.CanInteractWithFinalDocument)
        {
            var generation = state.Generation;
            var finalSource = state.CaptureFinalDocument();
            void ShowBrowserReview(Kora.Application.Network.ExternalBrowser.ExternalBrowserReview review)
            {
                finalBrowserReview?.Close();
                var host = typographyHost ?? throw new InvalidOperationException("The native browser review host is unavailable.");
                var owner = TopLevel.GetTopLevel(this) as Window
                    ?? throw new InvalidOperationException("The final-document native owner is unavailable.");
                var window = new ExternalBrowserReviewWindow(host, review, state.ReportStatus);
                finalBrowserReview = window;
                window.Closed += (_, _) =>
                {
                    if (ReferenceEquals(finalBrowserReview, window)) { finalBrowserReview = null; }
                };
                window.Show(owner);
            }
            finalInteraction = new(finalSource,
                () => !cleared && generation == state.Generation && !state.IsSource
                    && readingText.IsChecked != true && renderedViewport.IsVisible,
                request =>
                {
                    finalBrowserReview?.Close();
                    var host = typographyHost ?? throw new InvalidOperationException("The native browser review host is unavailable.");
                    var review = host.PrepareExternalBrowser(request, () => finalInteraction?.CanInteract == true);
                    ShowBrowserReview(review);
                }, state.ReportStatus);
            if (typographyHost is not null)
            {
                var links = result.Sections.SelectMany(section => section.ExternalLinks).ToArray();
                bool Current() => !cleared && IsEffectivelyVisible && TopLevel.GetTopLevel(this) is not null
                    && finalInteraction.CanInteract;
                typographyHost.BindFinalExternalBrowserVoice(this, () => links.Select(link =>
                    new MainViewModel.ExternalBrowserVoiceTarget(Current, async () =>
                    {
                        var request = await finalSource.CaptureNavigationAsync(
                            link.SourceStart, link.SourceLength, link.Destination, CancellationToken.None);
                        return typographyHost.PrepareExternalBrowser(request, Current);
                    }, ShowBrowserReview)).ToArray());
                DetachedFromVisualTree += (_, _) => typographyHost.UnbindFinalExternalBrowserVoice(this);
            }
        }
        if (content.Kind == DetailContentKind.Markdown && !result.IsFallback)
        {
            var generation = state.Generation;
            documentInteraction = new(
                () => !cleared && TopLevel.GetTopLevel(this) is not null && IsEffectivelyVisible
                    && state.Generation == generation && ReferenceEquals(state.Content, content)
                    && state.RenderState == DetailRenderState.Rendered
                    && !state.IsSource && readingText.IsChecked != true,
                state.ReportStatus);
        }
        var renderedControls = content.Kind == DetailContentKind.StaticHtml
            ? StaticHtmlDocumentRenderer.CreateControls(result)
            : MarkdownDocumentRenderer.CreateControls(result, selectable: false, documentInteraction, finalInteraction);
        foreach (var control in renderedControls)
        {
            var text = control is NativeCodeBlock code ? code.Reader : control as TextBlock;
            if (typographyHost is not null && text is not null)
            {
                NativeReaderTypography.Bind(text, typographyHost);
            }
            if (typographyHost is not null && control is NativeTableControl table)
            {
                foreach (var cell in table.Readers)
                { NativeReaderTypography.Bind(cell, typographyHost); }
            }
            renderedDocument.Children.Add(control);
        }
        if (typographyHost is not null) { NativeReaderTypography.Bind(reader, typographyHost); }
        if (typographyHost is not null) { NativeReaderTypography.Bind(findSpan, typographyHost); }
        messageDetails = content.ConversationMessage is not null || content.Origin == DetailContentOrigin.FinalizedResponse;
        Required<TextBlock>("DetailTitle").Text = content.Title;
        var provenance = Required<TextBlock>("ProvenanceLabel");
        provenance.Text = messageDetails ? content.Provenance
            : $"Origin: {content.Origin} · Sensitivity: {content.Sensitivity} · {content.Provenance}";
        if (content.ConversationMessage is { } message)
        {
            var submitted = LocalTimeDisplay.Format(message.SubmittedAt);
            Required<TextBlock>("DetailTitle").Text += content.Origin == DetailContentOrigin.RetainedConversation
                ? $" · {submitted}" : $" · Requested {submitted}";
            if (content.Origin is DetailContentOrigin.RetainedConversation or DetailContentOrigin.RetainedAssistant)
            {
                provenance.IsVisible = content.Origin == DetailContentOrigin.RetainedAssistant && message.IsOnDeviceAnswer;
                provenance.Text = provenance.IsVisible ? ConversationResponse.OnDeviceAnswerNotice : null;
            }
            var host = Required<TextBlock>("ConversationHostLabel");
            host.IsVisible = true;
            host.Text = state.HostText;
            var assistant = Required<TextBlock>("ConversationAssistantLabel");
            assistant.IsVisible = content.Origin is not (DetailContentOrigin.RetainedAssistant or DetailContentOrigin.RetainedAnswerContext)
                && message.AssistantResponse is not null;
            assistant.Text = !assistant.IsVisible ? string.Empty
                : "Saved assistant answer\n" + (message.IsOnDeviceAnswer ? ConversationResponse.OnDeviceAnswerNotice + "\n" : "")
                    + state.AssistantText;
            Required<CheckBox>("FindHostToggle").IsVisible = true;
        }
        if (messageDetails)
        {
            Required<StackPanel>("CopyActions").IsVisible = false;
            Required<Button>("CopySource").IsEnabled = false;
            Required<Button>("CopyAll").IsEnabled = false;
            Required<Button>("CopySelection").IsEnabled = false;
        }
        renderStatus = result.Status;
        var displayInfo = Required<NamedTextBlock>("RendererStatus");
        displayInfo.IsVisible = result.IsFallback || !messageDetails;
        displayInfo.Text = displayInfo.IsVisible ? renderStatus : null;
        disclosure.IsVisible = !messageDetails && content.Sensitivity == DetailSensitivity.DisclosureConfirmationRequired;
        var singleView = messageDetails && (result.IsFallback || content.Kind == DetailContentKind.PlainText
            && string.Equals(content.Source, result.SemanticText, StringComparison.Ordinal));
        source.IsVisible = readingText.IsVisible = !singleView;
        source.IsCheckedChanged += (_, _) =>
        {
            pendingReadingPosition = null;
            reader.ClearSelection();
            state.SetSource(source.IsChecked == true);
        };
        readingText.IsCheckedChanged += (_, _) => { pendingReadingPosition = null; Refresh(); };
        wrapText.IsCheckedChanged += (_, _) =>
        {
            pendingReadingPosition = null;
            if (cleared || state.Content is null) { RequestClose(); return; }
            reader.TextWrapping = wrapText.IsChecked == true
                ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap;
            if (cleared || state.Content is null) { RequestClose(); return; }
            ScrollViewer.SetHorizontalScrollBarVisibility(reader, wrapText.IsChecked == true
                ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        };
        Required<Button>("PreviousMatch").Click += (_, _) => Find(SnapshotFindDirection.Previous);
        Required<Button>("NextMatch").Click += (_, _) => Find(SnapshotFindDirection.Next);
        Required<Button>("FirstMatch").Click += (_, _) => Find(SnapshotFindDirection.First);
        Required<Button>("CancelFind").Click += (_, _) => CancelLiteralFind(false);
        Required<Button>("ClearFind").Click += (_, _) => CancelLiteralFind(true);
        SearchClear.Attach(search, "Clear Find query and match", () => CancelLiteralFind(true));
        Required<Button>("RevealMatch").Click += (_, _) => RevealLiteralMatch();
        Required<CheckBox>("FindHostToggle").IsCheckedChanged += (_, _) =>
            state.SetFindHost(Required<CheckBox>("FindHostToggle").IsChecked == true);
        search.PropertyChanged += (_, args) =>
        {
            if (cleared || args.Property != TextBox.TextProperty) { return; }
            if (!string.IsNullOrEmpty(search.Text)) { panel.ShowFind(); }
            state.EditFindQuery(search.Text ?? string.Empty);
        };
        if (typographyHost is not null)
        {
            typographyHost.BindLiteralFindVoice(this, new LiteralFindVoiceTarget(
                () => !cleared && state.FindAvailable && IsEffectivelyVisible && IsKeyboardFocusWithin
                    && TopLevel.GetTopLevel(this) is Window { IsActive: true },
                (command, admitted) =>
                {
                    if (!admitted()) { return Task.FromResult(false); }
                    if (command.Action == LiteralFindVoiceCommand.Operation.Clear) { CancelLiteralFind(true); }
                    else
                    {
                        if (command.Action == LiteralFindVoiceCommand.Operation.First) { search.Text = command.Literal; }
                        if (!admitted()) { return Task.FromResult(false); }
                        Find(command.Action switch
                        {
                            LiteralFindVoiceCommand.Operation.First => SnapshotFindDirection.First,
                            LiteralFindVoiceCommand.Operation.Next => SnapshotFindDirection.Next,
                            _ => SnapshotFindDirection.Previous,
                        });
                    }
                    return Task.FromResult(admitted());
                }));
            DetachedFromVisualTree += (_, _) => typographyHost.UnbindLiteralFindVoice(this);
        }
        var close = Required<Button>("CloseDetail");
        close.IsVisible = showCloseButton;
        if (showCloseButton) { close.Click += (_, _) => RequestClose(); }
        Required<Button>("CloseFindBar").Click += (_, _) => panel.CloseBars();
        panel.FindClosed += (_, _) => { if (!cleared && state.Content is not null) { state.CancelFind(false); } };
        Required<Button>("CopyAll").Click += OnCopyRequested;
        Required<Button>("CopySource").Click += OnCopySourceRequested;
        Required<Button>("CopySelection").Click += OnCopySelectionRequested;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, _) => pendingReadingPosition = null, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, (_, _) => pendingReadingPosition = null, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Also intercept programmatic/accessibility TextBox.Copy and platform context commands.
        reader.CopyingToClipboard += BlockAutomaticCopy;
        search.CopyingToClipboard += BlockAutomaticCopy;
        reader.CuttingToClipboard += BlockAutomaticCopy;
        search.CuttingToClipboard += BlockAutomaticCopy;
        reader.PastingFromClipboard += BlockClipboardRead;
        search.PastingFromClipboard += BlockClipboardRead;
        reader.AddHandler(ContextRequestedEvent, BlockContextMenu, RoutingStrategies.Tunnel);
        search.AddHandler(ContextRequestedEvent, BlockContextMenu, RoutingStrategies.Tunnel);
        AttachMermaid(content, mermaidRenderer);
        state.PropertyChanged += OnStateChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            documentInteraction?.Retire();
            finalBrowserReview?.Close();
            finalInteraction?.Retire();
        };
        Refresh();
    }

    internal void FocusReader()
    {
        if (reader.IsVisible) { reader.Focus(); }
        else { renderedViewport.Focus(); }
    }

    internal void BindDetailCopyVoice(MainViewModel host,
        Func<int?, int, DetailCopyRepresentation, DetailCopyMetadata?> inspect,
        Func<int?, int, DetailCopyRepresentation, Func<bool>, Task<DetailCopyResult>> copy)
    {
        long revision = 0;
        void Invalidate()
        {
            revision++;
            host.InvalidateDetailCopyVoice();
        }
        bool Focused() => !cleared && IsEffectivelyVisible && IsKeyboardFocusWithin
            && TopLevel.GetTopLevel(this) is Window { IsActive: true };
        DetailCopyVoiceReview? Capture(DetailCopyVoiceCommand.Operation operation)
        {
            if (!Focused() || operation is not (DetailCopyVoiceCommand.Operation.All
                or DetailCopyVoiceCommand.Operation.Source or DetailCopyVoiceCommand.Operation.Selection))
            { return null; }
            var selection = operation == DetailCopyVoiceCommand.Operation.Selection;
            if (selection && !reader.IsVisible)
            {
                state.ReportStatus("Use Plain text or Original text to select a range before copying.");
                return null;
            }
            int? start = selection ? Math.Min(reader.SelectionStart, reader.SelectionEnd) : null;
            var length = selection ? Math.Abs(reader.SelectionEnd - reader.SelectionStart) : 0;
            var representation = operation == DetailCopyVoiceCommand.Operation.Source
                ? DetailCopyRepresentation.ExactSource : DetailCopyRepresentation.ActiveView;
            var metadata = inspect(start, length, representation);
            if (metadata is null) { return null; }
            var captured = revision;
            var generation = state.Generation;
            bool Current() => Focused() && revision == captured && generation == state.Generation && state.Content is not null;
            return new(operation, metadata, Current, admitted => copy(start, length, representation, () => Current() && admitted()));
        }
        void Changed(object? sender, PropertyChangedEventArgs args) => Invalidate();
        void SelectionChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == TextBox.SelectionStartProperty || args.Property == TextBox.SelectionEndProperty
                || args.Property == IsVisibleProperty) { Invalidate(); }
        }
        state.PropertyChanged += Changed;
        reader.PropertyChanged += SelectionChanged;
        Window? window = null;
        void Deactivated(object? sender, EventArgs args) => Invalidate();
        AttachedToVisualTree += (_, _) =>
        {
            window = TopLevel.GetTopLevel(this) as Window;
            if (window is not null) { window.Deactivated += Deactivated; }
        };
        AddHandler(LostFocusEvent, (_, _) => Invalidate(), RoutingStrategies.Bubble, handledEventsToo: true);
        readingText.IsCheckedChanged += (_, _) => Invalidate();
        host.BindDetailCopyVoice(this, new DetailCopyVoiceTarget(Focused, Capture));
        DetachedFromVisualTree += (_, _) =>
        {
            state.PropertyChanged -= Changed;
            reader.PropertyChanged -= SelectionChanged;
            if (window is not null) { window.Deactivated -= Deactivated; }
            host.UnbindDetailCopyVoice(this);
        };
    }

    private sealed class DetailCopyVoiceTarget(Func<bool> current,
        Func<DetailCopyVoiceCommand.Operation, DetailCopyVoiceReview?> capture) : IDetailCopyVoiceTarget
    {
        public bool IsCurrent => current();
        public DetailCopyVoiceReview? Capture(DetailCopyVoiceCommand.Operation operation) => capture(operation);
    }
    internal Task PendingNavigation => finalInteraction?.Pending ?? Task.CompletedTask;
    internal DetailReadingPosition CaptureReadingPosition() => pendingReadingPosition ?? new(source.IsChecked == true, readingText.IsChecked == true,
        wrapText.IsChecked == true, renderedViewport.Offset,
        reader.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.Offset ?? default, reader.CaretIndex);

    internal void RestoreReadingPosition(DetailReadingPosition position)
    {
        var content = state.Content;
        if (cleared || content is null) { return; }
        source.IsChecked = position.Source;
        readingText.IsChecked = position.Continuous;
        wrapText.IsChecked = position.WrapText;
        reader.CaretIndex = Math.Min(position.Caret, reader.Text?.Length ?? 0);
        UpdateLayout();
        if (cleared || !ReferenceEquals(state.Content, content)) { return; }
        RestoreOffsets(position);
        pendingReadingPosition = position;
        // TextPresenter can defer its initial caret reveal until AfterRender.
        Dispatcher.UIThread.Post(() =>
        {
            if (cleared || !ReferenceEquals(pendingReadingPosition, position)
                || !ReferenceEquals(state.Content, content)) { return; }
            pendingReadingPosition = null;
            RestoreOffsets(position);
        }, DispatcherPriority.Loaded);
    }

    private void RestoreOffsets(DetailReadingPosition position)
    {
        renderedViewport.Offset = position.RenderedOffset;
        if (reader.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } viewport)
        { viewport.Offset = position.TextOffset; }
    }

    private void RequestClose()
    {
        ClearPresentation();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private T Required<T>(string name) where T : Control =>
        this.FindControl<T>(name) ?? throw new InvalidOperationException("A native detail control is unavailable.");

    private void OnStateChanged(object? sender, PropertyChangedEventArgs eventArgs) => Refresh();

    private void Refresh()
    {
        if (state.Content is null || finalInteraction is not null && !finalInteraction.CanReadCode) { RequestClose(); return; }
        if (revealedMatch is { } revealed
            && (state.FindHost || state.MatchStart != revealed.Start || state.MatchLength != revealed.Length))
        {
            if (reader.SelectionStart == revealed.Start && reader.SelectionEnd == revealed.Start + revealed.Length)
            {
                reader.SelectionStart = reader.SelectionEnd;
            }
            revealedMatch = null;
        }
        if (!string.Equals(reader.Text, state.ActiveText, StringComparison.Ordinal))
        {
            reader.SelectionStart = 0;
            reader.SelectionEnd = 0;
            reader.Text = state.ActiveText;
        }
        if (!string.Equals(search.Text ?? string.Empty, state.SearchQuery, StringComparison.Ordinal)) { search.Text = state.SearchQuery; }
        findSpan.Text = state.MatchStart < 0 ? null : state.FindText.Substring(state.MatchStart, state.MatchLength);
        findSpan.IsVisible = state.MatchStart >= 0;
        var hasQuery = state.SearchQuery.Length > 0;
        Required<WrapPanel>("FindActions").IsVisible = hasQuery;
        Required<TextBlock>("FindHint").IsVisible = hasQuery && state.MatchCount is null;
        var summary = Required<NamedTextBlock>("FindSummary");
        summary.Text = state.FindSummary;
        summary.IsVisible = state.MatchCount is not null;
        Required<Button>("NextMatch").IsEnabled = state.CanNavigateFind;
        Required<Button>("PreviousMatch").IsEnabled = state.CanNavigateFind;
        var reveal = Required<Button>("RevealMatch");
        reveal.IsEnabled = state.FindAvailable && !state.FindHost && state.MatchStart >= 0;
        Required<Button>("CancelFind").IsVisible = state.MatchCount is not null;
        var structured = source.IsVisible && !state.IsSource && readingText.IsChecked != true
            && state.RenderState == DetailRenderState.Rendered;
        if (structured && reader.IsVisible)
        {
            revealedMatch = null;
            reader.ClearSelection();
        }
        renderedViewport.IsVisible = structured;
        reader.IsVisible = !structured;
        wrapText.IsVisible = !structured;
        UpdatePanelChrome();
        var feedback = Required<NamedTextBlock>("RenderStatus");
        feedback.IsVisible = !string.Equals(state.Status, renderStatus, StringComparison.Ordinal);
        feedback.Text = feedback.IsVisible ? state.Status : null;
    }

    private void CancelLiteralFind(bool clearQuery)
    {
        if (cleared || state.Content is null) { RequestClose(); return; }
        state.CancelFind(clearQuery);
        search.Focus();
    }

    private void Find(SnapshotFindDirection direction)
    {
        if (cleared || state.Content is null) { RequestClose(); return; }
        panel.ShowFind();
        var generation = state.Generation;
        if (state.Find(search.Text ?? string.Empty, direction))
        {
            UpdateLayout();
            if (!state.FindAvailable || generation != state.Generation) { RequestClose(); return; }
            findSpan.BringIntoView();
            if (!state.FindAvailable || generation != state.Generation) { RequestClose(); return; }
            if (!findSpan.Focus())
            {
                state.CancelFind();
                state.ReportStatus("Literal Find focus unavailable; no match was selected and focus was not moved.");
            }
            if (!state.FindAvailable || generation != state.Generation) { RequestClose(); }
        }
    }

    private void RevealLiteralMatch()
    {
        if (cleared || !state.FindAvailable) { RequestClose(); return; }
        if (state.FindHost || state.MatchStart < 0)
        {
            state.ReportStatus("Choose a match in the message to show it in the reader. Request status matches stay in the status note.");
            return;
        }
        var generation = state.Generation;
        var start = state.MatchStart;
        var length = state.MatchLength;
        var text = state.ActiveText;
        var query = state.SearchQuery;
        bool IsCurrent() => !cleared && state.FindAvailable && generation == state.Generation
            && !state.FindHost && state.MatchStart == start && state.MatchLength == length
            && string.Equals(state.ActiveText, text, StringComparison.Ordinal)
            && string.Equals(state.SearchQuery, query, StringComparison.Ordinal)
            && TopLevel.GetTopLevel(this) is not null && IsEffectivelyVisible;

        if (!reader.IsVisible) { readingText.IsChecked = true; }
        UpdateLayout();
        if (IsCurrent())
        {
            reader.CaretIndex = start + length;
            if (IsCurrent())
            {
                reader.SelectionStart = start;
                if (IsCurrent())
                {
                    reader.SelectionEnd = start + length;
                    if (IsCurrent() && reader.Focus() && IsCurrent())
                    {
                        revealedMatch = new(start, length);
                        state.ReportStatus("Selected the exact text match in the current reader. No source was read or copied.");
                        return;
                    }
                }
            }
        }
        revealedMatch = null;
        reader.SelectionStart = 0;
        reader.SelectionEnd = 0;
        if (cleared || state.Content is null) { RequestClose(); return; }
        state.ReportStatus("Literal match reveal unavailable: the match, reader or focus changed; no selection claimed. Choose Find again.");
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; CopyAsync reports failures without claiming a clipboard write.")]
    private async void OnCopyRequested(object? sender, RoutedEventArgs eventArgs)
    {
        await CopyAsync();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; CopyAsync reports failures without claiming a clipboard write.")]
    private async void OnCopySourceRequested(object? sender, RoutedEventArgs eventArgs) =>
        await CopyAsync(representation: DetailCopyRepresentation.ExactSource);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; CopyAsync reports failures without claiming a clipboard write.")]
    private async void OnCopySelectionRequested(object? sender, RoutedEventArgs eventArgs) =>
        await CopyAsync(selection: true);

    private async Task CopyAsync(bool selection = false,
        DetailCopyRepresentation representation = DetailCopyRepresentation.ActiveView)
    {
        try
        {
            if (cleared) { return; }
            if (selection)
            {
                if (!reader.IsVisible)
                {
                    state.ReportStatus("Use Plain text or Original text to select a range before copying.");
                    return;
                }
                var start = Math.Min(reader.SelectionStart, reader.SelectionEnd);
                var length = Math.Abs(reader.SelectionEnd - reader.SelectionStart);
                await copySource(disclosure.IsChecked == true, start, length);
            }
            else
            {
                await copySource(disclosure.IsChecked == true, null, 0, representation);
            }
            disclosure.IsChecked = false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            state.ReportStatus("The clipboard copy failed or could not be confirmed. Check the clipboard before copying again; no successful write is confirmed.");
        }
    }

    internal void OnKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        pendingReadingPosition = null;
        if (eventArgs.KeyModifiers == KeyModifiers.None && eventArgs.Key is Key.Up or Key.Down
            && eventArgs.Source is ScrollViewer viewport
            && (ReferenceEquals(viewport, Required<ScrollViewer>("ProvenanceViewport"))
                || ReferenceEquals(viewport, Required<ScrollViewer>("ActionsViewport"))))
        {
            eventArgs.Handled = true;
            if (cleared || state.Content is null) { RequestClose(); return; }
            if (eventArgs.Key == Key.Up) { viewport.LineUp(); }
            else { viewport.LineDown(); }
            return;
        }
        if (eventArgs.Key == Key.H && eventArgs.KeyModifiers == KeyModifiers.Alt
            && documentInteraction?.HasHeadingIndex == true)
        {
            eventArgs.Handled = true;
            documentInteraction.FocusHeadingIndex();
            return;
        }
        if (eventArgs.Key == Key.Enter && ReferenceEquals(eventArgs.Source, search))
        {
            eventArgs.Handled = true;
            Find(SnapshotFindDirection.First);
            return;
        }
        var action = DetailKeyboardNavigation.Resolve(eventArgs.Key, eventArgs.KeyModifiers);
        if (action == DetailKeyboardNavigation.Action.None) { return; }
        if (cleared || state.Content is null) { eventArgs.Handled = true; RequestClose(); return; }
        if (action == DetailKeyboardNavigation.Action.SelectContent
            && eventArgs.Source is TextBox textBox
            && (ReferenceEquals(textBox, search)
                || textBox.GetVisualAncestors().OfType<NativeCodeBlock>().Any())) { return; }
        eventArgs.Handled = true;
        switch (action)
        {
            case DetailKeyboardNavigation.Action.CopySelection:
                if (reader.IsFocused) { OnCopySelectionRequested(sender, eventArgs); }
                else { state.ReportStatus("Focus the continuous content reader and select text before copying."); }
                break;
            case DetailKeyboardNavigation.Action.BlockCut:
                state.ReportStatus(messageDetails ? "You can’t cut or copy text from message details."
                    : "This passive reader cannot cut content; use Copy selection.");
                break;
            case DetailKeyboardNavigation.Action.BlockPaste: BlockClipboardRead(sender, eventArgs); break;
            case DetailKeyboardNavigation.Action.SelectContent:
                readingText.IsChecked = true;
                reader.Focus();
                reader.SelectAll();
                break;
            case DetailKeyboardNavigation.Action.FocusSearch:
                if (state.FindAvailable) { panel.OpenFind(search); }
                else { RequestClose(); }
                break;
            // Single-view Details have no source switch, so the shortcut leaves Find and the selection alone.
            case DetailKeyboardNavigation.Action.ToggleSource:
                if (source.IsVisible) { source.IsChecked = source.IsChecked != true; }
                break;
            case DetailKeyboardNavigation.Action.PreviousMatch: Find(SnapshotFindDirection.Previous); break;
            case DetailKeyboardNavigation.Action.NextMatch: Find(SnapshotFindDirection.Next); break;
            // Escape closes an open Find bar first, then closes or hides Details.
            case DetailKeyboardNavigation.Action.Close:
                if (!panel.CloseBars()) { RequestClose(); }
                break;
        }
    }

    private void BlockAutomaticCopy(object? sender, RoutedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        state.ReportStatus(messageDetails ? "You can’t copy text from message details."
            : "Automatic copy is disabled. Use native Copy all, Copy selection or Copy original text with the disclosure gate.");
    }

    private void BlockClipboardRead(object? sender, RoutedEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        state.ReportStatus("Clipboard reads/paste are disabled in passive details. Type a search query instead.");
    }

    private static void BlockContextMenu(object? sender, ContextRequestedEventArgs eventArgs) =>
        eventArgs.Handled = true;

    internal void ClearPresentation()
    {
        if (cleared) { return; }
        cleared = true;
        pendingReadingPosition = null;
        documentInteraction?.Retire();
        finalBrowserReview?.Close();
        finalInteraction?.Retire();
        RetireMermaid();
        state.PropertyChanged -= OnStateChanged;
        state.Close();
        reader.SelectionStart = 0;
        reader.SelectionEnd = 0;
        revealedMatch = null;
        reader.Text = string.Empty;
        wrapText.IsEnabled = false;
        NativeStrikethroughText.Retire(renderedDocument.Children);
        foreach (var code in renderedDocument.GetVisualDescendants().OfType<NativeCodeBlock>().ToArray()) { code.Retire(); }
        renderedDocument.Children.Clear();
        search.Text = string.Empty;
        findSpan.Text = null;
        findSpan.IsVisible = false;
        Required<Button>("RevealMatch").IsEnabled = false;
        disclosure.IsChecked = false;
        foreach (var name in new[] { "DetailTitle", "ProvenanceLabel", "ConversationHostLabel", "ConversationAssistantLabel", "RendererStatus", "RenderStatus", "FindSummary" })
        {
            Required<TextBlock>(name).Text = string.Empty;
        }
        DataContext = null;
    }
}
