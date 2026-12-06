using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private SpeechComponentDefinition? wakeWordData;
    private bool wakeWordDataResolved;
    private string? wakeWordMessage;
    private bool wakeWordFailed;
    private bool wakeWordChanging;

    public AsyncCommand TurnWakeWordOnCommand { get; private set; } = null!;
    public AsyncCommand TurnWakeWordOffCommand { get; private set; } = null!;
    public AsyncCommand RemoveWakeWordDataCommand { get; private set; } = null!;

    // The release offers exactly one speech-data package, and it is the wake word's data.
    // Resolving it probes the bundled native library, so the result is cached.
    private SpeechComponentDefinition? WakeWordData
    {
        get
        {
            if (!wakeWordDataResolved)
            {
                var offers = SpeechComponentOffers;
                wakeWordData = offers.Count == 1 ? offers[0] : null;
                wakeWordDataResolved = true;
            }
            return wakeWordData;
        }
    }

    public bool IsWakeWordAvailable => WakeWordData is not null
        && SpeechInputProfiles.Any(profile => profile.Id is SpeechInputProfileCatalogue.NativeWakeProfileId);
    public bool IsWakeWordOn =>
        speechInputConfiguration?.Get().Effective?.Selection.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId;
    public bool CanChangeWakeWord => IsWakeWordAvailable && !wakeWordChanging && CanChangeSpeechInputNative
        && speechComponentNativeLifetime();
    public bool CanRemoveWakeWordData => WakeWordData is not null && !IsWakeWordOn && !wakeWordChanging
        && CanChangeSpeechInputNative && speechComponentNativeLifetime();
    public bool HasWakeWordFailure => wakeWordFailed;

    public string WakeWordDescription => WakeWordData is { } data
        ? $"Say \"{SpeechInputProfileCatalogue.WakeName}\" to start a voice command instead of pressing a key. "
            + $"The first time, this downloads about {Math.Max(1, data.DownloadBytes / 1_000_000)} MB of speech data. "
            + "Kora only listens for its name while Listening is on, and your speech stays on this PC."
        : "Wake word isn't available on this PC.";

    public string WakeWordStatus => wakeWordMessage
        ?? (IsWakeWordAvailable
            ? IsWakeWordOn ? "On." : "Off."
            : WakeWordData is null ? "Not available."
            : !string.Equals(AssistantName, SpeechInputProfileCatalogue.WakeName, StringComparison.Ordinal)
                ? $"Only works when the assistant name is {SpeechInputProfileCatalogue.WakeName}."
                : "Not available right now.");

    private void InitializeWakeWord()
    {
        TurnWakeWordOnCommand = CreateSettingCommand(TurnWakeWordOnAsync);
        TurnWakeWordOffCommand = CreateSettingCommand(TurnWakeWordOffAsync);
        RemoveWakeWordDataCommand = CreateSettingCommand(RemoveWakeWordDataAsync);
    }

    private async Task TurnWakeWordOnAsync()
    {
        if (!CanChangeWakeWord) { return; }
        var data = WakeWordData!;
        BeginWakeWordChange("Checking speech data...");
        try
        {
            var readiness = await InspectSpeechComponentAsync(data.Identity, CancellationToken.None);
            // Wake works only after its data is verified in this running Kora (D13), so data already on disk is verified again.
            var present = readiness.Storage is { Verified: true };
            if (!present)
            { ShowWakeWordProgress($"Downloading speech data (about {Math.Max(1, data.DownloadBytes / 1_000_000)} MB)..."); }
            var plan = await ReviewSpeechComponentAsync(data.Identity,
                present ? SpeechComponentOperation.Verify : SpeechComponentOperation.Prepare, CancellationToken.None);
            await ApplySpeechComponentAsync(plan, consent: true, new Progress<string>(), CancellationToken.None);
            await SelectWakeWordProfileAsync(on: true);
            EndWakeWordChange(IsWakeWordOn ? null : "Kora couldn't turn on the wake word. Your speech input wasn't changed.",
                failed: !IsWakeWordOn);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or HttpRequestException or TimeoutException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Turning on the wake word");
            EndWakeWordChange("Kora couldn't download or check the speech data, so the wake word is still off. "
                + "Check your internet connection and try again.", failed: true);
        }
    }

    /// <summary>
    /// With Listen for "Kora" on, Kora verifies the prepared data once when it starts, as D13 requires after a restart.
    /// Verification only reads: it never downloads, removes or selects anything, and never opens the microphone.
    /// </summary>
    public Task WakeWordStartupCheck { get; private set; } = Task.CompletedTask;

    public void StartWakeWordStartupCheck() => WakeWordStartupCheck = VerifyWakeWordAtStartupAsync();

    internal const string WakeWordStartupFailure = "Kora couldn't check the wake word's speech data when it started, "
        + "so saying \"Kora\" won't start listening. Turn Listen for \"Kora\" off and on to check again, "
        + "or see Settings > Readiness.";

    private async Task VerifyWakeWordAtStartupAsync()
    {
        if (WakeWordData is not { } data || !IsWakeWordOn) { return; }
        // Wake word data comes from the setup service's offers, so the service is present here.
        var setup = speechComponentSetup!;
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Startup);
        BeginWakeWordChange("Checking speech data...");
        try
        {
            var plan = await setup.ReviewAsync(data.Identity, SpeechComponentOperation.Verify, () => !disposed,
                CancellationToken.None);
            await setup.ApplyAsync(plan, consent: true, new Progress<string>(), CancellationToken.None,
                SecurityAuditInitiator.System);
            activity.Complete(HostOperationOutcome.Completed);
            EndWakeWordChange(null, failed: false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Checking the wake word speech data at startup");
            activity.Complete(HostOperationOutcome.Failed);
            EndWakeWordChange(WakeWordStartupFailure, failed: true);
        }
    }

    private async Task TurnWakeWordOffAsync()
    {
        if (!CanChangeWakeWord) { return; }
        BeginWakeWordChange("Turning off...");
        await SelectWakeWordProfileAsync(on: false);
        EndWakeWordChange(null, failed: false);
    }

    private async Task RemoveWakeWordDataAsync()
    {
        if (!CanRemoveWakeWordData) { return; }
        var data = WakeWordData!;
        BeginWakeWordChange("Removing speech data...");
        try
        {
            var plan = await ReviewSpeechComponentAsync(data.Identity, SpeechComponentOperation.Remove, CancellationToken.None);
            await ApplySpeechComponentAsync(plan, consent: true, new Progress<string>(), CancellationToken.None);
            EndWakeWordChange("Downloaded speech data removed.", failed: false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Removing wake word speech data");
            EndWakeWordChange("Kora couldn't remove the speech data. There may be nothing to remove, or the files are in use.",
                failed: true);
        }
    }

    private async Task SelectWakeWordProfileAsync(bool on)
    {
        SelectedSpeechInputProfile = on ? SpeechInputProfileCatalogue.NativeWakeProfile : SpeechInputProfileCatalogue.Profiles[0];
        SelectedSpeechInputResource = on ? SpeechInputResource.Cpu : SpeechInputResource.WindowsManaged;
        SelectedSpeechInputResidency = SpeechInputResidency.CaptureLifetime;
        await ApplySpeechInputAsync();
    }

    private void BeginWakeWordChange(string progress)
    {
        wakeWordChanging = true;
        wakeWordFailed = false;
        wakeWordMessage = progress;
        NotifyWakeWord();
    }

    private void ShowWakeWordProgress(string progress)
    {
        wakeWordMessage = progress;
        OnPropertyChanged(nameof(WakeWordStatus));
    }

    private void EndWakeWordChange(string? message, bool failed)
    {
        wakeWordChanging = false;
        wakeWordFailed = failed;
        wakeWordMessage = message;
        NotifyWakeWord();
    }

    private void NotifyWakeWord()
    {
        OnPropertyChanged(nameof(IsWakeWordAvailable));
        OnPropertyChanged(nameof(IsWakeWordOn));
        OnPropertyChanged(nameof(CanChangeWakeWord));
        OnPropertyChanged(nameof(CanRemoveWakeWordData));
        OnPropertyChanged(nameof(HasWakeWordFailure));
        OnPropertyChanged(nameof(WakeWordStatus));
    }
}
