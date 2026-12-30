using System.ComponentModel;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.ViewModels;
using Kora.Controls;
using Kora.Core.Presentation;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    internal enum SessionSidebarGroup { Active, Done }
    private bool updatingSessionGroups;
    private bool restoringSessionGroups;
    private IEnumerable<ListBox> SessionLists => [ActiveSessionList, DoneSessionList];
    internal bool ActiveSessionsExpanded { get; private set; } = true;
    internal bool DoneSessionsExpanded { get; private set; } = true;
    internal event EventHandler<SessionSidebarGroup>? SessionGroupExpansionChanged;

    internal ListBox SessionListFor(SessionWorkspaceEntry entry) =>
        entry.Authority.IsActive ? ActiveSessionList : DoneSessionList;

    internal void BindSidebarMotion(Window owner, MainViewModel main, IMotionPreferenceSource source)
    {
        var motion = new PresenceMotionBinding(enabled => SessionSidebar.Classes.Set("row-motion", enabled), source,
            action => Dispatcher.UIThread.Post(action),
            error => main.ReportHostInteractionFailure(error, "Session animation is off",
                "Kora couldn't read the Windows animation setting. Working sessions still show their status."));
        motion.SetReducedMotion(main.IsReducedMotionEnabled);
        Visual[] visibilitySources = [];
        main.PropertyChanged += OnPreferenceChanged;
        SessionSidebar.AttachedToVisualTree += OnSidebarAttached;
        SessionSidebar.DetachedFromVisualTree += OnSidebarDetached;
        owner.PropertyChanged += OnWindowChanged;
        owner.Closed += OnClosed;
        if (SessionSidebar.IsAttachedToVisualTree()) { ObserveVisibility(); }

        void UpdateMotion() => motion.SetEligible(visibilitySources.Length > 0 && visibilitySources.All(visual => visual.IsVisible)
            && owner.WindowState != WindowState.Minimized && ReferenceEquals(TopLevel.GetTopLevel(SessionSidebar), owner));
        void ObserveVisibility()
        {
            visibilitySources = [SessionSidebar, .. SessionSidebar.GetVisualAncestors()];
            foreach (var visual in visibilitySources) { visual.PropertyChanged += OnVisibilityChanged; }
            UpdateMotion();
        }
        void StopObservingVisibility()
        {
            foreach (var visual in visibilitySources) { visual.PropertyChanged -= OnVisibilityChanged; }
            visibilitySources = [];
        }
        void OnSidebarAttached(object? sender, VisualTreeAttachmentEventArgs args) => ObserveVisibility();
        void OnSidebarDetached(object? sender, VisualTreeAttachmentEventArgs args)
        {
            StopObservingVisibility();
            UpdateMotion();
        }
        void OnVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == IsVisibleProperty) { UpdateMotion(); }
        }
        void OnWindowChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Window.WindowStateProperty) { UpdateMotion(); }
        }
        void OnPreferenceChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (string.Equals(args.PropertyName, nameof(MainViewModel.IsReducedMotionEnabled), StringComparison.Ordinal))
            { motion.SetReducedMotion(main.IsReducedMotionEnabled); }
        }
        void OnClosed(object? sender, EventArgs args)
        {
            owner.Closed -= OnClosed;
            owner.PropertyChanged -= OnWindowChanged;
            SessionSidebar.AttachedToVisualTree -= OnSidebarAttached;
            SessionSidebar.DetachedFromVisualTree -= OnSidebarDetached;
            StopObservingVisibility();
            main.PropertyChanged -= OnPreferenceChanged;
            motion.Dispose();
        }
    }

    internal void RestoreSessionGroups(bool active, bool done)
    {
        restoringSessionGroups = true;
        try
        {
            ActiveSessionsExpanded = active;
            DoneSessionsExpanded = done;
            ActiveSessionGroup.IsExpanded = active;
            DoneSessionGroup.IsExpanded = done;
        }
        finally { restoringSessionGroups = false; }
    }

    private void UpdateSidebarListMode()
    {
        if (this.IsAttachedToVisualTree() && IsVisible) { observedModel?.SetSidebarSessionList(true); }
    }

    private void BindSessionGroups()
    {
        BindGroup(ActiveSessionGroup, ActiveSessionList);
        BindGroup(DoneSessionGroup, DoneSessionList);
        ActiveSessionList.AddHandler(KeyDownEvent, (_, args) => MoveBetweenGroups(ActiveSessionList, args), RoutingStrategies.Tunnel);
        DoneSessionList.AddHandler(KeyDownEvent, (_, args) => MoveBetweenGroups(DoneSessionList, args), RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => { UpdateSidebarListMode(); UpdateSessionGroups(); };
        PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty) { UpdateSidebarListMode(); }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            ActiveSessionList.ItemsSource = null;
            DoneSessionList.ItemsSource = null;
            SessionGroupViewport.IsVisible = false;
        };
    }

    private void BindGroup(Expander group, ListBox list)
    {
        group.PropertyChanged += (_, args) =>
        {
            if (args.Property == Expander.IsExpandedProperty) { SaveChoice(); }
        };
        group.TemplateApplied += (_, args) =>
        {
            if (args.NameScope.Find<ToggleButton>("ExpanderHeader") is not { } header) { return; }
            AutomationProperties.SetName(header, AutomationProperties.GetName(group));
            AutomationProperties.SetHelpText(header, "Show or hide this group. Your choice is saved on this device. Your open conversation stays open.");
            header.AddHandler(KeyDownEvent, (_, key) =>
            {
                if (observedModel?.CanPresentDetails != true) { return; }
                if (key.Key is Key.Left or Key.Right)
                {
                    group.IsExpanded = key.Key == Key.Right;
                    key.Handled = true;
                }
                else if (key.Key == Key.Down && group.IsExpanded && list.Items.Count != 0)
                {
                    SelectGroupRow(list, 0);
                    key.Handled = true;
                }
            }, RoutingStrategies.Tunnel);
        };
        group.Collapsed += (_, _) =>
        {
            foreach (var row in list.GetVisualDescendants().OfType<ListBoxItem>()) { row.ContextMenu?.Close(); }
        };
        group.Expanded += (_, _) =>
        {
            if (observedModel?.CanPresentDetails != true) { UpdateSessionGroups(); return; }
            updatingSessionGroups = true;
            try { list.SelectedItem = observedModel.SelectedListSession; }
            finally { updatingSessionGroups = false; }
        };

        void SaveChoice()
        {
            if (restoringSessionGroups || observedModel?.CanPresentDetails != true || !this.IsAttachedToVisualTree()) { return; }
            var active = ReferenceEquals(group, ActiveSessionGroup);
            if (active) { ActiveSessionsExpanded = group.IsExpanded; }
            else { DoneSessionsExpanded = group.IsExpanded; }
            SessionGroupExpansionChanged?.Invoke(this, active ? SessionSidebarGroup.Active : SessionSidebarGroup.Done);
        }
    }

    private void UpdateSessionGroups()
    {
        var model = observedModel;
        var admitted = model?.CanPresentDetails == true;
        updatingSessionGroups = true;
        try
        {
            SessionGroupViewport.IsVisible = admitted;
            SetRows(ActiveSessionList, admitted ? model!.Sessions.Where(entry => entry.Authority.IsActive).ToArray() : []);
            SetRows(DoneSessionList, admitted ? model!.Sessions.Where(entry => !entry.Authority.IsActive).ToArray() : []);
            ActiveSessionGroup.IsVisible = ActiveSessionList.ItemCount != 0;
            DoneSessionGroup.IsVisible = DoneSessionList.ItemCount != 0;
            var selection = admitted ? model!.SelectedListSession : null;
            ActiveSessionList.SelectedItem = selection;
            DoneSessionList.SelectedItem = selection;
        }
        finally { updatingSessionGroups = false; }

        static void SetRows(ListBox list, SessionWorkspaceEntry[] rows)
        {
            if (list.ItemsSource is not AvaloniaList<SessionWorkspaceEntry> existing)
            {
                list.ItemsSource = new AvaloniaList<SessionWorkspaceEntry>(rows);
                return;
            }
            // Preserve realized containers, focus and selection when a row moves between groups.
            for (var index = existing.Count - 1; index >= 0; index--)
            {
                if (!rows.Any(row => ReferenceEquals(row, existing[index]))) { existing.RemoveAt(index); }
            }
            for (var index = 0; index < rows.Length; index++)
            {
                if (index < existing.Count && ReferenceEquals(existing[index], rows[index])) { continue; }
                var from = existing.IndexOf(rows[index]);
                if (from < 0) { existing.Insert(index, rows[index]); }
                else { existing.Move(from, index); }
            }
        }
    }

    private void MoveBetweenGroups(ListBox source, KeyEventArgs args)
    {
        if (observedModel?.CanRead != true)
        {
            if (args.Key != Key.Tab) { args.Handled = true; }
            return;
        }
        if (args.KeyModifiers != KeyModifiers.None
            || args.Source is not Avalonia.Visual visual
            || !visual.GetSelfAndVisualAncestors().OfType<ListBoxItem>().Any()) { return; }
        if (args.Key == Key.Down && source == ActiveSessionList && source.SelectedIndex == source.ItemCount - 1
            && DoneSessionGroup.IsVisible && DoneSessionGroup.IsExpanded)
        {
            args.Handled = true;
            SelectGroupRow(DoneSessionList, 0);
        }
        else if (args.Key == Key.Up && source == DoneSessionList && source.SelectedIndex == 0
            && ActiveSessionGroup.IsVisible && ActiveSessionGroup.IsExpanded)
        {
            args.Handled = true;
            SelectGroupRow(ActiveSessionList, ActiveSessionList.ItemCount - 1);
        }
    }

    private void SelectGroupRow(ListBox list, int index)
    {
        if (observedModel?.CanRead != true || index < 0 || index >= list.ItemCount) { return; }
        list.SelectedIndex = index;
        UpdateLayout();
        list.ContainerFromIndex(index)?.Focus(NavigationMethod.Directional);
    }
}
