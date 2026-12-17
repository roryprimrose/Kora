using System.ComponentModel;

using Avalonia.Threading;

namespace Kora;

internal sealed partial class EvidenceView
{
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool refreshRequested;
    private bool suppressRefresh;
    internal Task RefreshOperation { get; private set; } = Task.CompletedTask;

    internal void RequestRefresh()
    {
        if (suppressRefresh || disposed || !IsNativePresented || DataContext is not EvidenceViewModel { ShowSearch: true }) { return; }
        refreshRequested = true;
        refreshTimer.Stop();
        refreshTimer.Start();
    }

    internal Task RefreshNowAsync()
    {
        refreshTimer.Stop();
        refreshRequested = false;
        return RefreshOperation = RefreshAsync();
    }

    private async Task RefreshAsync()
    {
        if (disposed || !IsNativePresented || DataContext is not EvidenceViewModel { ShowSearch: true } model)
        { return; }
        var revision = model.FilterRevision;
        if (model.IsReadPending)
        {
            var joined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnReadChanged(object? sender, PropertyChangedEventArgs args)
            {
                if (!model.IsReadPending) { joined.TrySetResult(); }
            }
            model.PropertyChanged += OnReadChanged;
            try
            {
                if (!model.IsReadPending) { joined.TrySetResult(); }
                await joined.Task;
            }
            finally { model.PropertyChanged -= OnReadChanged; }
        }
        if (disposed || !IsNativePresented || !model.CanQuery || revision != model.FilterRevision) { return; }
        await model.LoadInitialScopesAsync();
        if (!disposed && IsNativePresented && model.CanQuery && revision == model.FilterRevision) { await model.SearchAsync(); }
    }

    private void BindAutomaticRefresh(EvidenceViewModel model)
    {
        model.FiltersChanged += OnFiltersChanged;
        model.PropertyChanged += OnQueryStateChanged;
        refreshTimer.Tick += OnRefreshTick;
        Closed += (_, _) =>
        {
            refreshTimer.Stop();
            refreshRequested = false;
            refreshTimer.Tick -= OnRefreshTick;
            model.FiltersChanged -= OnFiltersChanged;
            model.PropertyChanged -= OnQueryStateChanged;
        };
    }

    private void OnFiltersChanged(object? sender, EventArgs args) => RequestRefresh();

    private void OnQueryStateChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (sender is not EvidenceViewModel model) { return; }
        if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.Source), StringComparison.Ordinal))
        { DestinationChanged?.Invoke(this, EventArgs.Empty); }
        if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.IsSearching), StringComparison.Ordinal) && model.IsSearching)
        {
            refreshTimer.Stop();
            refreshRequested = false;
        }
        else if (string.Equals(args.PropertyName, nameof(EvidenceViewModel.CanQuery), StringComparison.Ordinal) && model.CanQuery && refreshRequested)
        { refreshTimer.Start(); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native debounce timer event; the query owner reports failures and rejects retired results.")]
    private async void OnRefreshTick(object? sender, EventArgs args)
    {
        refreshTimer.Stop();
        if (!refreshRequested || disposed || !IsNativePresented
            || DataContext is not EvidenceViewModel { CanQuery: true, ShowSearch: true } model)
        { return; }
        refreshRequested = false;
        await (RefreshOperation = RefreshAsync());
    }
}
