using Kora.Application.ViewModels;
using Kora.Application.Presentation;
using Kora.Core.Presentation;
using Kora.Core.Configuration;

using Microsoft.Extensions.Logging;

namespace Kora;

public sealed partial class ResponseWindowController : IDisposable, IAsyncDisposable, ICurrentResponsePresentation
{
    private readonly MainViewModel viewModel;
    private readonly ILogger<ResponseWindowController> logger;
    private ResponseWindow? window;
    private bool disposed;
    private readonly DetailWindowController? details;
    private readonly IWorkbenchPlacementPreferences? placementPreferences;
    private Task retiredPlacementOperations = Task.CompletedTask;
    // Device-local layout confirmed by the last closed window seeds its replacement.
    private WorkbenchPlacement? confirmedPlacement;
#pragma warning disable VSTHRD003 // Joins only placement writes retained by this controller across its owned window closure.
    internal Task PlacementOperation => Task.WhenAll(retiredPlacementOperations, window?.PlacementOperation ?? Task.CompletedTask);
#pragma warning restore VSTHRD003
    internal Action? PrepareDetailsHost { get; set; }
    private Action? openPermissionGrants;
    private Action? openEvidence;
    private Action? openLogs;
    private Action? openCustomizations;
    private Action? openAutomations;
    internal Action? OpenAutomations
    {
        get => openAutomations;
        set { openAutomations = value; window?.BindAutomationNavigation(value); }
    }
    internal Action? OpenCustomizations
    {
        get => openCustomizations;
        set { openCustomizations = value; window?.BindCustomizationNavigation(value); }
    }
    internal Action? OpenEvidence
    {
        get => openEvidence;
        set { openEvidence = value; window?.BindEvidenceNavigation(value, openLogs); }
    }
    internal Action? OpenLogs
    {
        get => openLogs;
        set { openLogs = value; window?.BindEvidenceNavigation(openEvidence, value); }
    }
    internal Action? OpenPermissionGrants
    {
        get => openPermissionGrants;
        set
        {
            openPermissionGrants = value;
            window?.BindPermissionNavigation(value);
        }
    }
    internal ResponseWindow PrepareWorkbenchOwner() => EnsureWindow();
    internal void ShowHostedView(WorkbenchActivity activity, Avalonia.Controls.Control view) =>
        EnsureWindow().ShowHostedView(activity, view);

