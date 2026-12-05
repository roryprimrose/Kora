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
