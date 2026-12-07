using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Kora.Application.Presentation;
using Kora.Core.Diagnostics;
using Kora.Core.Presentation;

namespace Kora;

internal sealed class ExactAnswerExportView : UserControl
{
    internal Window Owner { get; }
    private readonly NativeViewLifetime presentation;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Action clearPrivateText;
    private bool closing;
#pragma warning disable VSTHRD003 // The controller joins this view-owned presentation and then its actual write operation.
    internal Task Closed => closed.Task;
#pragma warning restore VSTHRD003
    internal void RefreshPresentation() => presentation.Refresh();
    internal void FocusSource() => source.Focus();
    private readonly TextBox source;
    private readonly Button confirm;
    private readonly TextBlock status;
    private readonly CancellationTokenSource lifetime;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    internal Task Operation { get; private set; } = Task.CompletedTask;
    internal ExactAnswerExportOutcome? Outcome { get; private set; }
    internal bool IsRetired => lifetime.IsCancellationRequested;

    internal ExactAnswerExportView(Window owner, ExactAnswerExportReview review, Func<bool> admitted,
        Action<string> reportFailure, CancellationToken token)
    {
        Owner = owner;
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        presentation = new(this, owner, () => !closing && admitted());
        presentation.PresentationChanged += (_, _) => { if (!presentation.IsPresented) { Close(); } };
        owner.Closed += OnOwnerClosed;
        source = new TextBox
        {
            Name = "ExportAnswerSource", Text = review.Source.Source, IsReadOnly = true,
            AcceptsReturn = true, IsUndoEnabled = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        };
        AutomationProperties.SetName(source, "Complete original retained ASSISTANT answer for this exact export");
        ScrollViewer.SetVerticalScrollBarVisibility(source, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(source, ScrollBarVisibility.Disabled);
        source.CopyingToClipboard += (_, args) => args.Handled = true;
        source.CuttingToClipboard += (_, args) => args.Handled = true;
        source.PastingFromClipboard += (_, args) => args.Handled = true;
        source.AddHandler(ContextRequestedEvent, (_, args) => args.Handled = true,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        status = new TextBlock { Name = "ExportStatus", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        confirm = CreateAction("ConfirmExactAnswerExport", "Confirm this one new-file export");
        var cancel = CreateAction("CancelExactAnswerExport", "Cancel / Close");
        var chrome = new StackPanel { Spacing = 8 };
        chrome.Children.Add(new TextBlock
        {
            Text = "Source conversation: " + review.Source.ConversationMessage!.Request.SessionId.Value.ToString("D")
                + "\nASSISTANT result: " + review.Source.Reference.ItemId.Value.ToString("D")
                + "\nNew destination: " + review.Destination + "\nFormat: " + review.Format,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        });
        chrome.Children.Add(new TextBlock { Text = ExactAnswerExportReview.RetentionDisclosure,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        actions.Children.Add(confirm);
        Grid.SetColumn(cancel, 1); actions.Children.Add(cancel);
        var metadataViewport = new ScrollViewer
        {
            Content = chrome, Focusable = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        AutomationProperties.SetName(metadataViewport, "Exact export destination, format and retention review");
        var statusViewport = new ScrollViewer
        {
            Content = status, MaxHeight = 100, Focusable = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        AutomationProperties.SetName(statusViewport, "Exact answer export outcome");
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("2*,3*,Auto,Auto"), RowSpacing = 10 };
        layout.Children.Add(metadataViewport);
        Grid.SetRow(source, 1); layout.Children.Add(source);
        Grid.SetRow(statusViewport, 2); layout.Children.Add(statusViewport);
        Grid.SetRow(actions, 3); layout.Children.Add(actions);
        Content = layout;
        clearPrivateText = ClearPrivateText;
        var continuation = HostActivity.CaptureContinuation(HostActivityLayer.Desktop, HostOperation.Storage);
        confirm.Click += async (_, _) =>
        {
            if (!confirm.IsEnabled) { return; }
            confirm.IsEnabled = false;
            Operation = Confirm();
            await Operation;
        };
        cancel.Click += (_, _) => Close();
        timer.Tick += (_, _) =>
        {
            if (lifetime.IsCancellationRequested || !admitted()) { Close(); }
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (!closing) { timer.Start(); }
        };

        async Task Confirm()
        {
            using var activity = continuation();
            try
            {
                Outcome = await review.ConfirmAsync(lifetime.Token);
                source.Text = string.Empty;
                status.Text = !IsRetired && admitted() ? Describe(Outcome.Value, review.Destination) : string.Empty;
                activity.Complete(Outcome == ExactAnswerExportOutcome.Saved
                    ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                reportFailure(exception.GetType().Name);
                status.Text = !IsRetired && admitted()
                    ? "Export unconfirmed. It will not repeat automatically. Saving and undo are not confirmed. Inspect the selected destination before any fresh review."
                    : string.Empty;
                activity.Complete(HostOperationOutcome.Failed);
            }
        }

        void ClearPrivateText()
        {
            source.Text = string.Empty;
            status.Text = string.Empty;
            foreach (var label in chrome.Children.OfType<TextBlock>()) { label.Text = string.Empty; }
        }
    }

    private void OnOwnerClosed(object? sender, EventArgs args) => Close();

    internal void Close()
    {
        if (closing) { return; }
        closing = true;
        confirm.IsEnabled = false;
        timer.Stop();
        clearPrivateText();
        lifetime.Cancel();
        Owner.Closed -= OnOwnerClosed;
        presentation.Dispose();
        closed.TrySetResult();
        if (Owner is ResponseWindow primary)
        { Dispatcher.UIThread.Post(() => primary.RemoveNativeReview(this)); }
        else if (Owner is ExactAnswerExportWindow) { Owner.Close(); }
    }

    internal void Release() => lifetime.Dispose();

    private static Button CreateAction(string name, string caption)
    {
        var button = new Button
        {
            Name = name, HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new TextBlock { Text = caption, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
        };
        AutomationProperties.SetName(button, caption);
        return button;
    }

    internal static string Describe(ExactAnswerExportOutcome outcome, string path) => outcome switch
    {
        ExactAnswerExportOutcome.Saved => "Saved and exact UTF-8 bytes verified: " + path
            + ". The file was not opened. Kora deletion does not remove this export.",
        ExactAnswerExportOutcome.Cancelled => "Export cancelled before saving. No answer file was saved.",
        ExactAnswerExportOutcome.NotWritten => "Export refused or failed before publication. Choose a new destination through a fresh review; no file was replaced.",
        _ => "Export effect uncertain. A file may exist at " + path
            + ". Do not retry automatically. Inspect that destination; saving and undo are not confirmed.",
    };
}
