using Avalonia;
using Avalonia.Controls;

namespace Kora.Controls;

public sealed class SettingsPage : ContentControl
{
    protected override Type StyleKeyOverride => typeof(ContentControl);

    public static readonly StyledProperty<string> HeaderProperty =
        AvaloniaProperty.Register<SettingsPage, string>(nameof(Header), string.Empty);

    /// <summary>Status pages such as Readiness have no individual settings, so a "settings shown" count would mislead.</summary>
    public static readonly StyledProperty<bool> ShowsSettingCountProperty =
        AvaloniaProperty.Register<SettingsPage, bool>(nameof(ShowsSettingCount), true);

    public string Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public bool ShowsSettingCount
    {
        get => GetValue(ShowsSettingCountProperty);
        set => SetValue(ShowsSettingCountProperty, value);
    }
}
