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
    private enum RowAction { Rename, Done, Resume, Delete, Permissions, Manage }

    private Func<bool>? renameCurrent;
    private (ListBoxItem Row, Func<RowAction, Task> Invoke)? pendingTick;

    private void BindSessionRowActions()
    {
        SessionList.AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (SessionRow(args.Source) is not { } row) { return; }
            var point = args.GetCurrentPoint(row);
            if (point.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
            {
                // ListBox would otherwise select the row before the menu opens.
                args.Handled = true;
            }
            else if (IsDoneTick(args.Source)) { pendingTick = (row, CaptureRowAction(row)); }
        }, RoutingStrategies.Tunnel);
        SessionList.AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.InitialPressMouseButton != MouseButton.Right || SessionRow(args.Source) is not { } row) { return; }
            args.Handled = true;
            OpenRowMenu(row, PlacementMode.Pointer);
        }, RoutingStrategies.Tunnel);
        SessionList.AddHandler(KeyDownEvent, (_, args) =>
        {
            if (SessionRow(args.Source) is not { } row) { return; }
            if (args.Key == Key.F10 && args.KeyModifiers == KeyModifiers.Shift)
            {
                args.Handled = true;
                OpenRowMenu(row, PlacementMode.BottomEdgeAlignedLeft);
            }
            else if (args.Key is Key.Space or Key.Enter && IsDoneTick(args.Source)) { pendingTick = (row, CaptureRowAction(row)); }
        }, RoutingStrategies.Tunnel);
        // Opening on Apps key-down routes its release to the new menu and dismisses it.
        SessionList.AddHandler(KeyUpEvent, (_, args) =>
        {
            if (args.Key != Key.Apps || SessionRow(args.Source) is not { } row) { return; }
            args.Handled = true;
            OpenRowMenu(row, PlacementMode.BottomEdgeAlignedLeft);
        }, RoutingStrategies.Tunnel);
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
        DetachedFromVisualTree += (_, _) => { pendingTick = null; CloseSessionRename(); };
        DataContextChanged += (_, _) => CloseSessionRename();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia routed Click requires void; the model operation reports its own failures.")]
    private async void OnRowDone(object? sender, RoutedEventArgs args)
    {
        if (SessionRow(sender) is not { } row) { return; }
        var invoke = pendingTick is { } press && press.Row == row ? press.Invoke : CaptureRowAction(row);
        pendingTick = null;
        await (Operation = invoke(RowAction.Done));
    }

    private static ListBoxItem? SessionRow(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();

    private static bool IsDoneTick(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault()?.Classes.Contains("row-done") == true;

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
        else { Add("Resume session", RowAction.Resume, model.CanControlSessionRows); }
        Add("Delete session...", RowAction.Delete, model.CanControlSessionRows);
        menu.Items.Add(new Separator());
        Add("Permissions...", RowAction.Permissions);
        Add("Session management...", RowAction.Manage);
        row.ContextMenu = menu;
        menu.Closed += (_, _) => row.ContextMenu = null;
        menu.Open(row);
    }

    private Func<RowAction, Task> CaptureRowAction(ListBoxItem row)
    {
        var model = observedModel;
        var target = row.DataContext as SessionWorkspaceEntry;
        var source = model?.CaptureCompactSessionSource();
        var presentation = lifecyclePresentation?.Capture();
        var revision = ConversationPresentationRevision;
        return async action =>
        {
            bool Presented() => ReferenceEquals(model, observedModel) && presentation?.Invoke() == true;
            if (model is not { CanRead: true } || target is null || !Presented() || !IsSessionSidebarPresented
                || revision != ConversationPresentationRevision || source?.Invoke() != true
                || !ReferenceEquals(row.DataContext, target) || !model.Sessions.Any(entry => ReferenceEquals(entry, target))
                || action is not (RowAction.Manage or RowAction.Permissions) && !model.CanControlSessionRows)
            { model?.ReportSessionLifecycleStale(); return; }

            var reached = model.CaptureRowNavigation(target);
            if (model.SelectedSessionRecord != target || model.SelectedListSession != target)
            {
                if (model.HasContentSearch) { await model.OpenContentSessionAsync(target); }
                else { await model.OpenAsync(target); }
            }
            if (!Presented() || revision != ConversationPresentationRevision || !reached())
            { model.ReportSessionLifecycleStale(); return; }

            if (action == RowAction.Manage) { ManagementRequested?.Invoke(this, EventArgs.Empty); return; }
            if (action == RowAction.Permissions) { model.PermissionGrantsCommand.Execute(null); return; }
            if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
            ConversationTabs.SelectedItem = ConversationTab;
            var selected = model.CaptureDraftPresentationEligibility();
            var conversation = ConversationPresentationRevision;
            bool Current() => Presented() && selected() && conversation == ConversationPresentationRevision;
            if (!IsConversationPresented || !Current() || !model.CanControlSessionRows) { model.ReportSessionLifecycleStale(); return; }
            CloseSessionRename();
            switch (action)
            {
                case RowAction.Rename:
                    model.CancelSidebarLifecycleReviews();
                    renameCurrent = Current;
                    SessionRenameInput.Text = target.Metadata?.Name.Value ?? SessionName.Default;
                    ValidateSessionRename();
                    SessionRenamePanel.IsVisible = true;
                    SessionRenameInput.Focus();
                    SessionRenameInput.SelectAll();
                    break;
                case RowAction.Delete:
                    await model.ReviewSidebarDeleteAsync(Current);
                    break;
                case RowAction.Done:
                case RowAction.Resume:
                    model.ReviewSessionLifecycle(action == RowAction.Resume, Current);
                    break;
            }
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
