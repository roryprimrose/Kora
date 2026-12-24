using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Threading;

using Kora.Application.ViewModels;
using Kora.Core.Hosting;

namespace Kora;

public sealed partial class ResponseWindow
{
    private Size compactSize = new(560, 690);
    private Size expandedSize = new(1120, 820);
    private long sessionPresentationEpoch;
    private volatile bool sessionWindowClosed;
    private bool scaleFitPosted;
    private bool scaleFitRequested;
    internal bool IsExpanded { get; private set; }
    internal bool IsSessionWorkspacePresented => IsVisible && WindowState != WindowState.Minimized && SessionWorkspace.IsVisible;
    internal bool IsSessionListPresented => IsSessionWorkspacePresented && SessionWorkspace.IsSessionSidebarPresented;
    internal SessionInteractionView SessionView => SessionWorkspace;
    internal bool PrepareDetailsLayout()
    {
        SessionWorkspace.UpdateResponsiveLayout();
        return IsExpanded && IsSessionWorkspacePresented;
    }
    internal bool ShowConversationPermissions(HostId<SessionIdentity> target, ExactGrantsView view,
        Func<bool> admitted, Action close)
    {
        bool Current() => !sessionWindowClosed && IsSessionWorkspacePresented && viewModel.CanRevealPrivatePresentation
            && SessionWorkspace.DataContext is SessionsViewModel { SelectedSessionRecord: { } selected }
            && selected.Authority.IsActive && selected.Authority.SessionId == target && admitted();
        if (!Current()) { return false; }
        if (!IsExpanded) { SetExpanded(true, preservePresentation: true, openChat: false); }
        if (!PrepareDetailsLayout() || !Current() || !SessionWorkspace.ShowConversationPermissions(view, Current, close))
        { return false; }
        UpdateLayout();
        return Current() && view.IsEffectivelyVisible;
    }

    internal void RemoveConversationPermissions(ExactGrantsView view) =>
        SessionWorkspace.RemoveConversationPermissions(view);

    internal Func<bool> CaptureSessionListPresentation()
    {
        var epoch = sessionPresentationEpoch;
        var presented = IsSessionListPresented;
        return () => presented && IsSessionListPresented && epoch == sessionPresentationEpoch;
    }
    internal Func<bool> CaptureSessionWorkspacePresentation()
    {
        var epoch = Interlocked.Read(ref sessionPresentationEpoch);
        var presented = IsSessionWorkspacePresented;
        return () => presented && epoch == Interlocked.Read(ref sessionPresentationEpoch);
    }

    internal void AttachSessions(SessionsViewModel model, SessionsPresentationOwner owner)
    {
        SessionWorkspace.DataContext = model;
        SessionWorkspace.BindListSearchVoice(viewModel, this);
        BindSessionQuestions(model);
        model.BindPendingRequestCapture(session =>
        {
            var view = Volatile.Read(ref sessionQuestionSnapshot)
                .FirstOrDefault(item => item.State.Key.Request.SessionId == session);
            if (view is null) { return null; }
            var current = view.State.CaptureNavigationEligibility();
            return current is null ? null : () => !sessionWindowClosed && viewModel.CanRevealPrivatePresentation
                && Volatile.Read(ref sessionQuestionSnapshot).Contains(view) && current();
        });
        SessionWorkspace.KeepChatSelected();
        KoraActivityHolder.Children.Remove(KoraActivity);
        KoraActivityHolder.IsVisible = false;
        SessionWorkspace.FindControl<ContentControl>("KoraActivityHost")!.Content = KoraActivity;
        MoveInlineQuestionsIntoChat();
        // The Sessions icon shows when any question or permission prompt is waiting, wherever it is.
        SessionsAttentionBadge.Bind(IsVisibleProperty, new MultiBinding
        {
            Converter = BoolConverters.Or,
            Bindings =
            {
                new Binding(nameof(MainViewModel.IsResponseInteractionPending)) { Source = viewModel },
                new Binding(nameof(SessionsViewModel.HasBlockingQuestion)) { Source = model },
            },
        });
        if (!IsExpanded) { SessionWorkspace.IsVisible = true; }
        SessionWorkspace.PresentationChanged += (_, _) => Interlocked.Increment(ref sessionPresentationEpoch);
        owner.Attach(this);
    }

