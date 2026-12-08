using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using System.ComponentModel;

namespace Kora;

internal sealed partial class ConversationHistoryView : UserControl, IDisposable
{
    internal Task Operation { get; private set; } = Task.CompletedTask;
    private readonly SessionsViewModel model;
    private readonly SessionContextReviewPresentation presentation;
    private readonly PropertyChangedEventHandler synchronizeSelection;
    internal event EventHandler? CloseRequested;
    internal void Show() => presentation.Show();
    internal void Activate() => presentation.Show();
    internal void Close() => Dispose();
    public ConversationHistoryView() => throw new InvalidOperationException("History context requires its exact session and native owner.");

    internal ConversationHistoryView(SessionsViewModel model, Window owner)
    {
        this.model = model;
        InitializeComponent();
        DataContext = model;
        presentation = new(this, owner, model, () => model.HasHistoryContext,
            model.ClearHistoryContext, "Review earlier conversation messages");
        SizeChanged += (_, _) => ReviewLayout.Height = Math.Max(500, Bounds.Height - 24);
        var synchronizing = false;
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
                var rows = model.HistoryContextCandidates.Where(model.IsModelHistoryContextSelected).ToArray();
                if (selected.Cast<SessionsViewModel.HistoryContextCandidate>().SequenceEqual(rows)) { return; }
                selected.Clear();
                foreach (var row in rows) { selected.Add(row); }
            }
            finally { synchronizing = false; }
        };
        model.PropertyChanged += synchronizeSelection;
        Review.Click += async (_, _) => await (Operation = model.ReviewHistoryContextAsync());
        Confirm.Click += async (_, _) => await (Operation = model.ConfirmHistoryContextAsync());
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

    public void Dispose()
    {
        model.PropertyChanged -= synchronizeSelection;
        presentation.Dispose();
        model.ClearHistoryContext();
        DataContext = null;
        Sources.ItemsSource = null;
    }
}
