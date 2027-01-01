using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Controls;
using Kora.Core.Context;

namespace Kora;

// Find in the source box: an exact, case-sensitive search of the text shown, which never edits it.
internal sealed partial class CustomizationView
{
    internal readonly TextBox BufferFindQuery = new()
    {
        AcceptsReturn = false, IsUndoEnabled = false, ContextMenu = null, Width = 220,
        PlaceholderText = "Find in this file (Ctrl+F)",
    };
    internal readonly Button BufferFindFirst = new() { Content = "Find" };
    internal readonly Button BufferFindNext = new() { Content = "Next", IsEnabled = false };
    internal readonly Button BufferFindPrevious = new() { Content = "Previous", IsEnabled = false };
    internal readonly Button BufferFindClear = new() { Content = "Clear" };
    internal readonly NamedTextBlock BufferFindOutcome = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly StackPanel bufferFindPanel = new() { Spacing = 4 };
    private readonly WrapPanel bufferFindToolbar = new() { Orientation = Orientation.Horizontal };
    private readonly DispatcherTimer bufferFindTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private Func<Func<bool>?>? captureBufferFind;
    private Func<bool>? bufferFindCurrent;
    private SnapshotLiteralSpan? bufferFindCursor;
    private SnapshotLiteralSpan? bufferFindSelection;
    private string? bufferFindSelectionText;
    private long bufferFindGeneration;
    private bool applyingBufferFindSelection;
    private bool bufferFindDisposed;
    private Kora.Application.ViewModels.MainViewModel? bufferFindVoiceHost;

