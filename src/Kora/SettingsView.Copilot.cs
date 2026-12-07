using Avalonia.Controls;
using Avalonia.Interactivity;
using Kora.Application.ViewModels;

namespace Kora;

public sealed partial class SettingsView
{
    /// <summary>Where GitHub sign-in shows its code and progress, under GitHub Copilot in Providers.</summary>
    internal Panel? CopilotSignInPanel => disposed ? null : this.FindControl<StackPanel>("CopilotSignInHost");

    private void OnCopilotAccountClicked(object? sender, RoutedEventArgs args) =>
        (DataContext as MainViewModel)?.ConfigureCopilotAccount();
}
