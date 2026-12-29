using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Application.Interaction;
using Kora.Controls;

namespace Kora;

public sealed partial class ExactGrantsView : UserControl, IDisposable
{
    private readonly NativeViewLifetime lifetime;
    private bool disposed;
    internal bool IsNativePresented => lifetime.IsPresented;
    internal void RefreshPresentation() => lifetime.Refresh();
    internal Action? ManageSaved { get; set; }
    internal event EventHandler? PresentationChanged;

    public ExactGrantsView() => throw new InvalidOperationException("Permission grants require an explicit host-owned view.");

    public ExactGrantsView(Window owner, Func<bool> admitted, ExactGrantsViewModel? state = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(admitted);
        InitializeComponent();
        SearchClear.Attach(PermissionSearch, "Clear permission search");
        if (state is { IsConversation: true })
        {
            Workbench.Classes.Add("conversation");
            InventoryBorder.MinWidth = PermissionLayoutRoot.MinWidth = 0;
            InventoryBorder.Padding = new Avalonia.Thickness(8);
            PermissionLayoutRoot.RowSpacing = 4;
        }
        if (state is not null) { DataContext = state; }
        lifetime = new(this, owner, admitted);
        lifetime.PresentationChanged += OnPresentationChanged;
        lifetime.PresentationChanged += OnRoutePresentationChanged;
        DataContextChanged += OnModelChanged;
        OnModelChanged(this, EventArgs.Empty);
        SizeChanged += (_, _) => ArrangeDocuments();
        SourceTree.SelectionChanged += OnFileSelected;
        PermissionSections.AddHandler(PointerPressedEvent, OnSectionPointerPressed, RoutingStrategies.Tunnel);
        PermissionSections.AddHandler(KeyDownEvent, OnSectionKeyDown, RoutingStrategies.Tunnel);
        foreach (var reader in new[] { ExactInspection, ExactBatchInspection })
        {
            reader.AddHandler(TextBox.CopyingToClipboardEvent, BlockReviewTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
            reader.AddHandler(TextBox.CuttingToClipboardEvent, BlockReviewTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
            reader.AddHandler(TextBox.PastingFromClipboardEvent, BlockReviewTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
            reader.AddHandler(ContextRequestedEvent, BlockReviewTransfer, RoutingStrategies.Direct | RoutingStrategies.Bubble | RoutingStrategies.Tunnel);
            reader.AddHandler(KeyDownEvent, BlockReviewTransferKeys, RoutingStrategies.Tunnel);
            reader.PropertyChanged += (_, args) =>
            {
                if (args.Property == TextBox.TextProperty)
                {
                    reader.SelectionStart = reader.SelectionEnd = reader.CaretIndex = 0;
                }
            };
        }
    }

    private void OnPresentationChanged(object? sender, EventArgs args)
    {
        if (disposed || DataContext is not ExactGrantsViewModel state) { return; }
        if (lifetime.IsPresented) { state.SynchronizeAuthority(); }
        else
        {
            CloseDocuments();
            HistoryTroubleshooting.IsExpanded = PermissionHistory.IsExpanded = false;
            SingleTechnicalDetails.IsExpanded = BatchTechnicalDetails.IsExpanded = state.ShowTechnicalDetailsByDefault;
            state.RetirePresentation();
        }
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnManageSavedPermissions(object? sender, RoutedEventArgs args)
    {
        if (!disposed && lifetime.Capture()() && observed is { IsConversation: true } && !Kora.Core.Diagnostics.HostActivity.HasScope)
        { ManageSaved?.Invoke(); }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        ManageSaved = null;
        lifetime.PresentationChanged -= OnRoutePresentationChanged;
        RetireRoutes();
        DataContextChanged -= OnModelChanged;
        DetachModel();
        CloseDocuments();
        lifetime.PresentationChanged -= OnPresentationChanged;
        lifetime.Dispose();
        ExactInspection.Text = string.Empty;
        ExactBatchInspection.Text = string.Empty;
        DataContext = null;
    }

    private static void BlockReviewTransfer(object? sender, RoutedEventArgs args) => args.Handled = true;

    private static void BlockReviewTransferKeys(object? sender, KeyEventArgs args)
    {
        var control = (args.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != KeyModifiers.None;
        var shift = args.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if ((control && args.Key is Key.C or Key.X or Key.V or Key.Insert)
            || (shift && args.Key is Key.Insert or Key.Delete) || args.Key == Key.Apps || (shift && args.Key == Key.F10))
        { args.Handled = true; }
    }

    private void OnReviewRowRemoval(object? sender, RoutedEventArgs args) => ReviewRow(sender, true);
    private void OnRowDetails(object? sender, RoutedEventArgs args) => ReviewRow(sender, false);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Native Click event; failures are reported through the owning view model.")]
    private async void ReviewRow(object? sender, bool remove)
    {
        if (disposed || !lifetime.IsPresented || DataContext is not ExactGrantsViewModel state
            || sender is not Button { DataContext: PermissionGrantRow row } button || state.Busy)
        { return; }
        try
        {
            var list = button.FindAncestorOfType<ScrollableListBox>();
            if (list is null || !list.IsEffectivelyVisible) { return; }
            ClearOtherSections(null);
            list.SelectedItem = row;
            if (!ReferenceEquals(state.SelectedPermission, row)) { return; }
            if (remove) { await state.ReviewRowRemovalAsync(row); }
            else { await state.InspectAsync(); }
            if (!disposed && lifetime.IsPresented)
            {
                if (state.HasInspection)
                {
                    SingleReview.BringIntoView();
                    if (state.HasRemovalReview) { CancelExactRemoval.Focus(); }
                    else { PermissionHistory.Focus(); }
                }
                else if (state.HasUriRemoval) { WebsiteReview.BringIntoView(); }
                else if (state.HasFileAccessRemoval) { FileReview.BringIntoView(); }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException
            or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
        { if (!disposed && lifetime.IsPresented) { state.ReportFailure(exception); } }
    }
}