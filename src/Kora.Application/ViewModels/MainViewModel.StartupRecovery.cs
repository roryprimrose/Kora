using Kora.Core;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    public bool IsStartupRecoveryHeld { get; private set; }
    public string? StartupRecoveryMessage => IsStartupRecoveryHeld
        ? "Kora opened Settings after an interrupted run. Listening, requests, tools and setup are paused because earlier work outside Kora could not be checked. Local appearance settings remain available. No earlier work was replayed or marked complete. There is no verified way to resume it from this window."
        : null;

    public void HoldStartupRecovery()
    {
        if (voiceStartupApplied || isInitializing)
        {
            throw new InvalidOperationException("Startup recovery must be selected before desktop initialization.");
        }
        IsStartupRecoveryHeld = true;
        OnPropertyChanged(nameof(IsStartupRecoveryHeld));
        OnPropertyChanged(nameof(StartupRecoveryMessage));
        OnPropertyChanged(nameof(TrayInputStatus));
        OnPropertyChanged(nameof(CanInspectCallVoiceActivationVoiceEnablement));
        OnPropertyChanged(nameof(CallVoiceActivationVoiceEnablementStatus));
    }

    private void InitializeRecoverySettings()
    {
        LoadAppearancePreferences();
        SynchronizeSpeechConfiguration();
        if (speechTextConfiguration is not null) { SynchronizeSpeechTextConfiguration(); }
        State = AssistantState.Information;
        ResponseTitle = "Settings are available; earlier work is unverified.";
        ResponseBody = StartupRecoveryMessage!;
        voiceStartupApplied = true;
    }
}
