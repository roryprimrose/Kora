using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Core.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora;

public sealed partial class ResponseWindow
{
    private IWorkbenchPlacementPreferences? placementPreferences;
    private ILogger placementLogger = NullLogger.Instance;
    private readonly CancellationTokenSource placementLifetime = new();
    private WorkbenchBounds? compactBounds;
    private WorkbenchBounds? expandedBounds;
    private WindowState expandedRestoreState;
    private WindowState stateBeforeMinimize;
    private bool placementLoaded;
    private bool savedExpanded;
    private bool presentationModeSelected;
    private volatile bool placementLoading;
    private bool compactPlacementChanged;
    private bool expandedPlacementChanged;
    private bool applyingPlacement;
    private long placementRevision;
    private Task placementWrites = Task.CompletedTask;
    internal Task PlacementOperation { get; private set; } = Task.CompletedTask;

    private void ConfigurePlacement(IWorkbenchPlacementPreferences? preferences, ILogger? logger)
    {
        placementPreferences = preferences;
        placementLogger = logger ?? NullLogger.Instance;
        PropertyChanged += OnPlacementChanged;
    }

    /// <summary>Gets the placement this window has loaded and since tracked, or <see langword="null"/> if it never loaded.</summary>
    internal WorkbenchPlacement? ConfirmedPlacement => placementLoaded
        ? new(compactBounds, expandedBounds, expandedRestoreState == WindowState.Maximized,
            presentationModeSelected ? IsExpanded : savedExpanded)
        : null;

