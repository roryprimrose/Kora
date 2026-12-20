using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Kora;

public sealed partial class SettingsView
{
    /// <summary>Where GitHub sign-in shows its code and progress, under Models > GitHub Copilot.</summary>
    internal Panel? CopilotSignInPanel => disposed ? null : this.FindControl<StackPanel>("CopilotSignInHost");

    internal void ShowCopilotAccount()
    {
        if (IsNativePresented && !disposed)
        { settingsTabs.ShowGroup(providersTab, "GitHub Copilot"); }
    }

    private void OnCopilotAccountClicked(object? sender, RoutedEventArgs args)
    {
        if (sender is not Button { Content: string displayed } button || !IsNativePresented) { return; }
        var current = CapturePresentation();
        bool StillPresented() => current() && IsNativePresented
            && ReferenceEquals(button, this.FindControl<Button>("CopilotAccountButton"))
            && ReferenceEquals(button.DataContext, model) && button.IsEffectivelyVisible && button.IsEffectivelyEnabled
            && string.Equals(displayed, button.Content as string, StringComparison.Ordinal)
            && string.Equals(displayed, model.CopilotAccountAction, StringComparison.Ordinal);
        if (StillPresented()) { model.ConfigureCopilotAccountFromSettings(StillPresented); }
    }
}
