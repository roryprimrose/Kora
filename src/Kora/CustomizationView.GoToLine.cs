using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

using Kora.Core.Artifacts;

namespace Kora;

// Go to line in the source box: moves the caret only; it never edits, saves or reads anything else.
internal sealed partial class CustomizationView
{
    internal readonly Button GoToLineButton = new() { Content = "Go to line", Margin = new(3) };
    internal readonly TextBox LineInput = new() { Width = 120, ContextMenu = null, PlaceholderText = "Line number" };
    internal Button LineGo { get; private set; } = new() { Content = "Go", Margin = new(3), IsEnabled = false };
    internal readonly Button LineCancel = new() { Content = "Cancel", Margin = new(3) };
    internal readonly TextBlock LineStatus = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel linePane = new() { Orientation = Orientation.Horizontal, IsVisible = false };
    private Func<Func<bool>?>? captureLineSource;
    private Func<bool>? lineCurrent;
    private OwnedDraftLineIndex? lineIndex;
    private bool lineGesture;
    private long lineEpoch;

    internal bool IsGoToLineOpen => linePane.IsVisible && documentPanel.IsGoToLineOpen;

    internal void BindGoToLine(Func<Func<bool>?> capture) => captureLineSource = capture;

    private void AddGoToLine()
    {
        AutomationProperties.SetName(GoToLineButton, "Go to a line in this file (Ctrl+G)");
        AutomationProperties.SetName(LineInput, "Line number to go to");
        AutomationProperties.SetName(LineGo, "Go to the line");
        AutomationProperties.SetName(LineCancel, "Cancel Go to line");
        AutomationProperties.SetLiveSetting(LineStatus, AutomationLiveSetting.Polite);
        LineInput.AddHandler(TextBox.CopyingToClipboardEvent, BlockLineClipboard, RoutingStrategies.Tunnel | RoutingStrategies.Bubble | RoutingStrategies.Direct);
        LineInput.AddHandler(TextBox.CuttingToClipboardEvent, BlockLineClipboard, RoutingStrategies.Tunnel | RoutingStrategies.Bubble | RoutingStrategies.Direct);
        LineInput.AddHandler(TextBox.PastingFromClipboardEvent, BlockLineClipboard, RoutingStrategies.Tunnel | RoutingStrategies.Bubble | RoutingStrategies.Direct);
        bufferFindToolbar.Children.Add(GoToLineButton);
        linePane.Children.Add(LineInput);
        linePane.Children.Add(LineGo);
        linePane.Children.Add(LineCancel);
        linePane.Children.Add(LineStatus);
        GoToLineButton.Click += (_, _) => BeginGoToLine();
        LineCancel.Click += (_, _) => CancelGoToLine();
        AddHandler(KeyDownEvent, (_, key) =>
        {
            if (key.Key == Key.G && key.KeyModifiers == KeyModifiers.Control && Editor.IsVisible)
            { key.Handled = true; BeginGoToLine(); }
            else if (linePane.IsVisible && key.Key == Key.Escape)
            { key.Handled = true; CancelGoToLine(); Editor.Focus(); }
        }, RoutingStrategies.Tunnel);
        Editor.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.TextProperty || change.Property == TextBox.IsReadOnlyProperty
                || change.Property == IsVisibleProperty || change.Property == IsEnabledProperty)
            { InvalidateGoToLine(); }
        };
        Files.SelectionChanged += (_, _) => InvalidateGoToLine();
        Kinds.SelectionChanged += (_, _) => InvalidateGoToLine();
        Editor.DetachedFromVisualTree += (_, _) => InvalidateGoToLine();
        Closing += (_, _) => InvalidateGoToLine();
    }

    private static void BlockLineClipboard(object? sender, RoutedEventArgs args) => args.Handled = true;

    private void BeginGoToLine()
    {
        if (lineGesture) { return; }
        lineGesture = true;
        try
        {
            CancelGoToLine();
            var epoch = lineEpoch;
            var admitted = captureLineSource?.Invoke();
            var native = CapturePresentation();
            bool Current() => native() && Editor.IsVisible && Editor.IsEnabled
                && lineEpoch == epoch && ReferenceEquals(TopLevel.GetTopLevel(Editor), owner) && admitted?.Invoke() == true;
            if (!Current())
            { Status.Text = "Go to line isn't available right now. Select an item to move around its file."; return; }
            OwnedDraftLineIndex index;
            try { index = new(Editor.Text ?? string.Empty); }
            catch (InvalidDataException) { Status.Text = "Go to line cannot use this file's text. No safe movement is available in this view; inspect the selected file without Go to line."; return; }
            lineCurrent = Current;
            lineIndex = index;
            LineInput.Text = string.Empty;
            LineStatus.Text = $"This file has {index.Count} {(index.Count == 1 ? "line" : "lines")}.";
            var go = new Button { Content = "Go", Margin = new(3) };
            AutomationProperties.SetName(go, "Go to the line");
            go.Click += (_, _) => GoToEnteredLine(epoch);
            linePane.Children.Remove(LineGo);
            linePane.Children.Insert(1, go);
            LineGo = go;
            linePane.IsVisible = true;
            if (!documentPanel.OpenGoToLine())
            { CancelGoToLine(); Status.Text = "Go to line isn't available right now. Select an item to move around its file."; return; }
            UpdateLayout();
            if (!Current() || !LineInput.Focus() || !LineInput.IsFocused || !Current())
            { InvalidateGoToLine(); Status.Text = "Couldn't move to the line number box. Try Go to line again."; }
        }
        finally { lineGesture = false; }
    }

    private void GoToEnteredLine(long epoch)
    {
        if (epoch != lineEpoch)
        { Status.Text = "That Go to line request has ended. Choose Go to line again."; return; }
        if (lineGesture) { return; }
        lineGesture = true;
        try
        {
            var current = lineCurrent;
            var index = lineIndex;
            if (current is null || index is null || !current())
            { InvalidateGoToLine(); Status.Text = "The file changed. Choose Go to line again."; return; }
            if (!index.TryResolve(LineInput.Text ?? string.Empty, out var offset))
            { LineStatus.Text = $"Enter a whole number from 1 to {index.Count}."; return; }
            // Consume before native focus, which can synchronously reenter host/editor code.
            lineCurrent = null;
            lineIndex = null;
            LineGo.IsEnabled = false;
            Editor.UpdateLayout();
            if (!Editor.Focus() || !Editor.IsFocused || !current())
            { Status.Text = "Couldn't move to the file. Choose Go to line again."; return; }
            var presenter = Editor.GetVisualDescendants().OfType<TextPresenter>().SingleOrDefault();
            if (presenter is null || !current())
            { Status.Text = "Couldn't move to the line. Choose Go to line again."; return; }
            Editor.CaretIndex = offset;
            if (!current() || !Editor.IsFocused || Editor.CaretIndex != offset)
            { Status.Text = "Couldn't move to the line. Choose Go to line again."; return; }
            presenter.BringIntoView(presenter.TextLayout.HitTestTextPosition(offset));
            if (!current() || !Editor.IsFocused || Editor.CaretIndex != offset)
            { Status.Text = "The file changed while moving. Choose Go to line again."; return; }
            CancelGoToLine();
        }
        finally { lineGesture = false; }
    }

    internal void InvalidateGoToLine()
    {
        lineEpoch++;
        lineCurrent = null;
        lineIndex = null;
        LineInput.Text = string.Empty;
        LineGo.IsEnabled = false;
        LineStatus.Text = linePane.IsVisible ? "The file changed. Choose Go to line again." : string.Empty;
    }

    private void CancelGoToLine()
    {
        linePane.IsVisible = false;
        documentPanel.CloseGoToLine();
        InvalidateGoToLine();
    }
}