    /// <summary>
    /// Starts a recreated, never-shown window from its closed predecessor's placement, so it opens at the saved
    /// bounds instead of moving after an asynchronous re-read.
    /// </summary>
    internal void SeedPlacement(WorkbenchPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);
        if (placementLoaded || placementLoading || positionInitialized || IsVisible) { return; }
        compactBounds = placement.Compact;
        expandedBounds = placement.Expanded;
        expandedRestoreState = placement.ExpandedMaximized ? WindowState.Maximized : WindowState.Normal;
        savedExpanded = placement.IsExpanded;
        placementLoaded = true;
    }

    private void BeginPlacementRestore()
    {
        if (placementPreferences is not null && !placementLoaded && !placementLoading)
        {
            placementLoading = true;
            PlacementOperation = LoadPlacementAsync(placementPreferences, placementRevision);
        }
    }

    private async Task LoadPlacementAsync(IWorkbenchPlacementPreferences preferences, long revision)
    {
        var token = placementLifetime.Token;
        try
        {
            var saved = await Task.Run(preferences.Load, token).ConfigureAwait(false);
            if (sessionWindowClosed) { return; }
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (sessionWindowClosed) { return; }
                if (!compactPlacementChanged) { compactBounds = saved?.Compact; }
                if (!expandedPlacementChanged)
                {
                    expandedBounds = saved?.Expanded;
                    expandedRestoreState = saved?.ExpandedMaximized == true ? WindowState.Maximized : WindowState.Normal;
                }
                savedExpanded = saved?.IsExpanded == true;
                placementLoaded = true;
                var restoreBounds = placementRevision == revision;
                if (IsVisible && viewModel.CanRevealPrivatePresentation)
                {
                    if (!presentationModeSelected && savedExpanded)
                    { SetExpanded(true, preservePresentation: true, restorePlacement: restoreBounds); }
                    if (restoreBounds) { ApplyPlacement(IsExpanded); }
                    else { CaptureNormalBounds(); }
                }
                else { CaptureNormalBounds(); }
            }, DispatcherPriority.Normal, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            DesktopLog.Debug(placementLogger, "Window placement read retired with its owning presentation");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ReportPlacementFailure(exception, $"{AssistantNameDisplay.Current.Name} couldn't restore where this window was last placed. Your saved position wasn't changed.");
        }
        finally { placementLoading = false; }
    }

    private void CaptureNormalBounds()
    {
        if (applyingPlacement || !positionInitialized || WindowState != WindowState.Normal
            || Width <= 0 || Height <= 0 || !double.IsFinite(Width) || !double.IsFinite(Height))
        { return; }
        var bounds = new WorkbenchBounds(Position.X, Position.Y, Width, Height, RenderScaling);
        if (IsExpanded)
        {
            expandedBounds = bounds;
            if (placementLoading) { expandedPlacementChanged = true; }
        }
        else
        {
            compactBounds = bounds;
            if (placementLoading) { compactPlacementChanged = true; }
        }
    }

    private void CaptureModePlacement()
    {
        CaptureNormalBounds();
        if (IsExpanded && WindowState != WindowState.Minimized) { expandedRestoreState = WindowState; }
    }

    private void ApplyPlacement(bool expanded)
    {
        scaleFitRequested = false;
        var bounds = expanded ? expandedBounds : compactBounds;
        applyingPlacement = true;
        try
        {
            WindowState = WindowState.Normal;
            if (bounds is not null)
            {
                MoveIfNeeded(new PixelPoint(bounds.X, bounds.Y));
                Width = bounds.Width;
                Height = bounds.Height;
            }
            KeepOnScreen();
            if (expanded && expandedRestoreState == WindowState.Maximized)
            { WindowState = WindowState.Maximized; }
        }
        finally { applyingPlacement = false; }
    }

    private void OnPlacementChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (applyingPlacement) { return; }
        if (args.Property == WindowStateProperty)
        {
            if (args.OldValue is WindowState previous && previous == WindowState.Normal)
            {
                // State transitions can resize the client before notifications; retain the last normal bounds.
                stateBeforeMinimize = previous;
            }
            if (WindowState == WindowState.Minimized)
            {
                if (args.OldValue is WindowState oldState) { stateBeforeMinimize = oldState; }
            }
            else if (IsExpanded)
            {
                expandedRestoreState = WindowState;
                if (placementLoading) { expandedPlacementChanged = true; }
            }
            UpdateCaptionState();
            if (WindowState == WindowState.Minimized) { RetireMinimizedPresentation(); }
            FlushPlacement();
        }
        else if (args.Property == BoundsProperty)
        {
            placementRevision++;
            CaptureNormalBounds();
            if (positionInitialized && WindowState == WindowState.Normal)
            {
                positionSaveTimer.Stop();
                positionSaveTimer.Start();
            }
        }
    }

    private void RestoreMinimizedState()
    {
        if (WindowState == WindowState.Minimized)
        { WindowState = stateBeforeMinimize == WindowState.Maximized && IsExpanded ? WindowState.Maximized : WindowState.Normal; }
    }

    private void FlushPlacement()
    {
        if (placementPreferences is null || !placementLoaded || applyingPlacement) { return; }
        CaptureModePlacement();
        var snapshot = new WorkbenchPlacement(compactBounds, expandedBounds,
            expandedRestoreState == WindowState.Maximized, presentationModeSelected ? IsExpanded : savedExpanded);
        var previous = placementWrites;
        placementWrites = SavePlacementAsync(previous, placementPreferences, snapshot);
        PlacementOperation = placementWrites;
    }

    private async Task SavePlacementAsync(Task previous, IWorkbenchPlacementPreferences preferences, WorkbenchPlacement snapshot)
    {
#pragma warning disable VSTHRD003 // Joins only this window's previously enqueued atomic placement write.
        await previous.ConfigureAwait(false);
#pragma warning restore VSTHRD003
        try { await Task.Run(() => preferences.Save(snapshot)).ConfigureAwait(false); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ReportPlacementFailure(exception, $"{AssistantNameDisplay.Current.Name} couldn't save where this window is placed, so it may open somewhere else next time.");
        }
    }

    private void ReportPlacementFailure(Exception exception, string message)
    {
        DesktopLog.Error(placementLogger, exception, "Loading or saving device-local window placement");
        if (sessionWindowClosed) { return; }
        Dispatcher.UIThread.Post(() =>
        {
            if (!sessionWindowClosed)
            { viewModel.ReportHostInteractionFailure(message); }
        });
    }
}
