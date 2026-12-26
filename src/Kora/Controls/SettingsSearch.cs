using Avalonia;
using Avalonia.Controls;

namespace Kora.Controls;

public sealed class SettingsSearch : AvaloniaObject
{
    public static readonly AttachedProperty<string> IdProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, string>("Id", string.Empty);
    public static readonly AttachedProperty<string> GroupProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, string>("Group", string.Empty);
    public static readonly AttachedProperty<string> KeywordsProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, string>("Keywords", string.Empty);
    public static readonly AttachedProperty<string> ValueProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, string>("Value", string.Empty);
    public static readonly AttachedProperty<bool> ShowInOverviewProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, bool>("ShowInOverview", true);
    public static readonly AttachedProperty<bool> ShowInGroupProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, bool>("ShowInGroup", true);
    public static readonly AttachedProperty<bool> NeedsAttentionProperty =
        AvaloniaProperty.RegisterAttached<SettingsSearch, Control, bool>("NeedsAttention");

    public static bool GetNeedsAttention(Control control) => control.GetValue(NeedsAttentionProperty);
    public static void SetNeedsAttention(Control control, bool value) => control.SetValue(NeedsAttentionProperty, value);
    public static bool GetShowInOverview(Control control) => control.GetValue(ShowInOverviewProperty);
    public static void SetShowInOverview(Control control, bool value) => control.SetValue(ShowInOverviewProperty, value);
    public static bool GetShowInGroup(Control control) => control.GetValue(ShowInGroupProperty);
    public static void SetShowInGroup(Control control, bool value) => control.SetValue(ShowInGroupProperty, value);

    public static string GetId(Control control) => control.GetValue(IdProperty);
    public static void SetId(Control control, string value) => control.SetValue(IdProperty, value);
    public static string GetGroup(Control control) => control.GetValue(GroupProperty);
    public static void SetGroup(Control control, string value) => control.SetValue(GroupProperty, value);
    public static string GetKeywords(Control control) => control.GetValue(KeywordsProperty);
    public static void SetKeywords(Control control, string value) => control.SetValue(KeywordsProperty, value);
    public static string GetValue(Control control) => control.GetValue(ValueProperty);
    public static void SetValue(Control control, string value) => control.SetValue(ValueProperty, value);
}
