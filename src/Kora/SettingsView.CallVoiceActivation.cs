using Avalonia.Controls;
using Avalonia.Interactivity;
using Kora.Application.Hosting;
using Kora.Core.Hosting;

namespace Kora;

public sealed partial class SettingsView
{
    private const string CallVoiceEnablementId = "calls.voice-activation-voice-enablement";
    private bool callVoiceEnablementShown;

    internal Task CallVoiceActivationVoiceEnablementWork { get; private set; } = Task.CompletedTask;

    // Reads the saved choice when Calls becomes visible, so the toggle shows it; reading changes nothing.
    private void InspectCallVoiceActivationVoiceEnablement()
    {
        if (!model.CanInspectCallVoiceActivationVoiceEnablement) { return; }
        _ = StartCallVoiceActivationVoiceEnablementAsync(this.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement"), toggle: false);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia click boundary awaits the owned operation with explicit failure presentation.")]
    private async void OnCallVoiceActivationVoiceEnablementClick(object? sender, RoutedEventArgs args)
    {
        await StartCallVoiceActivationVoiceEnablementAsync(sender, toggle: true);
    }

    private Task StartCallVoiceActivationVoiceEnablementAsync(object? sender, bool toggle)
    {
        if (!CallVoiceActivationVoiceEnablementWork.IsCompleted)
        {
            model.ReportHostInteractionFailure("Wait for the current native call voice enablement operation.");
            return Task.CompletedTask;
        }
        return CallVoiceActivationVoiceEnablementWork = RunCallVoiceActivationVoiceEnablementAsync(sender, toggle);
    }

    private async Task RunCallVoiceActivationVoiceEnablementAsync(object? sender, bool toggle)
    {
        if (sender is not CheckBox button) { throw new InvalidOperationException("The native call voice enablement toggle is unavailable."); }
        try
        {
            nativeLifetime.Refresh();
            if (!settingsTabs.IsSettingVisible(CallVoiceEnablementId) || !button.IsEffectivelyVisible)
            { throw new InvalidOperationException("The original call voice enablement setting is not visible."); }
            var current = nativeLifetime.Capture();
            bool Eligible() => current() && !disposed && IsActive && IsNativePresented;
            button.IsEnabled = false;
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.ControlCallVoiceActivationVoiceEnablementAsync(toggle, Eligible));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            model.ReportHostInteractionFailure("Call voice activation voice enablement is not confirmed. Inspect saved settings and audit before recovery; no retry or rollback is claimed. Failure type: "
                + exception.GetType().Name);
        }
        finally
        {
            button.IsEnabled = true;
            button.IsChecked = model.IsCallVoiceActivationVoiceEnablementOn;
        }
    }
}
