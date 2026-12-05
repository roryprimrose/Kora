using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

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

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GroupsProperty) { this.FindControl<ItemsControl>("GroupList")!.ItemsSource = Groups; }
        if (change.Property == GroupsProperty || change.Property == SearchProperty) { UpdateNoSearchMatches(); }
    }

    private void UpdateNoSearchMatches()
    {
        var query = Search?.Trim() ?? string.Empty;
        var empty = Groups?.Cast<object>().Any() != true;
        var message = this.FindControl<TextBlock>("NoSearchMatches")!;
        message.Text = query.Length != 0 && empty ? "No models match \"" + query + "\". Clear the search to see every model." : null;
        message.IsVisible = message.Text is not null;
    }

    private void OnRow(object? sender, RoutedEventArgs args) => Raise(sender, RowInvokedEvent, args);

    private void OnDetails(object? sender, RoutedEventArgs args) => Raise(sender, DetailsRequestedEvent, args);

    private void OnPin(object? sender, RoutedEventArgs args) => Raise(sender, PinToggledEvent, args);

    private void Raise(object? sender, RoutedEvent<ModelPickerRowEventArgs> routed, RoutedEventArgs source)
    {
        if (sender is not Control { DataContext: ChatModelRow row }) { return; }
        source.Handled = true;
        RaiseEvent(new ModelPickerRowEventArgs(routed, row));
    }
}
