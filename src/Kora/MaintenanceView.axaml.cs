using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Kora;

/// <summary>Update checks and upgrades, shown on the Settings Maintenance page.</summary>
public sealed partial class MaintenanceView : UserControl
{
    public MaintenanceView() => AvaloniaXamlLoader.Load(this);
}