    internal void ShowSessions(bool expanded, bool activate = true, bool preservePresentation = false) =>
        ShowWorkbench(expanded, activate, preservePresentation, present: null);

    internal void ShowSessionReview(bool activity)
    {
        // An addressed command must never open (or create) the most recent chat as a side effect.
        ShowWorkbench(true, activate: true, preservePresentation: false,
            present: () => SessionWorkspace.ShowReviewTarget(activity), openChat: false);
    }

    internal async Task StartNewSessionAsync()
    {
        // Automatic selection can itself create a session on an empty page.
        ShowWorkbench(presentationModeSelected ? IsExpanded : savedExpanded, activate: true,
            preservePresentation: false, present: null, openChat: false);
        if (!IsSessionWorkspacePresented || !viewModel.CanRevealPrivatePresentation
            || SessionWorkspace.DataContext is not SessionsViewModel { CanControlSessionRows: true })
        {
            viewModel.ReportHostInteractionFailure("A new session couldn't start. Open Sessions and choose New session when it's available.");
            return;
        }
        await SessionWorkspace.StartNewChatAsync();
    }

    internal void ShowStartupSessions(bool expanded)
    {
        if (expanded)
        {
            ShowWorkbench(true, activate: false, preservePresentation: false, present: null, openChat: false);
            return;
        }
        ShowActivated = false;
        ShowResponse(openChat: false);
    }

