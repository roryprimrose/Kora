using System.Windows.Input;

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

using Kora.Application.Infrastructure;

namespace Kora.Controls;

public sealed class SettingActionsButton : Button
{
    public static readonly StyledProperty<string> SettingNameProperty =
        AvaloniaProperty.Register<SettingActionsButton, string>(nameof(SettingName), string.Empty);

    public static readonly StyledProperty<ICommand?> ResetCommandProperty =
        AvaloniaProperty.Register<SettingActionsButton, ICommand?>(nameof(ResetCommand));
    public static readonly StyledProperty<string> SettingIdsProperty =
        AvaloniaProperty.Register<SettingActionsButton, string>(nameof(SettingIds), string.Empty);
    public static readonly StyledProperty<bool> CanCopySettingIdProperty =
        AvaloniaProperty.Register<SettingActionsButton, bool>(nameof(CanCopySettingId), true);

    private static readonly Geometry CogGeometry = Geometry.Parse(
        "F0 M7.5,0 H10.5 L11,2 12,2.6 14,1.6 16.4,4 15.4,6 16,7 18,7.5 "
        + "V10.5 L16,11 15.4,12 16.4,14 14,16.4 12,15.4 11,16 10.5,18 "
        + "H7.5 L7,16 6,15.4 4,16.4 1.6,14 2.6,12 2,11 0,10.5 "
        + "V7.5 L2,7 2.6,6 1.6,4 4,1.6 6,2.6 7,2 Z "
        + "M9,5.5 A3.5,3.5 0 1 0 9,12.5 A3.5,3.5 0 1 0 9,5.5 Z");

    private readonly MenuItem resetItem;
    private MenuItem? copyIdItem;
    private Separator? copyIdSeparator;

    public SettingActionsButton()
    {
        Classes.Add("settings-actions");
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = CogGeometry,
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            StrokeThickness = 1.2,
            StrokeJoin = PenLineJoin.Round,
        };
        icon.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new Binding(nameof(Foreground)) { Source = this });
        Content = icon;
        Width = 32;
        Height = 32;
        Padding = new Thickness(6);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        VerticalContentAlignment = VerticalAlignment.Center;
        resetItem = new MenuItem { Header = "Reset setting" };
        resetItem.Bind(IsEnabledProperty, new Binding(nameof(IsEffectivelyEnabled)) { Source = this });
        Flyout = new MenuFlyout { Items = { resetItem } };
    }

    public string SettingName
    {
        get => GetValue(SettingNameProperty);
        set => SetValue(SettingNameProperty, value);
    }

    public ICommand? ResetCommand
    {
        get => GetValue(ResetCommandProperty);
        set => SetValue(ResetCommandProperty, value);
    }

    public string SettingIds
    {
        get => GetValue(SettingIdsProperty);
        set => SetValue(SettingIdsProperty, value);
    }

    public bool CanCopySettingId
    {
        get => GetValue(CanCopySettingIdProperty);
        set => SetValue(CanCopySettingIdProperty, value);
    }

    internal void BindSettingIdCopy(IReadOnlyList<string> ids, Func<string, Task> copy, Action<Exception> reportFailure)
    {
        if (Flyout is not MenuFlyout menu)
        { throw new InvalidOperationException("Setting ID copy requires the existing settings action menu."); }
        if (ids.Count == 0 || ids.Any(string.IsNullOrWhiteSpace))
        { throw new ArgumentException("Setting ID copy requires exact individual IDs.", nameof(ids)); }
        if (copyIdItem is not null) { menu.Items.Remove(copyIdItem); }
        if (copyIdSeparator is not null) { menu.Items.Remove(copyIdSeparator); }
        copyIdItem = new MenuItem { Header = "Copy Setting ID" };
        AutomationProperties.SetName(copyIdItem, $"Copy Setting ID for {SettingName}");
        if (ids.Count == 1) { copyIdItem.Command = CreateCopy(ids[0]); }
        else
        {
            foreach (var id in ids)
            {
                var item = new MenuItem { Header = id, Command = CreateCopy(id) };
                AutomationProperties.SetName(item, "Copy Setting ID " + id);
                copyIdItem.Items.Add(item);
            }
        }
        copyIdSeparator = new Separator();
        menu.Items.Add(copyIdSeparator);
        menu.Items.Add(copyIdItem);

        AsyncCommand CreateCopy(string id) => new(() => copy(id), reportFailure);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SettingNameProperty)
        {
            var name = $"{SettingName} actions";
            AutomationProperties.SetName(this, name);
            ToolTip.SetTip(this, name);
            AutomationProperties.SetName(resetItem, $"Reset {SettingName} to its default");
        }
        else if (change.Property == ResetCommandProperty)
        {
            resetItem.Command = ResetCommand;
        }
        else if (change.Property == FlyoutProperty)
        {
            if (change.OldValue is FlyoutBase previous) { previous.Opened -= OnMenuOpened; }
            if (change.NewValue is FlyoutBase next) { next.Opened += OnMenuOpened; }
        }
    }

    private void OnMenuOpened(object? sender, EventArgs e)
    {
        if (sender is not MenuFlyout menu) { return; }
        foreach (var item in Actions(menu.Items))
        {
            item.RemoveHandler(MenuItem.ClickEvent, OnActionChosen);
            item.AddHandler(MenuItem.ClickEvent, OnActionChosen, RoutingStrategies.Bubble, handledEventsToo: true);
        }
    }

    private IEnumerable<MenuItem> Actions(ItemCollection items)
    {
        foreach (var item in items.OfType<MenuItem>())
        {
            if (ReferenceEquals(item, copyIdItem)) { continue; }
            yield return item;
            foreach (var child in Actions(item.Items)) { yield return child; }
        }
    }

    // Choosing an action for this setting replaces an unfinished invalid number with the setting's current value,
    // so a reset to the value already saved still clears the error.
    private void OnActionChosen(object? sender, RoutedEventArgs e)
    {
        if (this.GetVisualParent() is not { } card) { return; }
        foreach (var entry in card.GetVisualDescendants().OfType<IDiscardableNumberEntry>()) { entry.DiscardInvalidEntry(); }
    }
}
