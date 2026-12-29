using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private bool narrowSidebarRequested;
    private bool previouslyNarrow;
    private bool compactPresentation;
    internal static readonly DirectProperty<SessionInteractionView, bool> IsCompactPresentationProperty =
        AvaloniaProperty.RegisterDirect<SessionInteractionView, bool>(nameof(IsCompactPresentation), view => view.compactPresentation);

    /// <summary>True while the small conversation view hides the sidebar, Activity and session actions.</summary>
    public bool IsCompactPresentation => compactPresentation;

    internal void SetCompactPresentation(bool compact)
    {
        if (compactPresentation == compact) { return; }
        SetAndRaise(IsCompactPresentationProperty, ref compactPresentation, compact);
        narrowSidebarRequested = false;
        if (compact) { ConversationTabs.SelectedItem = ConversationTab; }
        RetireResponsivePresentation();
        UpdateResponsiveLayout();
    }
    internal event EventHandler? PresentationChanged;
    internal bool IsSessionSidebarPresented => SessionSidebar.IsEffectivelyVisible;
    private bool IsNarrow => Bounds.Width > 0 && Bounds.Width < 1000;

    internal void UpdateResponsiveLayout()
    {
        var narrow = IsNarrow;
        if (narrow && !previouslyNarrow) { RememberSplit(); }
        var sidebar = !compactPresentation && (!narrow || narrowSidebarRequested);
        var sidebarChanged = SessionSidebar.IsVisible != sidebar;
        SessionSidebar.IsVisible = sidebar;
        SessionSidebarDivider.IsVisible = !compactPresentation && !narrow;
        SessionLayout.ColumnDefinitions[0].Width = sidebar ? new GridLength(230) : new GridLength(0);
        SessionLayout.ColumnDefinitions[1].Width = sidebar && !narrow ? GridLength.Auto : new GridLength(0);
        // Spacing still applies beside collapsed columns, which would offset the conversation from the left edge.
        SessionLayout.ColumnSpacing = sidebar && !narrow ? 10 : 0;
        ToggleSessionSidebar.IsVisible = narrow && !compactPresentation;
        HideSessionSidebar.IsVisible = narrow && sidebar && !compactPresentation;
        ConversationHeadingHost.IsVisible = !compactPresentation;
        SessionSwitcherButton.IsVisible = compactPresentation;
        if (!compactPresentation) { SessionSwitcherButton.IsChecked = false; }
        ActivityTab.IsVisible = !compactPresentation;
        ShowActivity.IsVisible = !compactPresentation;
        ReadSessionLogs.IsVisible = !compactPresentation;
        ReadSessionAudit.IsVisible = !compactPresentation;
        ChatMenuButton.IsVisible = !compactPresentation;
        if (narrow && sidebar)
        {
            SessionLayout.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            ReadingPanes.IsVisible = false;
        }
        else { ReadingPanes.IsVisible = true; }
        ConversationPane.IsVisible = !narrow || !DetailsVisible;
        DetailsDivider.IsVisible = DetailsVisible && !narrow;
        ShowChatPane.IsVisible = DetailsVisible && narrow;
        RefreshReturnNavigation();
        DetailsPane.MinWidth = narrow ? 0 : 400;
        ReadingPanes.ColumnDefinitions[0].MinWidth = DetailsDivider.IsVisible ? ConversationPane.MinWidth : 0;
        ReadingPanes.ColumnDefinitions[2].MinWidth = DetailsDivider.IsVisible ? DetailsPane.MinWidth : 0;
        if (narrow || previouslyNarrow)
        {
            ReadingPanes.ColumnDefinitions[0].Width = narrow && DetailsVisible ? new GridLength(0) : conversationWidth;
            ReadingPanes.ColumnDefinitions[1].Width = DetailsVisible && !narrow ? new GridLength(6) : new GridLength(0);
            ReadingPanes.ColumnDefinitions[2].Width = DetailsVisible ? detailWidth : new GridLength(0);
        }
        previouslyNarrow = narrow;
        if (sidebarChanged) { PresentationChanged?.Invoke(this, EventArgs.Empty); }
    }

    private void OnToggleSessionSidebar(object? sender, RoutedEventArgs args)
    {
        narrowSidebarRequested = !narrowSidebarRequested;
        HideDetails();
        RetireResponsivePresentation();
        UpdateResponsiveLayout();
    }

    private void OnShowChatPane(object? sender, RoutedEventArgs args)
    {
        HideDetailsAndRestoreFocus();
        RetireResponsivePresentation();
        UpdateResponsiveLayout();
    }

    private void RetireResponsivePresentation(bool resize = false)
    {
        AttachmentMenu.IsOpen = false;
        Interlocked.Increment(ref conversationPresentationRevision);
        if (resize) { replyPresentation.RetireForResize(); }
        else { replyPresentation.Retire(); }
        conversationReader.Suspend();
        PresentationChanged?.Invoke(this, EventArgs.Empty);
    }
}
