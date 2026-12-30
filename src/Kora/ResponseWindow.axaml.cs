using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.ViewModels;
using Kora.Application.Visuals;
using Kora.Core;
using Kora.Core.Configuration;
using Kora.Core.Presentation;
using Kora.Core.Commands;
using Kora.Controls;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Kora;

public sealed partial class ResponseWindow : Window
{
    private readonly MainViewModel viewModel;
    private readonly DispatcherTimer responseTimeoutTimer;
    private readonly PresentationInactivityTimeout responseInactivity;
    private readonly DispatcherTimer positionSaveTimer;
    private readonly PushToTalkButtonBinding sessionPushToTalk;
    private bool koraStatusDismissed;
    private bool positionInitialized;
    private bool openedBefore;
    private readonly DetailWindowController? details;
    private readonly Func<PixelPoint, (PixelRect Area, double Scaling)?> getWorkingArea;
    private readonly Func<(PixelRect Area, double Scaling)?>? getLiveWorkingArea;
    internal Action? PrepareDocumentHost { get; set; }

#if !DEBUG
    public ResponseWindow()
        : this(App.Services.GetRequiredService<MainViewModel>(), (Avalonia.Application.Current as App)?.Details)
    {
    }
#endif

    public ResponseWindow(MainViewModel viewModel, DetailWindowController? detailController = null,
        TimeProvider? timeProvider = null)
        : this(viewModel, detailController, timeProvider, null)
    {
    }

    internal ResponseWindow(MainViewModel viewModel, DetailWindowController? detailController,
        TimeProvider? timeProvider, Func<PixelPoint, (PixelRect Area, double Scaling)?>? workingArea,
        IWorkbenchPlacementPreferences? placementPreferences = null, ILogger? placementLogger = null,
        Func<(PixelRect Area, double Scaling)?>? liveWorkingArea = null)
    {
        this.viewModel = viewModel;
        details = detailController;
        getWorkingArea = workingArea ?? (position =>
        {
            var screen = Screens.ScreenFromPoint(position) ?? Screens.ScreenFromWindow(this) ?? Screens.Primary;
            return screen is null ? null : (screen.WorkingArea, screen.Scaling);
        });
        getLiveWorkingArea = liveWorkingArea;
        if (workingArea is null)
        {
            getLiveWorkingArea ??= () => Screens.ScreenFromWindow(this) is { } screen
                ? (screen.WorkingArea, screen.Scaling) : null;
        }
        responseInactivity = new(timeProvider ?? TimeProvider.System);
        InitializeComponent();
        HideSessionDetails.Bind(IsVisibleProperty, SessionWorkspace.DetailsVisibility);
        if (details is not null)
        {
            SessionWorkspace.ReopenHostDocumentAsync = (tab, admitted) =>
                details.ReopenHostDocumentAsync(tab, this, admitted);
        }
        ConfigurePlacement(placementPreferences, placementLogger);
        DataContext = viewModel;
        Topmost = viewModel.IsResponseTopmost(IsExpanded);
        // Until a chat is attached the Kora panel stays in the window; AttachSessions moves it above the chat's message box.
        KoraActivity.DataContext = viewModel;
        KoraActivityHolder.IsVisible = true;
        UpdateKoraStatusLine();
        var sessionPushToTalkButton = SessionWorkspace.FindControl<Button>("SessionPushToTalk")
            ?? throw new InvalidOperationException("The session push-to-talk control is unavailable.");
        sessionPushToTalk = new(this, sessionPushToTalkButton, viewModel, tapToTalk: true, time: timeProvider);
        const string pushToTalkHelp = "Tap to talk, or hold while speaking. Tap again to finish.";
        ToolTip.SetTip(sessionPushToTalkButton, pushToTalkHelp);
        Avalonia.Automation.AutomationProperties.SetHelpText(sessionPushToTalkButton, pushToTalkHelp);
        responseTimeoutTimer = new DispatcherTimer();
        responseTimeoutTimer.Tick += OnResponseTimeout;
        positionSaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(300),
        };
        positionSaveTimer.Tick += OnPositionSaveTimer;
        Opened += OnOpened;
        Closing += (_, _) => FlushPlacement();
        Closed += OnClosed;
        PositionChanged += OnPositionChanged;
        ScalingChanged += OnResponseScalingChanged;
        PropertyChanged += OnSessionPresentationChanged;
        PropertyChanged += OnResponseEngagementChanged;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        AddHandler(PointerMovedEvent, OnMouseActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnMouseActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnMouseActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnMouseActivity, RoutingStrategies.Tunnel, handledEventsToo: true);
        PointerPressed += OnInteraction;
        KeyDown += OnInteraction;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; RunResponseActionAsync explicitly reports failures.")]
    private async void OnCurrentResponseDetailsClicked(object? sender, RoutedEventArgs eventArgs) =>
        await RunResponseActionAsync(viewModel.OpenCurrentResponseDetailsAsync);

