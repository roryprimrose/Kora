using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Kora;

internal sealed partial class SessionDeleteQuestion : UserControl
{
    internal Action<Task>? TrackOperation { get; set; }
    internal Func<SessionsViewModel, Task>? Confirm { get; set; }
    internal Control? ReturnFocus { get; set; }

    public SessionDeleteQuestion()
    {
        InitializeComponent();
        NativeSessionGesture.Bind(ConfirmSessionDelete, () => Capture(true));
        NativeSessionGesture.Bind(CancelSessionDelete, () => Capture(false));
        AddHandler(KeyDownEvent, (_, args) =>
        {
            if (args.Key != Key.Escape) { return; }
            args.Handled = true;
            Cancel();
        }, RoutingStrategies.Tunnel);
        PropertyChanged += (_, args) =>
        {
            if (args.Property != IsVisibleProperty) { return; }
            Inventory.IsExpanded = false;
            if (IsVisible) { Dispatcher.UIThread.Post(FocusCancel, DispatcherPriority.Loaded); }
        };
    }

    internal void FocusCancel()
    {
        if (!IsEffectivelyVisible || DataContext is not SessionsViewModel { CanConfirmDisposition: true }) { return; }
        CancelSessionDelete.Focus(NavigationMethod.Tab);
        CancelSessionDelete.BringIntoView();
    }

    private Func<Task> Capture(bool confirm)
    {
        var model = DataContext as SessionsViewModel;
        var current = model?.CaptureDeleteReviewEligibility();
        return () =>
        {
            if (model is null || !ReferenceEquals(DataContext, model) || !IsEffectivelyVisible
                || current?.Invoke() != true || !model.CanConfirmDisposition)
            {
                model?.ReportSessionLifecycleStale();
                return Task.CompletedTask;
            }
            if (!confirm) { Cancel(); return Task.CompletedTask; }
            var operation = Confirm?.Invoke(model) ?? model.ConfirmDispositionAsync();
            TrackOperation?.Invoke(operation);
            return operation;
        };
    }

    private void Cancel()
    {
        if (DataContext is not SessionsViewModel model || !IsEffectivelyVisible) { return; }
        model.RevokeDispositionReview();
        ReturnFocus?.Focus(NavigationMethod.Tab);
    }
}
