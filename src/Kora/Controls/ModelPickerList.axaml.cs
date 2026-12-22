using System.Collections;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;

using Kora.Application.Presentation;

namespace Kora.Controls;

/// <summary>
/// Shared model picker rows for the composer and Settings: service groups, Pinned, a collapsible Other section, a pin
/// toggle and an optional details chevron. Hosts decide what a row activation means; this control has no authority.
/// </summary>
public sealed partial class ModelPickerList : UserControl
{
    public static readonly StyledProperty<IEnumerable?> GroupsProperty =
        AvaloniaProperty.Register<ModelPickerList, IEnumerable?>(nameof(Groups));
    public static readonly StyledProperty<bool> ShowDetailsProperty =
        AvaloniaProperty.Register<ModelPickerList, bool>(nameof(ShowDetails), true);
    public static readonly StyledProperty<string?> SearchProperty =
        AvaloniaProperty.Register<ModelPickerList, string?>(nameof(Search));
    public static readonly StyledProperty<bool> SettingsPresentationProperty =
        AvaloniaProperty.Register<ModelPickerList, bool>(nameof(SettingsPresentation));
    private readonly ObservableCollection<ChatModelGroup> settingsGroups = [];
    public static readonly RoutedEvent<ModelPickerRowEventArgs> RowInvokedEvent =
        RoutedEvent.Register<ModelPickerList, ModelPickerRowEventArgs>(nameof(RowInvoked), RoutingStrategies.Bubble);
    public static readonly RoutedEvent<ModelPickerRowEventArgs> DetailsRequestedEvent =
        RoutedEvent.Register<ModelPickerList, ModelPickerRowEventArgs>(nameof(DetailsRequested), RoutingStrategies.Bubble);
    public static readonly RoutedEvent<ModelPickerRowEventArgs> PinToggledEvent =
        RoutedEvent.Register<ModelPickerList, ModelPickerRowEventArgs>(nameof(PinToggled), RoutingStrategies.Bubble);

    public ModelPickerList() => AvaloniaXamlLoader.Load(this);

    public IEnumerable? Groups
    {
        get => GetValue(GroupsProperty);
        set => SetValue(GroupsProperty, value);
    }

    public bool ShowDetails
    {
        get => GetValue(ShowDetailsProperty);
        set => SetValue(ShowDetailsProperty, value);
    }

    public bool SettingsPresentation
    {
        get => GetValue(SettingsPresentationProperty);
        set => SetValue(SettingsPresentationProperty, value);
    }

    /// <summary>The host's current search text; only used to explain an empty filtered list.</summary>
    public string? Search
    {
        get => GetValue(SearchProperty);
        set => SetValue(SearchProperty, value);
    }

    public event EventHandler<ModelPickerRowEventArgs>? RowInvoked
    {
        add => AddHandler(RowInvokedEvent, value);
        remove => RemoveHandler(RowInvokedEvent, value);
    }

    public event EventHandler<ModelPickerRowEventArgs>? DetailsRequested
    {
        add => AddHandler(DetailsRequestedEvent, value);
        remove => RemoveHandler(DetailsRequestedEvent, value);
    }

    public event EventHandler<ModelPickerRowEventArgs>? PinToggled
    {
        add => AddHandler(PinToggledEvent, value);
        remove => RemoveHandler(PinToggledEvent, value);
    }

    public event EventHandler<ChatModelGroup>? RecoveryRequested;

    private void OnRecovery(object? sender, RoutedEventArgs args)
    {
        args.Handled = true;
        if (!SettingsPresentation && sender is Button { DataContext: ChatModelGroup { RecoveryLabel: not null } group }
            && Groups?.Cast<ChatModelGroup>().Contains(group) == true)
        { RecoveryRequested?.Invoke(this, group); }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GroupsProperty || change.Property == SettingsPresentationProperty)
        {
            Classes.Set("settings-browser", SettingsPresentation);
            UpdateGroups();
        }
        if (change.Property == GroupsProperty || change.Property == SearchProperty) { UpdateNoSearchMatches(); }
    }

    private void UpdateNoSearchMatches()
    {
        var query = Search?.Trim() ?? string.Empty;
        var empty = Groups?.Cast<ChatModelGroup>().Any(group => group.Rows.Count != 0) != true;
        var message = this.FindControl<TextBlock>("NoSearchMatches")!;
        message.Text = query.Length != 0 && empty ? "No models match \"" + query + "\". Clear the search to see every model." : null;
        message.IsVisible = message.Text is not null;
    }

    private void UpdateGroups()
    {
        var list = this.FindControl<ItemsControl>("GroupList")!;
        if (!SettingsPresentation) { list.ItemsSource = Groups; return; }
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
        var row = focused?.DataContext as ChatModelRow;
        var restore = row is not null && focused!.GetVisualAncestors().Contains(this);
        var pin = focused?.Classes.Contains("model-pin") == true;
        var next = Groups?.Cast<ChatModelGroup>().Where(group => group.Rows.Count > 0).ToArray() ?? [];
        for (var index = 0; index < next.Length; index++)
        {
            var group = next[index];
            var existing = settingsGroups.FirstOrDefault(item => item.Service == group.Service);
            if (existing is null) { settingsGroups.Insert(index, group); }
            else
            {
                var previous = settingsGroups.IndexOf(existing);
                if (previous != index) { settingsGroups.Move(previous, index); }
                existing.UpdateSettings(group);
            }
        }
        while (settingsGroups.Count > next.Length) { settingsGroups.RemoveAt(settingsGroups.Count - 1); }
        list.ItemsSource = settingsGroups;
        if (!restore) { return; }
        Dispatcher.UIThread.Post(() =>
        {
            var current = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Control;
            if (current is not null && !ReferenceEquals(current, focused) && !current.GetVisualAncestors().Contains(this)) { return; }
            var target = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control =>
                control.IsEffectivelyVisible && control.IsEffectivelyEnabled && control.DataContext is ChatModelRow candidate
                && candidate.SameIdentity(row!)
                && control.Classes.Contains(pin ? "model-pin" : "model-row"));
            target?.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void OnRow(object? sender, RoutedEventArgs args) => Raise(sender, RowInvokedEvent, args);

    private void OnDetails(object? sender, RoutedEventArgs args) => Raise(sender, DetailsRequestedEvent, args);

    private void OnPin(object? sender, RoutedEventArgs args) => Raise(sender, PinToggledEvent, args);

    private void Raise(object? sender, RoutedEvent<ModelPickerRowEventArgs> routed, RoutedEventArgs source)
    {
        if (sender is not Control { DataContext: ChatModelRow row }) { return; }
        source.Handled = true;
        if (routed == RowInvokedEvent && !row.Enabled) { return; }
        RaiseEvent(new ModelPickerRowEventArgs(routed, row));
    }
}
