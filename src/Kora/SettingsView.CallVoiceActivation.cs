using Avalonia.Controls;
using Avalonia.Interactivity;
using Kora.Application.Hosting;
using Kora.Application.ViewModels;
using Kora.Core.Hosting;

namespace Kora;

public sealed partial class SettingsView
{
    private const string CallVoiceEnablementId = "settings.calls.input.voice-activation-voice-enablement";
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
            model.ReportHostInteractionFailure("The setting change is still running.",
                "Wait for the current change to Allow voice to turn it on to finish.",
                [new(ResponseActionKind.OpenSettings, "Review Allow voice to turn it on", CallVoiceEnablementId)]);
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
            button.SetCurrentValue(IsEnabledProperty, false);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi,
                () => model.ControlCallVoiceActivationVoiceEnablementAsync(toggle, Eligible));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            model.ReportHostInteractionFailure(exception, "The setting change could not be confirmed.",
                "The change to Allow voice to turn it on could not be confirmed. Inspect the saved setting and its audit before a fresh recovery review. No repeat or undo is confirmed.",
                [new(ResponseActionKind.OpenSettings, "Review Allow voice to turn it on", CallVoiceEnablementId)]);
        }
        finally
        {
            button.SetCurrentValue(IsEnabledProperty, model.CanInspectCallVoiceActivationVoiceEnablement);
            button.IsChecked = model.IsCallVoiceActivationVoiceEnablementOn;
        }
    }
}