    private void ShowWorkbench(bool expanded, bool activate, bool preservePresentation, Action? present, bool openChat = true)
    {
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation) { return; }
        // Prepare an expanded target while hidden so the first shown frame is final, not compact-then-expanded.
        // Compact preparation stays after showing because it opens the most recent chat against a visible window.
        var preparedHidden = !IsVisible && expanded;
        if (preparedHidden)
        {
            SetExpanded(expanded, preservePresentation, openChat);
            if (IsExpanded == expanded) { present?.Invoke(); }
        }
        if (!IsVisible)
        {
            try { ShowActivated = activate; Show(); }
            catch (InvalidOperationException) when (sessionWindowClosed)
            {
                // Native opening can finish after a reentrant close has destroyed its backend.
                HideResponse();
                return;
            }
        }
        if (sessionWindowClosed || !viewModel.CanRevealPrivatePresentation)
        {
            HideResponse();
            return;
        }
        RestoreMinimizedState();
        if (!preparedHidden)
        {
            SetExpanded(expanded, preservePresentation, openChat);
            if (IsExpanded == expanded) { present?.Invoke(); }
        }
        if (activate) { Activate(); }
    }

    private void SetExpanded(bool expanded, bool preservePresentation = false, bool openChat = true, bool restorePlacement = false)
    {
        var wasExpanded = IsExpanded;
        var targetBounds = expanded ? expandedBounds : compactBounds;
        var targetPosition = targetBounds is null ? Position : new PixelPoint(targetBounds.X, targetBounds.Y);
        var area = getWorkingArea(targetPosition);
        if (expanded && area is { } available
            && (available.Area.Width / available.Scaling < 320 || available.Area.Height / available.Scaling < 300))
        {
            CompactLayoutStatus.Text = "This display cannot fit the minimum 320 by 300 work area. Current response controls remain available; no safe expanded work area is available at this size.";
            return;
        }
        presentationModeSelected = true;
        CompactLayoutStatus.Text = string.Empty;
        if (!preservePresentation) { ClearHostedView(); }
        ResponseViewport.HorizontalScrollBarVisibility = expanded
            ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        ResponseViewport.VerticalScrollBarVisibility = expanded
            ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        ResponseLayout.MinWidth = expanded ? 0 : 480;
        ResponseLayout.MinHeight = expanded ? 0 : 570;
        if (IsExpanded != expanded)
        {
            scaleFitRequested = false;
            placementRevision++;
            if (!restorePlacement) { CaptureModePlacement(); }
            if (!restorePlacement && WindowState == WindowState.Normal)
            {
                if (IsExpanded) { expandedSize = new(Width, Height); }
                else { compactSize = new(Width, Height); }
            }
            applyingPlacement = true;
            try
            {
                WindowState = WindowState.Normal;
                IsExpanded = expanded;
                MinWidth = expanded ? 320 : 480;
                MinHeight = expanded ? 300 : 570;
                var size = expanded ? expandedSize : compactSize;
                var bounds = expanded ? expandedBounds : compactBounds;
                Width = bounds is not null ? bounds.Width : size.Width;
                Height = bounds is not null ? bounds.Height : size.Height;
                if (bounds is not null) { MoveIfNeeded(new(bounds.X, bounds.Y)); }
                KeepOnScreen();
                if (placementLoaded && expanded && expandedRestoreState == WindowState.Maximized)
                { WindowState = WindowState.Maximized; }
            }
            finally { applyingPlacement = false; }
            CaptureNormalBounds();
        }
        ConfigureChrome(expanded);
        Topmost = viewModel.IsResponseTopmost(IsExpanded);
        if (wasExpanded != expanded || !SessionWorkspace.IsVisible) { Interlocked.Increment(ref sessionPresentationEpoch); }
        if (!expanded) { SessionWorkspace.HideDetails(); }
        SessionWorkspace.SetCompactPresentation(!expanded);
        if (!preservePresentation) { SessionWorkspace.IsVisible = true; }
        ExpandSessions.IsVisible = !expanded;
        SessionWorkspace.UpdateResponsiveLayout();
        UpdateNativeReviewLayout();
        UpdateActivityNavigation();
        if (!restorePlacement) { FlushPlacement(); }
        RestartResponseTimeout();
        if (openChat && (!expanded || SessionWorkspace.IsVisible)) { _ = SessionWorkspace.OpenMostRecentChat(); }
    }

    private void MoveIfNeeded(PixelPoint target)
    {
        if (Position != target) { Position = target; }
    }

    private void KeepOnScreen((PixelRect Area, double Scaling)? destination = null)
    {
        if ((destination ?? getWorkingArea(Position)) is not { } screen) { return; }
        var area = screen.Area;
        var scale = screen.Scaling;
        if (!IsExpanded)
        {
            MinWidth = Math.Min(480, area.Width / scale);
            MinHeight = Math.Min(570, area.Height / scale);
        }
        Width = Math.Min(Width, Math.Max(MinWidth, area.Width / scale));
        Height = Math.Min(Height, Math.Max(MinHeight, area.Height / scale));
        var width = (int)Math.Ceiling(Width * scale);
        var height = (int)Math.Ceiling(Height * scale);
        MoveIfNeeded(new(Math.Max(area.X, Math.Min(Position.X, area.Right - width)),
            Math.Max(area.Y, Math.Min(Position.Y, area.Bottom - height))));
    }

    private void OnResponseScalingChanged(object? sender, EventArgs args)
    {
        // Win32 reports the new scale before applying the suggested rectangle. Moving here can
        // re-read the old monitor's DPI for hit testing while the compositor uses the new scale.
        if (!positionInitialized || applyingPlacement || !IsVisible || WindowState != WindowState.Normal) { return; }
        scaleFitRequested = true;
        if (scaleFitPosted) { return; }
        scaleFitPosted = true;
        Dispatcher.UIThread.Post(FitAfterScaleChange, DispatcherPriority.Background);
    }

    private void FitAfterScaleChange()
    {
        scaleFitPosted = false;
        if (!scaleFitRequested) { return; }
        scaleFitRequested = false;
        if (sessionWindowClosed || !IsVisible || applyingPlacement || WindowState != WindowState.Normal) { return; }
        applyingPlacement = true;
        try
        {
            KeepOnScreen(getLiveWorkingArea?.Invoke());
        }
        finally { applyingPlacement = false; }
        CaptureNormalBounds();
    }

    private void OnExpandSessionsClicked(object? sender, RoutedEventArgs args) => viewModel.ShowSessions();
    private void OnCollapseSessionsClicked(object? sender, RoutedEventArgs args) => SetExpanded(false);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnOpenAttention(object? sender, RoutedEventArgs args)
    {
        if (SessionWorkspace.DataContext is not SessionsViewModel sessions) { return; }
        await sessions.OpenNextAttentionAsync();
        if (sessions.SelectedSessionRecord is not null) { ShowSessions(IsExpanded); }
    }

    private void OnSessionPresentationChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty || args.Property == WindowStateProperty)
        {
            scaleFitRequested = false;
            Interlocked.Increment(ref sessionPresentationEpoch);
            if (!IsVisible || WindowState == WindowState.Minimized && SessionWorkspace.HasConversationPermissions)
            { SessionWorkspace.HideDetails(); }
        }
    }
}
