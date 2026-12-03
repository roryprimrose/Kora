using System.Windows.Input;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Kora.Controls;

/// <summary>
/// Applies a setting as soon as the user changes its control, through the setting's existing command.
/// </summary>
/// <remarks>
/// Only user input applies: a dropdown whose list or selection is refreshed from the saved value does not run the
/// command. A checkbox keeps showing the saved state until its command changes that state, so a failed or refused
/// change never looks applied.
/// </remarks>
public sealed class SettingApply : AvaloniaObject
{
    public static readonly AttachedProperty<ICommand?> CommandProperty =
        AvaloniaProperty.RegisterAttached<SettingApply, Control, ICommand?>("Command");
    public static readonly AttachedProperty<ICommand?> OnCommandProperty =
        AvaloniaProperty.RegisterAttached<SettingApply, ToggleButton, ICommand?>("OnCommand");
    public static readonly AttachedProperty<ICommand?> OffCommandProperty =
        AvaloniaProperty.RegisterAttached<SettingApply, ToggleButton, ICommand?>("OffCommand");
    private static readonly AttachedProperty<bool> UserSelectingProperty =
        AvaloniaProperty.RegisterAttached<SettingApply, Control, bool>("UserSelecting");

    static SettingApply()
    {
        CommandProperty.Changed.AddClassHandler<Control>(OnCommandChanged);
        OnCommandProperty.Changed.AddClassHandler<ToggleButton>(OnToggleCommandChanged);
        OffCommandProperty.Changed.AddClassHandler<ToggleButton>(OnToggleCommandChanged);
    }

    public static ICommand? GetCommand(Control control) => control.GetValue(CommandProperty);
    public static void SetCommand(Control control, ICommand? value) => control.SetValue(CommandProperty, value);
    public static ICommand? GetOnCommand(ToggleButton control) => control.GetValue(OnCommandProperty);
    public static void SetOnCommand(ToggleButton control, ICommand? value) => control.SetValue(OnCommandProperty, value);
    public static ICommand? GetOffCommand(ToggleButton control) => control.GetValue(OffCommandProperty);
    public static void SetOffCommand(ToggleButton control, ICommand? value) => control.SetValue(OffCommandProperty, value);

    private static void OnCommandChanged(Control control, AvaloniaPropertyChangedEventArgs args)
    {
        switch (control)
        {
            case SelectingItemsControl selector: OnSelectorCommandChanged(selector, args); break;
            case Slider slider: OnSliderCommandChanged(slider, args); break;
            case ToggleButton toggle:
                toggle.Click -= OnToggleCommandClick;
                if (args.NewValue is not null) { toggle.Click += OnToggleCommandClick; }
                break;
            default: OnTextCommandChanged(control, args); break;
        }
    }

    // A two-way checkbox has already changed its value, so the command applies it.
    private static void OnToggleCommandClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Control control) { Execute(GetCommand(control)); }
    }

    private static void OnSelectorCommandChanged(SelectingItemsControl selector, AvaloniaPropertyChangedEventArgs args)
    {
        selector.RemoveHandler(InputElement.PointerReleasedEvent, OnSelectorInput);
        selector.RemoveHandler(InputElement.KeyDownEvent, OnSelectorInput);
        selector.SelectionChanged -= OnSelectionChanged;
        if (args.NewValue is null) { return; }
        // Tunnelling runs before the control's own handlers select the item, so the change is known to be the user's.
        selector.AddHandler(InputElement.PointerReleasedEvent, OnSelectorInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        selector.AddHandler(InputElement.KeyDownEvent, OnSelectorInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        selector.SelectionChanged += OnSelectionChanged;
    }

    private static void OnSelectorInput(object? sender, RoutedEventArgs args)
    {
        if (sender is not Control selector) { return; }
        selector.SetValue(UserSelectingProperty, true);
        Dispatcher.UIThread.Post(() => selector.SetValue(UserSelectingProperty, false), DispatcherPriority.Background);
    }

    private static void OnSelectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (sender is not SelectingItemsControl selector || !selector.GetValue(UserSelectingProperty)
            || selector.SelectedItem is null || args.AddedItems.Count == 0) { return; }
        selector.SetValue(UserSelectingProperty, false);
        Execute(GetCommand(selector));
    }

    // A slider applies once the user lets go or finishes a key press, not at every step of a drag.
    private static void OnSliderCommandChanged(Slider slider, AvaloniaPropertyChangedEventArgs args)
    {
        slider.RemoveHandler(InputElement.PointerReleasedEvent, OnSliderInput);
        slider.RemoveHandler(InputElement.PointerCaptureLostEvent, OnSliderInput);
        slider.RemoveHandler(InputElement.KeyUpEvent, OnSliderInput);
        if (args.NewValue is null) { return; }
        slider.AddHandler(InputElement.PointerReleasedEvent, OnSliderInput, RoutingStrategies.Bubble, handledEventsToo: true);
        slider.AddHandler(InputElement.PointerCaptureLostEvent, OnSliderInput, RoutingStrategies.Bubble, handledEventsToo: true);
        slider.AddHandler(InputElement.KeyUpEvent, OnSliderInput, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    // The command decides whether the value differs from the saved value.
    private static void OnSliderInput(object? sender, RoutedEventArgs args)
    {
        if (sender is Control slider) { Execute(GetCommand(slider)); }
    }

    private static void OnTextCommandChanged(Control text, AvaloniaPropertyChangedEventArgs args)
    {
        text.KeyDown -= OnTextKeyDown;
        text.LostFocus -= OnTextLostFocus;
        if (args.NewValue is null) { return; }
        text.KeyDown += OnTextKeyDown;
        text.LostFocus += OnTextLostFocus;
    }

    private static void OnTextKeyDown(object? sender, KeyEventArgs args)
    {
        if (sender is not Control text || args.Key != Key.Enter || args.KeyModifiers != KeyModifiers.None) { return; }
        Execute(GetCommand(text));
        args.Handled = true;
    }

    // The command decides whether the text differs from the saved value and is valid.
    private static void OnTextLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is Control text) { Execute(GetCommand(text)); }
    }

    private static void OnToggleCommandChanged(ToggleButton toggle, AvaloniaPropertyChangedEventArgs args)
    {
        toggle.Click -= OnToggleClick;
        if (GetOnCommand(toggle) is not null || GetOffCommand(toggle) is not null) { toggle.Click += OnToggleClick; }
    }

    private static void OnToggleClick(object? sender, RoutedEventArgs args)
    {
        if (sender is not ToggleButton toggle) { return; }
        var requested = toggle.IsChecked == true;
        // The click only requests the change; the saved state is shown until the command updates the binding.
        toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, !requested);
        // A checkbox in a list item applies to that item, so the item is selected first.
        if (toggle.FindAncestorOfType<ListBoxItem>() is { } item && item.FindAncestorOfType<ListBox>() is { } list)
        { list.SelectedItem = item.DataContext; }
        Execute(requested ? GetOnCommand(toggle) : GetOffCommand(toggle));
    }

    private static void Execute(ICommand? command)
    {
        if (command?.CanExecute(null) == true) { command.Execute(null); }
    }
}
