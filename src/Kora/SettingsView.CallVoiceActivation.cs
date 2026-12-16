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
    private bool callVoiceEnablementWorkActive;
    private bool callVoiceEnablementInspectionPending;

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
        if (callVoiceEnablementWorkActive)
        {
            if (!toggle)
            {
                callVoiceEnablementInspectionPending = true;
                return CallVoiceActivationVoiceEnablementWork;
            }
            model.ReportHostInteractionFailure("The setting change is still running.",
                "Wait for the current change to Allow voice to turn it on to finish.",
                [new(ResponseActionKind.OpenSettings, "Review Allow voice to turn it on", CallVoiceEnablementId)]);
            return Task.CompletedTask;
        }
        callVoiceEnablementWorkActive = true;
        return CallVoiceActivationVoiceEnablementWork = RunCallVoiceActivationVoiceEnablementAsync(sender, toggle);
    }

    private async Task RunCallVoiceActivationVoiceEnablementAsync(object? sender, bool toggle)
    {
        try
        {
            await RunCallVoiceActivationVoiceEnablementOperationAsync(sender, toggle);
            while (callVoiceEnablementInspectionPending)
            {
                callVoiceEnablementInspectionPending = false;
                if (!disposed && IsNativePresented && IsActive && settingsTabs.IsSettingVisible(CallVoiceEnablementId))
                {
                    await RunCallVoiceActivationVoiceEnablementOperationAsync(
                        this.FindControl<CheckBox>("CallVoiceActivationVoiceEnablement"), toggle: false);
                }
            }
        }
        finally
        {
            callVoiceEnablementInspectionPending = false;
            callVoiceEnablementWorkActive = false;
        }
    }

    private async Task RunCallVoiceActivationVoiceEnablementOperationAsync(object? sender, bool toggle)
    {
        if (sender is not CheckBox button) { throw new InvalidOperationException("The native call voice enablement toggle is unavailable."); }
        Func<bool> presented = static () => false;
        var retired = 0;
        var observed = toggle;
        bool Eligible() => Volatile.Read(ref retired) == 0 && presented() && !disposed && IsActive && IsNativePresented;
        void RetireIfUnavailable(object? source, EventArgs args)
        {
            if (!IsActive || !settingsTabs.IsSettingVisible(CallVoiceEnablementId))
            { Interlocked.Exchange(ref retired, 1); }
        }
        nativeLifetime.ActivationChanged += RetireIfUnavailable;
        settingsTabs.ResultsChanged += RetireIfUnavailable;
        try
        {
            nativeLifetime.Refresh();
            presented = nativeLifetime.Capture();
            if (!settingsTabs.IsSettingVisible(CallVoiceEnablementId) || !button.IsEffectivelyVisible)
            { throw new InvalidOperationException("The original call voice enablement setting is not visible."); }
            button.SetCurrentValue(IsEnabledProperty, false);
            await HostRequestRunner.RunAsync(RequestOrigin.LocalUi, async () =>
            {
                if (toggle) { await model.ControlCallVoiceActivationVoiceEnablementAsync(true, Eligible); }
                else
                {
                    observed = await model.InspectCallVoiceActivationVoiceEnablementAsync(Eligible)
                        == MainViewModel.CallVoiceEnablementInspectionOutcome.Current;
                }
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            model.LogSettingsFeedbackFailure(exception);
            if (Eligible())
            {
                model.ReportHostInteractionFailure(
                    toggle ? "The setting change could not be confirmed." : "The setting could not be read.",
                    toggle
                        ? "The change to Allow voice to turn it on could not be confirmed. Inspect the saved setting and its audit before a fresh recovery review. No repeat or undo is confirmed."
                        : "The saved choice for Allow voice to turn it on could not be read. The cause is not known. Open this setting again to check it; checking does not change it.",
                    [new(ResponseActionKind.OpenSettings, "Review Allow voice to turn it on", CallVoiceEnablementId)]);
            }
        }
        finally
        {
            nativeLifetime.ActivationChanged -= RetireIfUnavailable;
            settingsTabs.ResultsChanged -= RetireIfUnavailable;
            button.SetCurrentValue(IsEnabledProperty, model.CanInspectCallVoiceActivationVoiceEnablement);
            if (observed && Eligible()) { button.IsChecked = model.IsCallVoiceActivationVoiceEnablementOn; }
        }
    }
}