    internal ResponseWindow PrepareSessions(SessionsViewModel model, SessionsPresentationOwner owner)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var current = EnsureWindow();
        if (current.SessionView.DataContext is null)
        { current.AttachSessions(model, owner); }
        else if (!ReferenceEquals(current.SessionView.DataContext, model))
        { throw new InvalidOperationException("The response window belongs to another session presentation."); }
        model.BindAutomaticDetails(this);
        return current;
    }

    private ResponseWindow EnsureWindow()
    {
        if (window is not null) { return window; }
        var opened = new ResponseWindow(viewModel, details, null, null, placementPreferences, logger);
        opened.ContinuePlacementWrites(retiredPlacementOperations);
        opened.PrepareDocumentHost = () => PrepareDetailsHost?.Invoke();
        opened.BindPermissionNavigation(OpenPermissionGrants);
        opened.BindEvidenceNavigation(OpenEvidence, OpenLogs);
        opened.BindCustomizationNavigation(OpenCustomizations);
        opened.BindAutomationNavigation(OpenAutomations);
        ObserveAutomaticDetailsWindow(opened);
        if (confirmedPlacement is { } placement) { opened.SeedPlacement(placement); }
        opened.Closed += (_, _) =>
        {
            retiredPlacementOperations = Task.WhenAll(retiredPlacementOperations, opened.PlacementOperation);
            confirmedPlacement = opened.ConfirmedPlacement ?? confirmedPlacement;
            if (ReferenceEquals(window, opened)) { window = null; }
        };
        window = opened;
        return opened;
    }

    public ResponseWindowController(
        MainViewModel viewModel,
        ILogger<ResponseWindowController> logger,
        DetailWindowController? detailController = null,
        IWorkbenchPlacementPreferences? placementPreferences = null)
    {
        this.viewModel = viewModel;
        this.logger = logger;
        details = detailController;
        this.placementPreferences = placementPreferences;
        viewModel.WindowActionRequested += OnWindowActionRequested;
        viewModel.ResponseRestoreRequested += OnResponseRestoreRequested;
        viewModel.CurrentResponseChanged += OnCurrentResponseChanged;
        viewModel.PrivacyClosureRequested += OnPrivacyClosureRequested;
        viewModel.BindCurrentResponsePresentation(this);
    }

    public Func<bool> CaptureLifetime()
    {
        var captured = window;
        return () => !disposed && captured is { IsVisible: true, WindowState: not Avalonia.Controls.WindowState.Minimized }
            && ReferenceEquals(captured, window);
    }

    public bool Dismiss(Func<bool> admitted)
    {
        if (disposed || window is not { IsVisible: true } current || !admitted()) { return false; }
        current.HideResponse();
        return !current.IsVisible;
    }

    internal bool SetWindowVisible(bool visible, Func<bool> admitted)
    {
        if (disposed || !admitted()) { return false; }
        if (!visible) { return window is not { IsVisible: true } || Dismiss(admitted); }
        PrepareDetailsHost?.Invoke();
        var current = EnsureWindow();
        if (!admitted()) { return false; }
        current.ShowResponse(restoreMinimized: true, openChat: false);
        return ReferenceEquals(current, window) && current.IsVisible && current.WindowState != Avalonia.Controls.WindowState.Minimized;
    }

    public async Task<bool> OpenDetailsAsync(AdmittedDetailContent content, Func<bool> admitted)
    {
        if (disposed || window is not { IsVisible: true } current || !admitted()) { return false; }
        PrepareDetailsHost?.Invoke();
        bool Current() => !disposed && ReferenceEquals(window, current) && current.IsVisible && admitted();
        return Current() && details is not null
            && await details.OpenCurrentResponseAsync(content, current, Current) && Current();
    }

    private void OnCurrentResponseChanged(object? sender, EventArgs eventArgs) =>
        details?.RetireUnavailableCurrentResponses();

    private void OnPrivacyClosureRequested(object? sender, EventArgs eventArgs)
    {
        window?.Close();
        details?.ClearForPrivacy();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        viewModel.WindowActionRequested -= OnWindowActionRequested;
        viewModel.ResponseRestoreRequested -= OnResponseRestoreRequested;
        viewModel.CurrentResponseChanged -= OnCurrentResponseChanged;
        viewModel.PrivacyClosureRequested -= OnPrivacyClosureRequested;
        if (window is not null)
        {
            window.Close();
            window = null;
        }
        details?.RetireUnavailableCurrentResponses();
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return new(PlacementOperation);
    }

    private void OnResponseRestoreRequested(object? sender, EventArgs args)
    {
        if (!disposed && viewModel.CanRevealPrivatePresentation)
        {
            PrepareChat();
            EnsureWindow().ShowResponse(restoreMinimized: true);
        }
    }

    // The compact window is a chat: attach the sessions view before showing it, when one is composed.
    private void PrepareChat()
    {
        try { PrepareDetailsHost?.Invoke(); }
        catch (Exception exception) when (exception is ObjectDisposedException or InvalidOperationException)
        { DesktopLog.Debug(logger, "The chat could not be attached to the compact window"); }
    }

    private void OnWindowActionRequested(object? sender, WindowAction action)
    {
        if (action is WindowAction.Show or WindowAction.ShowPresence && !viewModel.CanRevealPrivatePresentation)
        {
            return;
        }
        switch (action)
        {
            case WindowAction.Show when viewModel.IsVisualResponseVisible:
                DesktopLog.Debug(logger, "Showing the visual response window");
                PrepareChat();
                EnsureWindow().ShowResponse();

                break;
            case WindowAction.Hide:
                window?.HideResponse();
                break;
            case WindowAction.ShowPresence:
            case WindowAction.Show:
            case WindowAction.Close:
                break;
            default:
                throw new InvalidOperationException($"Unknown window action: {action}.");
        }
    }
}
