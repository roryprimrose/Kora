using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia;
using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using System.ComponentModel;

namespace Kora;

internal sealed partial class ModelHistoryContextView : UserControl, IDisposable
{
    private readonly SessionsViewModel model;
    private readonly SessionContextReviewPresentation presentation;
    private readonly PropertyChangedEventHandler synchronizeSelection;
    internal event EventHandler? CloseRequested;
    internal void Show() => presentation.Show();
    internal void Activate() => presentation.Show();
    internal void Close() => Dispose();
    internal Task Operation { get; private set; } = Task.CompletedTask;
    public ModelHistoryContextView() => throw new InvalidOperationException("The model advisory requires its original question and native owner.");

    internal ModelHistoryContextView(SessionsViewModel model, Window owner)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        presentation = new(this, owner, model, () => model.HasModelHistoryContext,
            model.ClearHistoryContext, "Review context for the original question");
        Sources.ItemTemplate = new FuncDataTemplate<SessionsViewModel.HistoryContextCandidate>((item, _) =>
            new TextBlock { Text = item is null ? string.Empty : (model.HistoryContextCandidates.ToList().IndexOf(item) + 1)
                + ". " + item.Role + " - Earlier message " + item.Sequence + "\n" + item.Body,
                TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var synchronizing = false;
        SizeChanged += (_, _) => ReviewLayout.Height = Math.Max(500, Bounds.Height - 24);
        Sources.SelectionChanged += (_, _) =>
        {
            if (!synchronizing) { model.SelectHistoryContext(Sources.SelectedItems?.OfType<SessionsViewModel.HistoryContextCandidate>() ?? []); }
        };
        synchronizeSelection = (_, args) =>
        {
            if (!string.Equals(args.PropertyName, nameof(model.HistoryContextCandidates), StringComparison.Ordinal)) { return; }
            synchronizing = true;
            try
            {
                var selected = Sources.SelectedItems ?? throw new InvalidOperationException("The whole-history selection is unavailable.");
                var rows = model.HistoryContextCandidates.Where(item => model.IsModelHistoryContextSelected(item)).ToArray();
                if (selected.Cast<SessionsViewModel.HistoryContextCandidate>().SequenceEqual(rows)) { return; }
                selected.Clear();
                foreach (var row in rows) { selected.Add(row); }
            }
            finally { synchronizing = false; }
        };
        model.PropertyChanged += synchronizeSelection;
        CompleteReview.CopyingToClipboard += BlockReviewTransfer;
        CompleteReview.CuttingToClipboard += BlockReviewTransfer;
        CompleteReview.PastingFromClipboard += BlockReviewTransfer;
        CompleteReview.AddHandler(ContextRequestedEvent, (_, args) => args.Handled = true, RoutingStrategies.Tunnel);
        var keyboardClick = false;
        Review.AddHandler(KeyDownEvent, (_, args) => keyboardClick = args.Key == Key.Enter, RoutingStrategies.Tunnel);
        Review.AddHandler(KeyUpEvent, (_, args) => keyboardClick = args.Key == Key.Space, RoutingStrategies.Tunnel);
        Review.AddHandler(KeyDownEvent, (_, _) => keyboardClick = false, RoutingStrategies.Bubble, handledEventsToo: true);
        Review.AddHandler(KeyUpEvent, (_, _) => keyboardClick = false, RoutingStrategies.Bubble, handledEventsToo: true);
        Review.Click += ReviewClicked;
        Confirm.Click += ConfirmClicked;
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
            Justification = "Native Click boundary awaits the tracked operation and reports failures through the view model.")]
        async void ReviewClicked(object? sender, RoutedEventArgs args)
        {
            try
            {
                var follow = keyboardClick && Review.IsFocused && owner.IsActive && model.CanReviewHistoryContext;
                keyboardClick = false;
                await (Operation = follow ? ReviewAndFocusAsync(owner) : model.ReviewHistoryContextAsync());
            }
            catch (Exception exception) when (exception is not OutOfMemoryException) { model.ReportModelHistoryContextFailure(exception); }
        }
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
            Justification = "Native Click boundary awaits the tracked operation and reports failures through the view model.")]
        async void ConfirmClicked(object? sender, RoutedEventArgs args)
        {
            try { await (Operation = model.ConfirmHistoryContextAsync()); }
            catch (Exception exception) when (exception is not OutOfMemoryException) { model.ReportModelHistoryContextFailure(exception); }
        }
        CloseView.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        KeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; CloseRequested?.Invoke(this, EventArgs.Empty); } };
        var expiry = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal,
            (_, _) => model.RefreshHistoryContextReview());
        expiry.Start();
        presentation.Retired += (_, _) => expiry.Stop();
        presentation.Closed += (_, _) =>
        {
            expiry.Stop();
            model.ClearHistoryContext();
            DataContext = null;
            Sources.ItemsSource = null;
        };
    }

    private async Task ReviewAndFocusAsync(Window owner)
    {
        using var fence = new ReplyPresentationFence(CompleteReview);
        var presented = fence.Capture();
        var source = model.CaptureDraftPresentationEligibility();
        var candidates = model.HistoryContextCandidates;
        var selected = candidates.Where(model.IsModelHistoryContextSelected).ToArray();
        var lostWhileBusy = false;
        void Lost(object? sender, FocusChangedEventArgs args) => lostWhileBusy = !model.CanRead;
        void Moved(object? sender, FocusChangedEventArgs args) => fence.Retire();
        void Retired(object? sender, EventArgs args) => fence.Retire();

        // Disabling Review during the read clears keyboard focus. A later focus choice always wins.
        Review.LostFocus += Lost;
        owner.AddHandler(GotFocusEvent, Moved, RoutingStrategies.Bubble, handledEventsToo: true);
        owner.Deactivated += Retired;
        presentation.Retired += Retired;
        try
        {
            await model.ReviewHistoryContextAsync();
            var readback = model.HistoryContextReviewText;
            bool Current() => lostWhileBusy && presented() && source() && owner.IsActive && owner.IsVisible
                && owner.WindowState != WindowState.Minimized && owner.FocusManager?.GetFocusedElement() is null
                && ReferenceEquals(TopLevel.GetTopLevel(CompleteReview), owner) && ReferenceEquals(DataContext, model)
                && CompleteReview.IsEffectivelyVisible && CompleteReview.IsReadOnly
                && model.HasModelHistoryContext && model.CanConfirmHistoryContext
                && ReferenceEquals(candidates, model.HistoryContextCandidates)
                && candidates.Where(model.IsModelHistoryContextSelected).SequenceEqual(selected)
                && readback.Length != 0 && ReferenceEquals(readback, model.HistoryContextReviewText)
                && string.Equals(CompleteReview.Text, readback, StringComparison.Ordinal);
            if (!Current()) { return; }
            CompleteReview.UpdateLayout();
            if (!Current() || !CompleteReview.IsArrangeValid) { return; }
            CompleteReview.BringIntoView();
            if (Current()) { CompleteReview.Focus(NavigationMethod.Tab); }
        }
        finally
        {
            presentation.Retired -= Retired;
            owner.Deactivated -= Retired;
            owner.RemoveHandler(GotFocusEvent, Moved);
            Review.LostFocus -= Lost;
        }
    }

    public void Dispose()
    {
        model.PropertyChanged -= synchronizeSelection;
        presentation.Dispose();
        model.ClearHistoryContext();
        DataContext = null;
        Sources.ItemsSource = null;
    }

    private static void BlockReviewTransfer(object? sender, RoutedEventArgs args) => args.Handled = true;
}
