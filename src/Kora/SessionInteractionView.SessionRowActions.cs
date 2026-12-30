using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private enum RowAction { Rename, Done, Resume, Delete, Permissions }

    private Func<bool>? renameCurrent;
    private (ListBoxItem Row, Func<RowAction, Task> Invoke)? pendingRowAction;

    private void BindSessionRowActions()
    {
        foreach (var list in SessionLists)
        {
            list.AddHandler(PointerPressedEvent, (_, args) =>
            {
                if (SessionRow(args.Source) is not { } row) { return; }
                var point = args.GetCurrentPoint(row);
                if (point.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
                {
                    // ListBox would otherwise select the row before the menu opens.
                    args.Handled = true;
                }
                else if (IsRowActionButton(args.Source)) { pendingRowAction = (row, CaptureRowAction(row)); }
            }, RoutingStrategies.Tunnel);
            list.AddHandler(PointerReleasedEvent, (_, args) =>
            {
                if (args.InitialPressMouseButton != MouseButton.Right || SessionRow(args.Source) is not { } row) { return; }
                args.Handled = true;
                OpenRowMenu(row, PlacementMode.Pointer);
            }, RoutingStrategies.Tunnel);
            list.AddHandler(KeyDownEvent, (_, args) =>
            {
                if (SessionRow(args.Source) is not { } row) { return; }
                if (args.Key == Key.F10 && args.KeyModifiers == KeyModifiers.Shift)
                {
                    args.Handled = true;
                    OpenRowMenu(row, PlacementMode.BottomEdgeAlignedLeft);
                }
                else if (args.Key is Key.Space or Key.Enter && IsRowActionButton(args.Source)) { pendingRowAction = (row, CaptureRowAction(row)); }
            }, RoutingStrategies.Tunnel);
            // Opening on Apps key-down routes its release to the new menu and dismisses it.
            list.AddHandler(KeyUpEvent, (_, args) =>
            {
                if (args.Key != Key.Apps || SessionRow(args.Source) is not { } row) { return; }
                args.Handled = true;
                OpenRowMenu(row, PlacementMode.BottomEdgeAlignedLeft);
            }, RoutingStrategies.Tunnel);
        }
        SessionRenameInput.TextChanged += (_, _) => ValidateSessionRename();
        SessionRenameInput.KeyDown += async (_, args) =>
        {
            if (args.Key is not (Key.Escape or Key.Enter)) { return; }
            args.Handled = true;
            if (args.Key == Key.Escape) { CloseSessionRename(); }
            else { await (Operation = SaveSessionRenameAsync()); }
        };
        ConfirmSessionRename.Click += async (_, _) => await (Operation = SaveSessionRenameAsync());
        CancelSessionRename.Click += (_, _) => CloseSessionRename();
        PresentationChanged += (_, _) => { if (!IsConversationPresented) { CloseSessionRename(); } };
        DetachedFromVisualTree += (_, _) => { pendingRowAction = null; CloseSessionRename(); };
        DataContextChanged += (_, _) => CloseSessionRename();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnRowDone(object? sender, RoutedEventArgs args) => await RunRowActionAsync(sender, RowAction.Done);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnRowRestore(object? sender, RoutedEventArgs args) => await RunRowActionAsync(sender, RowAction.Resume);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnRowDelete(object? sender, RoutedEventArgs args) => await RunRowActionAsync(sender, RowAction.Delete);

    private Task RunRowActionAsync(object? sender, RowAction action)
    {
        if (SessionRow(sender) is not { } row) { return Task.CompletedTask; }
        var invoke = pendingRowAction is { } press && press.Row == row ? press.Invoke : CaptureRowAction(row);
        pendingRowAction = null;
        return Operation = invoke(action);
    }

    private static ListBoxItem? SessionRow(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();

    private static bool IsRowActionButton(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault() is { } button
        && (button.Classes.Contains("row-done") || button.Classes.Contains("row-restore") || button.Classes.Contains("row-delete"));

    private void OpenRowMenu(ListBoxItem row, PlacementMode placement)
    {
        if (row.DataContext is not SessionWorkspaceEntry target || observedModel is not { CanRead: true } model) { return; }
        var invoke = CaptureRowAction(row);
        var menu = new ContextMenu { Placement = placement };
        void Add(string label, RowAction action, bool enabled = true)
        {
            var item = new MenuItem { Header = label, IsEnabled = enabled };
            item.Click += async (_, _) =>
            {
                menu.Close();
                await (Operation = invoke(action));
            };
            menu.Items.Add(item);
        }
        Add("Rename", RowAction.Rename, model.CanControlSessionRows);
        if (target.Authority.IsActive) { Add("Mark done", RowAction.Done, model.CanControlSessionRows); }
        else { Add("Restore session", RowAction.Resume, model.CanControlSessionRows); }
        Add("Delete session...", RowAction.Delete, model.CanControlSessionRows);
        menu.Items.Add(new Separator());
        Add("Permissions...", RowAction.Permissions, target.Authority.IsActive && model.CanControlSessionRows);
        row.ContextMenu = menu;
        menu.Closed += (_, _) => row.ContextMenu = null;
        menu.Open(row);
    }

    private Func<RowAction, Task> CaptureRowAction(ListBoxItem row)
    {
        var model = observedModel;
        var target = row.DataContext as SessionWorkspaceEntry;
        var running = model?.CaptureMarkDoneTarget(target);
        var source = model?.CaptureCompactSessionSource();
        var input = model?.SessionLifecycleInputRevision;
        var presentation = lifecyclePresentation?.Capture();
        var revision = ConversationPresentationRevision;
        var editorFocused = SessionComposer.IsFocused;
        return async action =>
        {
            bool Presented() => ReferenceEquals(model, observedModel) && presentation?.Invoke() == true;
            if (model is null) { return; }
            var readable = model.CanRead;
            if (!readable || target is null)
            {
                model.ReportSessionLifecycleStale(readable ? SessionLifecycleStaleCheck.RowTargetMissing
                    : SessionLifecycleStaleCheck.RowSessionsUnavailable);
                return;
            }
            SessionLifecycleStaleCheck? rowStale =
                !Presented() ? SessionLifecycleStaleCheck.RowPresentationChanged
                : !IsSessionSidebarPresented ? SessionLifecycleStaleCheck.RowSidebarHidden
                : !row.IsEffectivelyVisible ? SessionLifecycleStaleCheck.RowHidden
                : revision != ConversationPresentationRevision ? SessionLifecycleStaleCheck.RowConversationPresentationChanged
                : source?.Invoke() != true ? SessionLifecycleStaleCheck.RowListSourceChanged
                : input != model.SessionLifecycleInputRevision ? SessionLifecycleStaleCheck.RowComposerInputChanged
                : !ReferenceEquals(row.DataContext, target) ? SessionLifecycleStaleCheck.RowContainerReused
                : !model.Sessions.Any(entry => ReferenceEquals(entry, target)) ? SessionLifecycleStaleCheck.RowTargetNotListed
                : !model.CanControlSessionRows ? SessionLifecycleStaleCheck.RowSessionControlUnavailable
                : action == RowAction.Permissions && !target.Authority.IsActive ? SessionLifecycleStaleCheck.RowPermissionsUnavailable
                : null;
            if (rowStale is { } rowCheck) { model.ReportSessionLifecycleStale(rowCheck); return; }

            if (action is RowAction.Done or RowAction.Resume)
            {
                CloseSessionRename();
                if (action == RowAction.Done && model.SelectedSessionRecord != target && editorFocused && row.IsKeyboardFocusWithin)
                { SessionComposer.Focus(); }
                await model.ChangeNativeLifecycleAsync(target, action == RowAction.Resume,
                    () => Presented() && revision == ConversationPresentationRevision && source?.Invoke() == true, running);
                return;
            }

            if (action == RowAction.Delete)
            {
                CloseSessionRename();
                RowDeleteQuestion.ReturnFocus = row;
                await model.ReviewRowDeleteAsync(target, () => Presented() && revision == ConversationPresentationRevision);
                return;
            }

            var reached = model.CaptureRowNavigation(target);
            if (model.SelectedSessionRecord != target || model.SelectedListSession != target)
            {
                if (model.HasContentSearch) { await model.OpenContentSessionAsync(target); }
                else { await model.OpenAsync(target); }
            }
            if ((!Presented() ? SessionLifecycleStaleCheck.NavigationPresentationChanged
                : revision != ConversationPresentationRevision ? SessionLifecycleStaleCheck.NavigationConversationPresentationChanged
                : reached()) is { } navigationCheck)
            { model.ReportSessionLifecycleStale(navigationCheck); return; }

            if (action == RowAction.Permissions) { await OpenConversationPermissionsAsync(model, Presented); return; }
            if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
            ConversationTabs.SelectedItem = ConversationTab;
            var selected = model.CaptureDraftPresentationEligibility();
            var conversation = ConversationPresentationRevision;
            bool Current() => Presented() && selected() && conversation == ConversationPresentationRevision;
            if ((!IsConversationPresented ? SessionLifecycleStaleCheck.ReviewConversationNotPresented
                : !Presented() ? SessionLifecycleStaleCheck.ReviewPresentationChanged
                : !selected() ? SessionLifecycleStaleCheck.ReviewDraftEligibilityChanged
                : conversation != ConversationPresentationRevision ? SessionLifecycleStaleCheck.ReviewConversationPresentationChanged
                : !model.CanControlSessionRows ? SessionLifecycleStaleCheck.ReviewSessionControlUnavailable
                : (SessionLifecycleStaleCheck?)null) is { } reviewCheck)
            { model.ReportSessionLifecycleStale(reviewCheck); return; }
            CloseSessionRename();
            model.CancelSidebarLifecycleReviews();
            renameCurrent = Current;
            SessionRenameInput.Text = target.Metadata?.Name.Value ?? SessionName.Default;
            ValidateSessionRename();
            SessionRenamePanel.IsVisible = true;
            SessionRenameInput.Focus();
            SessionRenameInput.SelectAll();
        };
    }

    private SessionName? ValidateSessionRename()
    {
        SessionName? name;
        try { name = new(SessionRenameInput.Text ?? string.Empty); }
        catch (InvalidDataException) { name = null; }
        SessionRenameInput.Classes.Set("invalid", name is null);
        SessionRenameError.IsVisible = name is null;
        ConfirmSessionRename.IsEnabled = name is not null;
        return name;
    }

    private Task SaveSessionRenameAsync()
    {
        if (renameCurrent?.Invoke() != true || observedModel is not { CanControlSessionRows: true } model)
        {
            CloseSessionRename();
            observedModel?.ReportSessionLifecycleStale();
            return Task.CompletedTask;
        }
        if (ValidateSessionRename() is not { } name) { return Task.CompletedTask; }
        CloseSessionRename();
        return model.RenameAsync(name);
    }

    private void CloseSessionRename()
    {
        renameCurrent = null;
        SessionRenamePanel.IsVisible = false;
        SessionRenameInput.Text = null;
    }
}
