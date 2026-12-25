using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.Interaction;
using Kora.Controls;

namespace Kora;

public sealed partial class ExactGrantsView
{
    private bool clearingSelections;

    private IEnumerable<ScrollableListBox> SectionLists =>
        PermissionSections.GetVisualDescendants().OfType<ScrollableListBox>();

    private void OnSectionAttached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        if (sender is ScrollableListBox list && Workbench.Classes.Contains("conversation"))
        { list.SelectionMode = SelectionMode.Single; }
    }

    private void OnSectionPointerPressed(object? sender, PointerPressedEventArgs args)
    {
        if (!args.KeyModifiers.HasFlag(KeyModifiers.Control)
            && args.Source is Control control && control.FindAncestorOfType<ScrollableListBox>() is { } list)
        { ClearOtherSections(list); }
    }

    private void OnSectionKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key is Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Space
            && !args.KeyModifiers.HasFlag(KeyModifiers.Control)
            && args.Source is Control control && control.FindAncestorOfType<ScrollableListBox>() is { } list)
        { ClearOtherSections(list); }
    }

    private void ClearOtherSections(ScrollableListBox? keep, bool publish = true)
    {
        if (disposed || clearingSelections || observed is not { } state) { return; }
        clearingSelections = true;
        var changed = false;
        try
        {
            foreach (var list in SectionLists)
            {
                if (ReferenceEquals(list, keep) || list.SelectedIndex < 0) { continue; }
                list.SelectedItems?.Clear();
                changed = true;
            }
        }
        finally { clearingSelections = false; }
        if (changed && publish && !state.PermissionRows.IsEmpty) { UpdateSelection(state); }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (disposed || clearingSelections || !ReferenceEquals(sender, args.Source) || observed is not { } state
            || !lifetime.IsPresented || state.PermissionRows.IsEmpty) { return; }
        if (state.IsConversation && sender is ScrollableListBox { SelectedIndex: >= 0 } selected)
        { ClearOtherSections(selected, publish: false); }
        UpdateSelection(state);
    }

    private void UpdateSelection(ExactGrantsViewModel state)
    {
        try
        {
            var rows = SectionLists.Where(list => list.IsEffectivelyVisible)
                .SelectMany(list => list.SelectedItems!.OfType<PermissionGrantRow>()).ToArray();
            state.SelectedPermission = rows.Length == 1 ? rows[0] : null;
            state.SetPermissionSelection(rows);
        }
        catch (InvalidOperationException exception) { state.ReportFailure(exception); }
    }

    private void OnSectionCollapsed(object? sender, RoutedEventArgs args)
    {
        if (disposed || !ReferenceEquals(sender, args.Source) || observed is not { } state) { return; }
        if (ReferenceEquals(sender, WebsiteRules) && state.EditingWebsiteRule) { state.CancelWebsiteRule(); }
        ClearOtherSections(null);
    }

    private void OnBeginWebsiteRule(object? sender, RoutedEventArgs args)
    {
        if (disposed || !lifetime.IsPresented || observed is not { } state) { return; }
        try
        {
            ClearOtherSections(null);
            state.BeginWebsiteRule();
            Dispatcher.UIThread.Post(() =>
            {
                if (disposed || !lifetime.IsPresented || !ReferenceEquals(observed, state) || !state.EditingWebsiteRule) { return; }
                UriPermissionPattern.BringIntoView();
                UriPermissionPattern.Focus();
            }, DispatcherPriority.Loaded);
        }
        catch (InvalidOperationException exception) { state.ReportFailure(exception); }
    }

    private void OnCancelWebsiteRule(object? sender, RoutedEventArgs args)
    {
        if (disposed || observed is not { } state) { return; }
        state.CancelWebsiteRule();
        NewWebsiteRule.Focus();
    }
}