    private void OnDeclineDetailsOffer(object? sender, RoutedEventArgs eventArgs) => viewModel.DeclineCurrentDetailsOffer();

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; RunResponseActionAsync explicitly reports failures.")]
    private async void OnCancelTaskClicked(object? sender, RoutedEventArgs eventArgs) =>
        await RunResponseActionAsync(viewModel.CancelCurrentTaskAsync);

    private void OnWebResultDetailsClicked(object? sender, RoutedEventArgs eventArgs)
    {
        if (sender is Button { Tag: DetailContentReference reference })
        {
            var status = details?.OpenWebResult(reference, this)
                ?? "Web-result details cannot open because their native host is unavailable. No safe Details action is available here.";
            // Presentation feedback is separate: never replace/retarget the source response.
            viewModel.ReportWebResultDetailStatus(status, details?.OpenFailureFeedback);
        }
        else
        {
            viewModel.ReportWebResultDetailStatus("This web result is no longer current. Retrieve a fresh result, then open its Details.");
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; failures route to ReportWebSummaryFailure.")]
    private async void OnWebSummaryClicked(object? sender, RoutedEventArgs eventArgs)
    {
        try
        {
            if (sender is Button { Tag: DetailContentReference reference })
            { await viewModel.PrepareWebSummaryAsync(reference); }
            else { viewModel.ReportWebResultDetailStatus("This web result is no longer current. Retrieve a fresh result before requesting a local summary."); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { viewModel.ReportWebSummaryFailure(exception); }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click requires void; failures route to ReportWebSummaryFailure.")]
    private async void OnWebSummaryConfirmed(object? sender, RoutedEventArgs eventArgs)
    {
        try
        {
            if (sender is Button { Tag: Kora.Application.Network.WebSummaryReview review })
            { await viewModel.ConfirmWebSummaryAsync(review.Id); }
            else { viewModel.ReportWebResultDetailStatus("This summary confirmation is no longer current. Start a fresh summary review; the old confirmation cannot be reused."); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { viewModel.ReportWebSummaryFailure(exception); }
    }

    private async Task RunResponseActionAsync(Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            viewModel.ReportHostInteractionFailure(exception, "Chat window action",
                "That action failed or could not be confirmed. The cause is unknown. Check the affected item before starting a new action; do not repeat it automatically.");
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia KeyDown requires void; RunResponseActionAsync explicitly reports failures.")]
    private async void OnCancelTaskKeyDown(object? sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.S && eventArgs.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            viewModel.ShowSessions();
            eventArgs.Handled = true;
            return;
        }
        if (eventArgs.Handled || eventArgs.Key != Key.Escape || !viewModel.ShouldHideOnEscape(IsExpanded))
        {
            return;
        }

        eventArgs.Handled = true;
        viewModel.NotifyPresenceInteraction();
        await RunResponseActionAsync(() =>
        {
            HideResponse();
            return Task.CompletedTask;
        });
    }

    private void OnInteraction(object? sender, PointerPressedEventArgs eventArgs)
    {
        viewModel.NotifyPresenceInteraction();
        RestartResponseTimeout();
    }

    private void OnMouseActivity(object? sender, PointerEventArgs eventArgs)
    {
        if (eventArgs.Pointer.Type == PointerType.Mouse)
        {
            RestartResponseTimeout();
        }
    }

    private void OnInteraction(object? sender, KeyEventArgs eventArgs)
    {
        viewModel.NotifyPresenceInteraction();
        RestartResponseTimeout();
    }

    private void OnOpened(object? sender, EventArgs eventArgs)
    {
        if (IsExpanded && placementLoaded && expandedBounds is not null)
        {
            // The expanded workbench was placed from its own saved bounds before showing; the legacy compact
            // position must not move it.
            if (WindowState == WindowState.Normal) { KeepOnScreen(); }
            positionInitialized = true;
        }
        else if (!IsExpanded && !openedBefore && placementLoaded && compactBounds is not null)
        {
            // A seeded first open applies the saved compact bounds now instead of after an asynchronous read.
            ApplyPlacement(expanded: false);
            positionInitialized = true;
            CaptureNormalBounds();
        }
        else { RestorePosition(); }
        openedBefore = true;
        RestartResponseTimeout();
        BeginPlacementRestore();
    }

    private void OnClosed(object? sender, EventArgs eventArgs)
    {
        sessionWindowClosed = true;
        ScalingChanged -= OnResponseScalingChanged;
        scaleFitRequested = false;
        placementLifetime.Cancel();
        placementLifetime.Dispose();
        viewModel.RetireCurrentResponseSpeech();
        sessionPushToTalk.Dispose();
        SessionWorkspace.FindControl<PresenceBorder>("SessionComposerBorder")!.Dispose();
        viewModel.RetireWebResultDetails();
        responseTimeoutTimer.Stop();
        responseInactivity.Stop();
        positionSaveTimer.Stop();
        viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.ResponseWindowTopmostMode), StringComparison.Ordinal))
        {
            Topmost = viewModel.IsResponseTopmost(IsExpanded);
        }
        ObserveKoraStatus(eventArgs.PropertyName);
        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.IsVisualResponseVisible), StringComparison.Ordinal)
            && !viewModel.IsVisualResponseVisible)
        {
            if (IsExpanded && viewModel.CanRevealPrivatePresentation) { return; }
            responseTimeoutTimer.Stop();
            responseInactivity.Stop();
            sessionPushToTalk.Release();
            Hide();
            viewModel.RetireCurrentResponseSpeech();
            return;
        }

        if (string.Equals(eventArgs.PropertyName, nameof(MainViewModel.IsConversationOnRight), StringComparison.Ordinal))
        {
            UpdateNativeReviewLayout();
            return;
        }

        if (string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.State),
                StringComparison.Ordinal)
            || string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.IsResponseAlwaysVisible),
                StringComparison.Ordinal)
            || string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.ResponseTimeoutSeconds),
                StringComparison.Ordinal)
            || string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.IsResponseInteractionPending),
                StringComparison.Ordinal)
            || string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.HasResponseActions),
                StringComparison.Ordinal)
            || string.Equals(
                eventArgs.PropertyName,
                nameof(MainViewModel.IsCurrentResponseReadActive),
                StringComparison.Ordinal)
            || string.Equals(eventArgs.PropertyName, nameof(MainViewModel.CanConfirmCallSpeech), StringComparison.Ordinal))
        {
            RestartResponseTimeout();
        }
    }

    private void OnResponseTimeout(object? sender, EventArgs eventArgs)
    {
        responseTimeoutTimer.Stop();
        if (!IsVisible || !responseInactivity.IsScheduled)
        {
            responseInactivity.Stop();
            return;
        }
        if (!KeepsResponseVisible)
        {
            if (!responseInactivity.TryExpire())
            {
                responseTimeoutTimer.Interval = responseInactivity.Remaining;
                responseTimeoutTimer.Start();
                return;
            }
            Hide();
            viewModel.RetireCurrentResponseSpeech();
            viewModel.EndPushToTalkCommand.Execute(null);
        }
        else
        {
            responseInactivity.Stop();
        }
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs eventArgs)
    {
        if (!applyingPlacement)
        {
            placementRevision++;
            CaptureNormalBounds();
        }
        if (!positionInitialized)
        {
            return;
        }

        positionSaveTimer.Stop();
        positionSaveTimer.Start();
    }

    private void OnPositionSaveTimer(object? sender, EventArgs eventArgs)
    {
        positionSaveTimer.Stop();
        if (WindowState == WindowState.Normal && positionInitialized)
        {
            if (placementPreferences is null)
            {
                viewModel.QueueResponseWindowPosition(new ResponseWindowPosition(Position.X, Position.Y));
            }
            else { FlushPlacement(); }
        }
    }

    internal void ShowResponse(bool restoreMinimized = false, bool openChat = true)
    {
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation) { return; }
        if (!presentationModeSelected && savedExpanded)
        { SetExpanded(true, preservePresentation: true, openChat: openChat, restorePlacement: true); }
        if (!IsVisible)
        {
            Show();
        }
        if (restoreMinimized) { RestoreMinimizedState(); }
        if (!IsExpanded && SessionWorkspace.DataContext is not null && PresentedHostedView is null)
        {
            SessionWorkspace.SetCompactPresentation(true);
            SessionWorkspace.IsVisible = true;
            if (openChat) { _ = SessionWorkspace.OpenMostRecentChat(); }
        }

        RestartResponseTimeout();
    }

    internal void HideResponse()
    {
        FlushPlacement();
        viewModel.RetireCurrentResponseSpeech();
        responseTimeoutTimer.Stop();
        responseInactivity.Stop();
        viewModel.EndPushToTalkCommand.Execute(null);
        Hide();
    }

    private void RestartResponseTimeout()
    {
        responseTimeoutTimer.Stop();
        responseInactivity.Stop();
        if (!IsVisible || KeepsResponseVisible)
        {
            return;
        }

        responseInactivity.Restart(viewModel.ResponseTimeoutSeconds);
        responseTimeoutTimer.Interval = responseInactivity.Remaining;
        responseTimeoutTimer.Start();
    }

    private bool KeepsResponseVisible => IsExpanded || IsPointerOver || IsActive && IsKeyboardFocusWithin
        || viewModel.IsResponseAlwaysVisible || viewModel.IsResponseInteractionPending
        || viewModel.HasResponseActions || viewModel.IsCurrentResponseReadActive
        || viewModel.CanConfirmCallSpeech
        || viewModel.State == AssistantState.Failure;

    private void OnResponseEngagementChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsPointerOverProperty || args.Property == IsKeyboardFocusWithinProperty
            || args.Property == IsActiveProperty || args.Property == IsVisibleProperty)
        {
            RestartResponseTimeout();
        }
    }

    private void RestorePosition()
    {
        positionInitialized = false;
        var savedPosition = viewModel.ResponseWindowPosition;
        if (savedPosition is not null
            && IsPositionOnConnectedScreen(savedPosition))
        {
            MoveIfNeeded(new PixelPoint(savedPosition.X, savedPosition.Y));
        }
        else
        {
            PositionNearPresence();
        }

        KeepOnScreen();
        positionInitialized = true;
    }

    private bool IsPositionOnConnectedScreen(ResponseWindowPosition position)
    {
        var point = new PixelPoint(position.X, position.Y);
        return Screens.All.Any(screen => screen.WorkingArea.Contains(point));
    }

    private void PositionNearPresence()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            return;
        }

        const int margin = 24;
        const int presenceHeight = 360;
        var scale = RenderScaling;
        var width = (int)Math.Ceiling(Width * scale);
        var height = (int)Math.Ceiling(Height * scale);
        var scaledMargin = (int)Math.Ceiling(margin * scale);
        var scaledPresenceHeight = (int)Math.Ceiling(presenceHeight * scale);
        MoveIfNeeded(new PixelPoint(
            screen.WorkingArea.Right - width - scaledMargin,
            Math.Max(
                screen.WorkingArea.Y + scaledMargin,
                screen.WorkingArea.Bottom - height - scaledPresenceHeight - scaledMargin)));
    }
}