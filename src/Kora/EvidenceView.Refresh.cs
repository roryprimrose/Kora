using System.ComponentModel;

using Avalonia.Threading;

namespace Kora;

internal sealed partial class EvidenceView
{
    private readonly DispatcherTimer refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private bool refreshRequested;
    internal Task RefreshOperation { get; private set; } = Task.CompletedTask;

    internal void RequestRefresh()
    {
        if (disposed || !IsNativePresented || DataContext is not EvidenceViewModel { ShowSearch: true }) { return; }
        refreshRequested = true;
        refreshTimer.Stop();
        refreshTimer.Start();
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
        if (args.PropertyName == nameof(EvidenceViewModel.IsSearching) && model.IsSearching)
        {
            refreshTimer.Stop();
            refreshRequested = false;
        }
        else if (args.PropertyName == nameof(EvidenceViewModel.CanQuery) && model.CanQuery && refreshRequested)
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
        await model.LoadScopesAsync();
        await (RefreshOperation = model.SearchAsync());
    }
}
