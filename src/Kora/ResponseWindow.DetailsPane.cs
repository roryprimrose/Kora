using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Reactive;

namespace Kora;

public sealed partial class ResponseWindow
{
    private IWorkbenchDetailsPane? hostedDetails;

    private void BindDetailsButton() =>
        SessionWorkspace.DetailsVisibility.Subscribe(new AnonymousObserver<bool>(_ => UpdateDetailsButton()));

    private void TrackHostedDetails(Control? view)
    {
        if (hostedDetails is not null) { hostedDetails.DetailsPaneChanged -= OnHostedDetailsChanged; }
        hostedDetails = view as IWorkbenchDetailsPane;
        if (hostedDetails is not null) { hostedDetails.DetailsPaneChanged += OnHostedDetailsChanged; }
        UpdateDetailsButton();
    }

    private void OnHostedDetailsChanged(object? sender, EventArgs args) => UpdateDetailsButton();

    // Session Details stay hide-only; a hosted view's metadata-only Details pane uses a show/hide toggle.
    private void UpdateDetailsButton()
    {
        var hosted = HostedDetailsPane;
        var label = hosted is { DetailsPaneVisible: false } ? "Show details" : "Hide details";
        HideSessionDetails.IsVisible = hosted is not null || SessionWorkspace.DetailsVisible;
        AutomationProperties.SetName(HideSessionDetails, label);
        ToolTip.SetTip(HideSessionDetails, label);
    }

    private IWorkbenchDetailsPane? HostedDetailsPane =>
        hostedDetails is { HasDetailsPane: true } pane && ReferenceEquals(PresentedHostedView, pane) ? pane : null;

    private bool ToggleHostedDetails()
    {
        if (HostedDetailsPane is not { } pane) { return false; }
        pane.SetDetailsPaneVisible(!pane.DetailsPaneVisible);
        UpdateDetailsButton();
        return true;
    }
}