    private StackPanel CreateBufferFind()
    {
        AutomationProperties.SetName(BufferFindQuery, "Find in this file. Matches exact text, including capital letters. "
            + $"At most {LocalFileRetrievalPolicy.MaximumQueryCharacters} characters on one line.");
        AutomationProperties.SetName(BufferFindOutcome, "Find result");
        AutomationProperties.SetHelpText(BufferFindQuery, "Enter finds the first match, F3 the next, Shift+F3 the previous and Escape clears Find.");
        bufferFindToolbar.Children.Add(BufferFindQuery);
        foreach (var button in new[] { BufferFindFirst, BufferFindNext, BufferFindPrevious, BufferFindClear })
        {
            button.Margin = new(3);
            AutomationProperties.SetName(button, button.Content + " in this file");
            bufferFindToolbar.Children.Add(button);
            button.DetachedFromVisualTree += OnBufferFindDetached;
        }
        bufferFindPanel.Children.Add(bufferFindToolbar);
        bufferFindPanel.Children.Add(BufferFindOutcome);
        BufferFindFirst.Click += OnBufferFindFirst;
        BufferFindNext.Click += OnBufferFindNext;
        BufferFindPrevious.Click += OnBufferFindPrevious;
        BufferFindClear.Click += OnBufferFindClear;
        BufferFindQuery.PropertyChanged += OnBufferFindQueryChanged;
        SearchClear.Attach(BufferFindQuery, "Clear Find in this file");
        BufferFindQuery.AddHandler(TextBox.CopyingToClipboardEvent, BlockBufferFindTransfer);
        BufferFindQuery.AddHandler(TextBox.CuttingToClipboardEvent, BlockBufferFindTransfer);
        BufferFindQuery.AddHandler(TextBox.PastingFromClipboardEvent, BlockBufferFindTransfer);
        BufferFindQuery.AddHandler(ContextRequestedEvent, BlockBufferFindContext, RoutingStrategies.Tunnel);
        BufferFindQuery.AddHandler(KeyDownEvent, BlockBufferFindTransferKeys, RoutingStrategies.Tunnel);
        Editor.PropertyChanged += OnBufferFindSourceChanged;
        Kinds.SelectionChanged += OnBufferFindIdentitySelectionChanged;
        Files.SelectionChanged += OnBufferFindIdentitySelectionChanged;
        Editor.DetachedFromVisualTree += OnBufferFindDetached;
        BufferFindQuery.DetachedFromVisualTree += OnBufferFindDetached;
        BufferFindOutcome.DetachedFromVisualTree += OnBufferFindDetached;
        AddHandler(KeyDownEvent, OnBufferFindKeyDown, RoutingStrategies.Tunnel);
        bufferFindTimer.Tick += OnBufferFindTick;
        Closing += (_, _) => RetireBufferFind(clearQuery: true);
        PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty && !IsVisible) { RetireBufferFind(clearQuery: true); }
        };
        Closed += (_, _) => DisposeBufferFind();
        return bufferFindPanel;
    }

    internal void BindBufferFind(Func<Func<bool>?> capture, Kora.Application.ViewModels.MainViewModel? host = null)
    {
        captureBufferFind = capture;
        bufferFindVoiceHost = host;
        host?.BindLiteralFindVoice(this, new Kora.Application.Presentation.LiteralFindVoiceTarget(
            () => !bufferFindDisposed && IsNativePresented && IsEffectivelyVisible && IsKeyboardFocusWithin
                && capture()?.Invoke() == true,
            (command, admitted) =>
            {
                if (!admitted()) { return Task.FromResult(false); }
                if (command.Action == LiteralFindVoiceCommand.Operation.Clear) { RetireBufferFind(clearQuery: true); }
                else
                {
                    if (command.Action == LiteralFindVoiceCommand.Operation.First) { BufferFindQuery.Text = command.Literal; }
                    documentPanel.ShowFind();
                    var original = captureBufferFind;
                    var applying = true;
                    captureBufferFind = () =>
                    {
                        var guard = original?.Invoke();
                        return guard is null ? null : () => guard() && (!applying || admitted());
                    };
                    try
                    {
                        FindBuffer(command.Action switch
                        {
                            LiteralFindVoiceCommand.Operation.First => SnapshotFindDirection.First,
                            LiteralFindVoiceCommand.Operation.Next => SnapshotFindDirection.Next,
                            _ => SnapshotFindDirection.Previous,
                        });
                    }
                    finally { applying = false; captureBufferFind = original; }
                }
                return Task.FromResult(admitted());
            }));
    }

    private void OnBufferFindTick(object? sender, EventArgs args)
    {
        if (bufferFindCurrent?.Invoke() != true) { RetireBufferFind(clearQuery: true); }
    }

    private void OnBufferFindQueryChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty) { RetireBufferFind(); }
    }

    private void OnBufferFindSourceChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty) { RetireBufferFind(); }
        else if (!applyingBufferFindSelection && bufferFindSelection is not null
            && (args.Property == TextBox.SelectionStartProperty || args.Property == TextBox.SelectionEndProperty))
        {
            // A user's selection is not Find-owned and must not be collapsed by retirement.
            bufferFindSelection = null;
            bufferFindSelectionText = null;
            RetireBufferFind();
        }
    }

    private void OnBufferFindIdentitySelectionChanged(object? sender, SelectionChangedEventArgs args) =>
        RetireBufferFind(clearQuery: true);
    private void OnBufferFindDetached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        if (sender is Visual control && !control.GetVisualAncestors().Contains(this)) { DisposeBufferFind(); }
        else { RetireBufferFind(clearQuery: true); }
    }
    private void OnBufferFindFirst(object? sender, RoutedEventArgs args) => FindBuffer(SnapshotFindDirection.First);
    private void OnBufferFindNext(object? sender, RoutedEventArgs args) => FindBuffer(SnapshotFindDirection.Next);
    private void OnBufferFindPrevious(object? sender, RoutedEventArgs args) => FindBuffer(SnapshotFindDirection.Previous);
    private void OnBufferFindClear(object? sender, RoutedEventArgs args) => RetireBufferFind(clearQuery: true);

    private void OnBufferFindKeyDown(object? sender, KeyEventArgs args)
    {
        if (!bufferFindPanel.IsVisible || !Editor.IsVisible) { return; }
        var findControl = args.Source is Visual source && bufferFindToolbar.IsVisualAncestorOf(source);
        if (args.Key == Key.Escape && findControl)
        {
            args.Handled = true;
            RetireBufferFind(clearQuery: true);
            documentPanel.CloseFind();
            var admission = captureBufferFind?.Invoke();
            if (admission is null) { return; }
            var generation = bufferFindGeneration;
            var focused = Editor.Focus();
            if (generation != bufferFindGeneration) { return; }
            if (!admission()) { RetireBufferFind(clearQuery: true); return; }
            if (!focused) { BufferFindOutcome.Text = "Couldn't return to the file. Press Tab to reach it."; }
            return;
        }
        if (args.Key == Key.F && args.KeyModifiers == KeyModifiers.Control)
        {
            args.Handled = true;
            if (!EnsureBufferFind()) { return; }
            documentPanel.ShowFind();
            UpdateLayout();
            var generation = bufferFindGeneration;
            var focused = BufferFindQuery.Focus();
            if (generation != bufferFindGeneration) { return; }
            if (bufferFindCurrent?.Invoke() != true) { RetireBufferFind(clearQuery: true); return; }
            if (!focused)
            { RetireBufferFind(); BufferFindOutcome.Text = "Couldn't move to the Find box. Press Tab to reach it."; }
            return;
        }
        if (args.Key == Key.F3 && args.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            args.Handled = true;
            FindBuffer(args.KeyModifiers == KeyModifiers.Shift ? SnapshotFindDirection.Previous : SnapshotFindDirection.Next);
        }
        else if (args.Key == Key.Enter && ReferenceEquals(args.Source, BufferFindQuery) && args.KeyModifiers == KeyModifiers.None)
        { args.Handled = true; FindBuffer(SnapshotFindDirection.First); }
    }

    private bool EnsureBufferFind()
    {
        if (bufferFindDisposed) { return false; }
        if (bufferFindCurrent is not null && bufferFindCurrent()) { return true; }
        RetireBufferFind(clearQuery: bufferFindCurrent is not null);
        bufferFindCurrent = captureBufferFind?.Invoke();
        if (bufferFindCurrent is null)
        {
            RetireBufferFind(clearQuery: true);
            BufferFindOutcome.Text = "Find isn't available right now. Select an item to search its file.";
            return false;
        }
        bufferFindTimer.Start();
        return true;
    }

    private void FindBuffer(SnapshotFindDirection direction)
    {
        if (!EnsureBufferFind()) { return; }
        var text = Editor.Text ?? string.Empty;
        var query = BufferFindQuery.Text ?? string.Empty;
        var cursor = bufferFindCursor;
        var generation = ++bufferFindGeneration;
        bool Current()
        {
            if (bufferFindCurrent?.Invoke() == true && generation == bufferFindGeneration && !bufferFindDisposed) { return true; }
            if (generation == bufferFindGeneration) { RetireBufferFind(clearQuery: true); }
            return false;
        }
        ReleaseBufferFindSelection();
        if (!Current()) { return; }
        BufferFindOutcome.Text = null;
        BufferFindNext.IsEnabled = BufferFindPrevious.IsEnabled = false;
        if (!SnapshotLiteralFind.IsValidQuery(query))
        {
            bufferFindCursor = null;
            BufferFindOutcome.Text = "Enter some text to find, on one line.";
            return;
        }
        if (direction != SnapshotFindDirection.First && cursor is null)
        {
            BufferFindOutcome.Text = "Choose Find first.";
            return;
        }
        var found = SnapshotLiteralFind.FindCounted(text, query, direction, cursor);
        if (!Current()) { return; }
        bufferFindCursor = found.Match ?? (direction == SnapshotFindDirection.First ? null : cursor);
        BufferFindNext.IsEnabled = BufferFindPrevious.IsEnabled = bufferFindCursor is not null;
        BufferFindOutcome.Text = found.Match is not null
            ? $"Match {found.Ordinal} of {found.Count}."
            : found.Count == 0 ? "No matches."
                : $"No more matches {(direction == SnapshotFindDirection.Next ? "after" : "before")} match {found.Ordinal} of {found.Count}.";
        if (found.Match is not { } span) { return; }
        bufferFindSelection = span;
        bufferFindSelectionText = text;
        applyingBufferFindSelection = true;
        try
        {
            Editor.CaretIndex = span.Start + span.Length;
            if (!Current()) { return; }
            Editor.ClearSelection();
            if (!Current()) { return; }
            Editor.SelectionStart = span.Start;
            if (!Current()) { return; }
            Editor.SelectionEnd = span.Start + span.Length;
            if (!Current()) { return; }
            var focused = Editor.Focus();
            if (!Current()) { return; }
            if (!focused || Editor.SelectionStart != span.Start || Editor.SelectionEnd != span.Start + span.Length)
            {
                RetireBufferFind();
                BufferFindOutcome.Text = "Couldn't select the match. Press Tab to reach the file, then choose Find again.";
            }
        }
        finally { applyingBufferFindSelection = false; }
    }

    private void ReleaseBufferFindSelection()
    {
        var span = bufferFindSelection;
        var text = bufferFindSelectionText;
        bufferFindSelection = null;
        bufferFindSelectionText = null;
        if (span is not null && string.Equals(Editor.Text, text, StringComparison.Ordinal)
            && Editor.SelectionStart == span.Start && Editor.SelectionEnd == span.Start + span.Length)
        { Editor.ClearSelection(); }
    }

    internal void RetireBufferFind(bool clearQuery = false)
    {
        bufferFindGeneration++;
        bufferFindCurrent = null;
        bufferFindCursor = null;
        bufferFindTimer.Stop();
        ReleaseBufferFindSelection();
        BufferFindOutcome.Text = null;
        BufferFindNext.IsEnabled = BufferFindPrevious.IsEnabled = false;
        if (clearQuery) { BufferFindQuery.Text = string.Empty; }
    }

    private static void BlockBufferFindTransfer(object? sender, RoutedEventArgs args) => args.Handled = true;
    private static void BlockBufferFindContext(object? sender, ContextRequestedEventArgs args) => args.Handled = true;
    private static void BlockBufferFindTransferKeys(object? sender, KeyEventArgs args)
    {
        var control = (args.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != KeyModifiers.None;
        var shift = args.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (control && args.Key is Key.C or Key.X or Key.V or Key.Insert
            || shift && args.Key is Key.Insert or Key.Delete or Key.F10 || args.Key == Key.Apps)
        { args.Handled = true; }
    }

    private void DisposeBufferFind()
    {
        if (bufferFindDisposed) { return; }
        bufferFindDisposed = true;
        bufferFindVoiceHost?.UnbindLiteralFindVoice(this);
        bufferFindVoiceHost = null;
        captureBufferFind = null;
        RetireBufferFind(clearQuery: true);
        bufferFindTimer.Tick -= OnBufferFindTick;
        BufferFindFirst.Click -= OnBufferFindFirst;
        BufferFindNext.Click -= OnBufferFindNext;
        BufferFindPrevious.Click -= OnBufferFindPrevious;
        BufferFindClear.Click -= OnBufferFindClear;
        BufferFindQuery.PropertyChanged -= OnBufferFindQueryChanged;
        Editor.PropertyChanged -= OnBufferFindSourceChanged;
        Kinds.SelectionChanged -= OnBufferFindIdentitySelectionChanged;
        Files.SelectionChanged -= OnBufferFindIdentitySelectionChanged;
        Editor.DetachedFromVisualTree -= OnBufferFindDetached;
        BufferFindQuery.DetachedFromVisualTree -= OnBufferFindDetached;
        BufferFindOutcome.DetachedFromVisualTree -= OnBufferFindDetached;
        foreach (var button in new[] { BufferFindFirst, BufferFindNext, BufferFindPrevious, BufferFindClear })
        { button.DetachedFromVisualTree -= OnBufferFindDetached; }
        RemoveHandler(KeyDownEvent, OnBufferFindKeyDown);
        BufferFindQuery.IsEnabled = BufferFindFirst.IsEnabled = BufferFindClear.IsEnabled = false;
    }
}
