using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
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
    private bool wakeWordStartupFailed;
    private bool wakeWordChanging;
    private bool wakeWordStartupStarted;
    private long wakeWordFeedbackRevision;
    private long wakeWordOperationRevision;
    private DiagnosticIssueContext? wakeWordDiagnosticIssue;
    private SettingsFeedbackActions? wakeWordFailureFeedback;
    private enum WakeWordSetupStage { InspectingData, PreparingData, VerifyingData, SelectingProfile, ReviewingProfile }

    public AsyncCommand TurnWakeWordOnCommand { get; private set; } = null!;
    public AsyncCommand TurnWakeWordOffCommand { get; private set; } = null!;
    public AsyncCommand RemoveWakeWordDataCommand { get; private set; } = null!;
    public AsyncCommand ViewWakeWordDiagnosticsCommand { get; private set; } = null!;
    public bool CanViewWakeWordDiagnostics => wakeWordDiagnosticIssue?.IsCurrent == true
        && DiagnosticsRequested is not null && CanUseSettingsFeedback;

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
        && voiceRecognition is Kora.Application.Voice.HandsFreeVoiceRecognitionService
        && string.Equals(AssistantName, SpeechInputProfileCatalogue.WakeName, StringComparison.OrdinalIgnoreCase);
    public bool IsWakeWordOn =>
        speechInputConfiguration?.Get().Desired?.ProfileId is SpeechInputProfileCatalogue.NativeWakeProfileId;
    public bool CanChangeWakeWord => (IsWakeWordOn || IsWakeWordAvailable && !wakeWordChanging) && CanChangeSpeechInputNative
        && speechComponentNativeLifetime();
    public bool CanRemoveWakeWordData => WakeWordData is not null && !IsWakeWordOn && !wakeWordChanging
        && CanChangeSpeechInputNative && speechComponentNativeLifetime();
    public bool HasWakeWordFailure => wakeWordFailed;

    public string WakeWordDescription => WakeWordData is { } data
        ? $"Say \"{SpeechInputProfileCatalogue.WakeName}\" to start a voice command instead of pressing a key. "
            + $"Turning this on checks its speech data and may download about {Math.Max(1, data.DownloadBytes / 1_000_000)} MB if files are missing or damaged. "
            + $"{AssistantName} only listens after you turn on Allow listening on this device and its current voice checks pass. Permission alone does not start automatic listening. Your speech stays on this PC."
        : "Automatic name listening is not offered by this Kora installation. Use push-to-talk instead; it does not require wake speech data.";

    private string WakeWordRecovery => !string.Equals(AssistantName, SpeechInputProfileCatalogue.WakeName, StringComparison.OrdinalIgnoreCase)
        ? $"Automatic name listening currently supports only {SpeechInputProfileCatalogue.WakeName}. Change Assistant name to {SpeechInputProfileCatalogue.WakeName} to use it, or keep using push-to-talk. Your name has not been changed."
        : wakeWordStartupFailed ? WakeWordStartupFailure
        : WakeWordData is null
            ? "This Kora installation does not offer the required automatic-listening setup. Use push-to-talk; automatic listening cannot be enabled here."
            : "Kora cannot confirm that its wake speech data is ready. Turn Listen for \"Kora\" off and on to check its data, or open Readiness. Push-to-talk remains available.";

    public string WakeWordStatus => wakeWordMessage
        ?? (!IsWakeWordAvailable ? WakeWordRecovery
            : !IsWakeWordOn ? "Off. Use push-to-talk, or turn this on to listen for \"Kora\"."
            : wakeWordStartupFailed ? WakeWordStartupFailure
            : !HasVoiceConsent ? "The microphone is off. Turn on Allow listening on this device above to permit automatic listening."
            : ActiveHandsFreeVoiceStatus ?? AutomaticListeningStatus
                ?? (speechInputConfiguration!.Get().Effective is null
                    ? WakeWordRecovery
                    : "Automatic listening is paused. Turn Listen for \"Kora\" off and on to resume; push-to-talk remains available."));

    public Presentation.SettingsFeedbackActions? WakeWordStatusFeedback
    {
        get
        {
            var revision = Interlocked.Read(ref wakeWordFeedbackRevision);
            if (wakeWordFailed && wakeWordDiagnosticIssue is { IsCurrent: true } issue && DiagnosticsRequested is not null)
            {
                if (wakeWordFailureFeedback?.IsCurrent == true) { return wakeWordFailureFeedback; }
                var operation = wakeWordOperationRevision;
                wakeWordFailureFeedback = new([ResponseAction.Diagnostics(issue, offerRecovery: true)],
                    () => !disposed && wakeWordFailed && issue.IsCurrent
                        && ReferenceEquals(issue, wakeWordDiagnosticIssue) && DiagnosticsRequested is not null
                        && operation == wakeWordOperationRevision);
                return wakeWordFailureFeedback;
            }
            if (!wakeWordStartupFailed) { return null; }
            return new([new(ResponseActionKind.OpenSettings, "Open automatic listening settings", "settings.speech-audio.input.automatic-listening")],
                () => !disposed && wakeWordStartupFailed && revision == Interlocked.Read(ref wakeWordFeedbackRevision));
        }
    }

    private void InitializeWakeWord()
    {
        TurnWakeWordOnCommand = CreateSettingCommand(TurnWakeWordOnAsync);
        TurnWakeWordOffCommand = CreateSettingCommand(TurnWakeWordOffAsync);
        RemoveWakeWordDataCommand = CreateSettingCommand(RemoveWakeWordDataAsync);
        ViewWakeWordDiagnosticsCommand = CreateSettingCommand(ViewWakeWordDiagnosticsAsync);
    }

    private async Task TurnWakeWordOnAsync()
    {
        if (!CanChangeWakeWord || !IsWakeWordAvailable || wakeWordChanging) { return; }
        var data = WakeWordData!;
        var origin = OriginalOrigin();
        var callRevision = CallPolicyRevision;
        var name = assistantNameConfiguration.Get();
        var eligible = CaptureConfigurationControlEligibility(origin);
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var consent = HasVoiceConsent;
        var consentCurrency = Interlocked.Read(ref consentRevision);
        var owner = auditImpactOwnerRevision();
        var ownerBinding = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var microphone = SelectedMicrophone;
        var microphoneRevision = MicrophoneTopologyRevision;
        var nativeLifetime = speechInputNativeLifetime;
        var setupLifetime = speechComponentNativeLifetime;
        var service = speechInputConfiguration!;
        var originalInput = service.Get();
        var operation = BeginWakeWordChange("Checking speech data...");
        var source = CaptureSettingsFeedbackSource();
        var setupScope = DiagnosticIssueContext.Scope.Capture();
        DiagnosticIssueContext.Scope? choiceScope = null;
        var stage = WakeWordSetupStage.InspectingData;
        var start = false;
        bool Current() => !disposed && operation == wakeWordOperationRevision && eligible()
            && assistantNameConfiguration.Get() == name
            && Interlocked.Read(ref voiceRecoveryRevision) == recovery
            && HasVoiceConsent == consent && Interlocked.Read(ref consentRevision) == consentCurrency
            && auditImpactOwnerRevision() == owner
            && Interlocked.Read(ref voiceOwnershipBindingRevision) == ownerBinding
            && SelectedMicrophone == microphone && MicrophoneTopologyRevision == microphoneRevision
            && ReferenceEquals(nativeLifetime, speechInputNativeLifetime) && nativeLifetime()
            && ReferenceEquals(setupLifetime, speechComponentNativeLifetime) && setupLifetime();
        try
        {
            var readiness = await InspectSpeechComponentAsync(data.Identity, CancellationToken.None);
            if (!Current()) { throw new InvalidOperationException("The original automatic-listening request was retired."); }
            if (!readiness.CanOffer) { throw new InvalidOperationException("The speech-data inspection did not confirm an available setup."); }
            // CanOffer requires storage, and wake works only after its data is verified in this running Kora (D13), so data already on disk is verified again.
            var present = readiness.Storage!.Verified;
            stage = present ? WakeWordSetupStage.VerifyingData : WakeWordSetupStage.PreparingData;
            var plan = await ReviewSpeechComponentAsync(data.Identity,
                present ? SpeechComponentOperation.Verify : SpeechComponentOperation.Prepare, CancellationToken.None);
            if (!Current()) { throw new InvalidOperationException("The original automatic-listening request was retired."); }
            if (!present)
            {
                wakeWordMessage = "Preparing speech data...";
                OnPropertyChanged(nameof(WakeWordStatus));
            }
            await ApplySpeechComponentAsync(plan, consent: true, new Progress<string>(), CancellationToken.None);
            if (!Current() || service.Get().Revision != originalInput.Revision)
            { throw new InvalidOperationException("The automatic-listening setup request changed."); }
            stage = WakeWordSetupStage.SelectingProfile;
            var selected = await SelectWakeWordProfileForOriginalOnAsync(service, originalInput.Revision,
                origin, callRevision, Current, Review, request =>
                {
                    if (ReferenceEquals(request, HostActivity.Current?.Request))
                    { choiceScope = DiagnosticIssueContext.Scope.Capture(); }
                });
            if (!selected || !IsWakeWordOn) { throw new InvalidOperationException("The automatic-listening choice was not confirmed."); }
            EndWakeWordChange(operation, null, failed: false);
            // A successful selection commits exactly the next revision, so an unchanged revision is still this wake-on choice.
            start = Current() && service.Get().Revision == checked(originalInput.Revision + 1) && HasVoiceConsent;

            async Task<bool> Review(SpeechInputProfileReview review, CancellationToken token)
            {
                stage = WakeWordSetupStage.ReviewingProfile;
                // Confirmation notifies desktop subscribers, so run it in the same UI dispatch as the review.
                var confirmed = await ReviewSpeechInputAsync(review, Current,
                    () => CompleteSpeechInputReview(Current(), SecurityAuditInitiator.LocalUser), inlineEdit: true, token);
                if (confirmed) { stage = WakeWordSetupStage.SelectingProfile; }
                return confirmed;
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or HttpRequestException or TimeoutException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, stage switch
            {
                WakeWordSetupStage.InspectingData => "Inspecting wake speech data",
                WakeWordSetupStage.PreparingData => "Preparing wake speech data",
                WakeWordSetupStage.VerifyingData => "Verifying wake speech data",
                WakeWordSetupStage.ReviewingProfile => "Reviewing the automatic listening choice",
                _ => "Confirming automatic listening",
            });
            if (operation != wakeWordOperationRevision) { return; }
            if (setupScope is not null)
            {
                wakeWordDiagnosticIssue = new(setupScope, choiceScope, stage is WakeWordSetupStage.SelectingProfile or WakeWordSetupStage.ReviewingProfile,
                    () => !disposed && source() && CanRevealPrivatePresentation
                        && operation == wakeWordOperationRevision && wakeWordFailed);
            }
            var message = stage switch
            {
                WakeWordSetupStage.InspectingData => $"{AssistantName} couldn't check the speech data. Automatic listening is not ready. Keep typing.",
                WakeWordSetupStage.PreparingData => $"{AssistantName} couldn't finish preparing the speech data. Automatic listening is not ready. Keep typing.",
                WakeWordSetupStage.VerifyingData => $"{AssistantName} couldn't confirm the speech data is ready. Keep typing.",
                WakeWordSetupStage.ReviewingProfile => $"Speech data passed its checks, but {AssistantName} couldn't finish reviewing your choice. "
                    + "The change wasn't saved. Keep Settings open and select Listen for \"Kora\" again.",
                _ => $"Speech data passed its checks, but {AssistantName} couldn't confirm automatic listening. "
                    + "Check Settings > Readiness before changing it again. You can still type.",
            };
            EndWakeWordChange(operation, message + (setupScope is null || DiagnosticsRequested is null
                ? " Related diagnostic records aren't available in this app view."
                : string.Empty), failed: true);
        }
        // StartListeningAsync reports its own start failures, so it runs only after the setup is confirmed.
        if (start) { await StartListeningAsync(origin, callRevision, explicitListeningRecovery: true); }
    }

    private async Task<bool> SelectWakeWordProfileForOriginalOnAsync(
        SpeechInputConfigurationService service, long expectedRevision,
        RequestOrigin origin, long callRevision, Func<bool> eligible,
        Func<SpeechInputProfileReview, CancellationToken, Task<bool>> review, Action<HostRequest> requestObserved)
    {
        if (speechInputActive || !eligible()) { return false; }
        speechInputActive = true;
        OnPropertyChanged(nameof(CanChangeSpeechInputNative));
        try
        {
            var selected = await service.SelectAsync(SpeechInputProfileCatalogue.NativeWakeSelection,
                expectedRevision, callRevision, origin, SecurityAuditInitiator.LocalUser, communicationPolicy,
                eligible, CancellationToken.None, review, requestObserved);
            if (selected)
            {
                SelectedSpeechInputProfile = SpeechInputProfileCatalogue.NativeWakeProfile;
                SelectedSpeechInputResource = SpeechInputResource.Cpu;
                SelectedSpeechInputResidency = SpeechInputResidency.CaptureLifetime;
            }
            return selected;
        }
        finally
        {
            speechInputActive = false;
            OnPropertyChanged(nameof(SpeechInputStatus));
            OnPropertyChanged(nameof(CanChangeSpeechInputNative));
            NotifyWakeWord();
        }
    }

    /// <summary>
    /// With Listen for "Kora" on, Kora verifies the prepared data once when it starts, as D13 requires after a restart.
    /// Verification only reads: it never downloads, removes or selects anything, and never opens the microphone.
    /// </summary>
    public Task WakeWordStartupCheck { get; private set; } = Task.CompletedTask;

    public void StartWakeWordStartupCheck()
    {
        if (wakeWordStartupStarted) { return; }
        wakeWordStartupStarted = true;
        WakeWordStartupCheck = VerifyWakeWordAtStartupAsync();
    }

    internal string WakeWordStartupFailure => $"{AssistantName} couldn't check the wake word's speech data when it started, "
        + "so saying \"Kora\" won't start listening. Turn Listen for \"Kora\" off and on to check again, "
        + "or see Settings > Readiness.";

    private async Task VerifyWakeWordAtStartupAsync()
    {
        if (!IsWakeWordOn || speechComponentSetup is not { } setup) { return; }
        var input = speechInputConfiguration!.Get();
        var name = assistantNameConfiguration.Get();
        bool Current() => !disposed && speechInputConfiguration.Get().Desired == input.Desired
            && speechInputConfiguration.Get().Revision == input.Revision
            && assistantNameConfiguration.Get() == name;
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
            HostActivityLayer.Application, HostOperation.Startup);
        var operation = BeginWakeWordChange("Checking speech data...");
        try
        {
            var data = WakeWordData ?? throw new InvalidOperationException("Automatic-listening setup is not offered by this installation.");
            var plan = await setup.ReviewAsync(data.Identity, SpeechComponentOperation.Verify, Current,
                CancellationToken.None);
            await setup.ApplyAsync(plan, consent: true, new Progress<string>(), CancellationToken.None,
                SecurityAuditInitiator.System);
            activity.Complete(HostOperationOutcome.Completed);
            EndWakeWordChange(operation, null, failed: false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Checking the wake word speech data at startup");
            activity.Complete(HostOperationOutcome.Failed);
            EndWakeWordChange(operation, null, failed: Current(), startupFailure: Current());
        }
    }

    private async Task TurnWakeWordOffAsync()
    {
        if (!CanChangeWakeWord) { return; }
        var operation = BeginWakeWordChange("Turning off...");
        try
        {
            if (IsVoiceEnabled || voiceRecognition.IsListening) { await DisableListeningAsync(); }
            if (!voiceRecognition.IsCaptureQuiescent || voiceRecognition.IsListening)
            { throw new InvalidOperationException("The automatic-listening owner has not confirmed capture release."); }
            await SelectWakeWordOffProfileAsync();
            automaticListeningRecovery = null;
            EndWakeWordChange(operation, IsWakeWordOn ? "Automatic listening was stopped, but the saved choice could not be confirmed as off. Review Readiness before changing it again." : null,
                failed: IsWakeWordOn);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Turning off automatic listening");
            EndWakeWordChange(operation,
                "The automatic-listening stop or saved choice could not be confirmed. Do not assume the microphone has closed. Review listening permission and Readiness before changing it again.",
                failed: true);
        }
    }

    private async Task RemoveWakeWordDataAsync()
    {
        if (!CanRemoveWakeWordData) { return; }
        var data = WakeWordData!;
        var operation = BeginWakeWordChange("Removing speech data...");
        try
        {
            var plan = await ReviewSpeechComponentAsync(data.Identity, SpeechComponentOperation.Remove, CancellationToken.None);
            await ApplySpeechComponentAsync(plan, consent: true, new Progress<string>(), CancellationToken.None);
            EndWakeWordChange(operation, "Downloaded speech data removed.", failed: false);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
            or InvalidOperationException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Removing wake word speech data");
            EndWakeWordChange(operation, "Speech data removal couldn't be confirmed. Check wake-word status in Settings > Speech & audio before changing it again.",
                failed: true);
        }
    }

    private async Task SelectWakeWordOffProfileAsync()
    {
        SelectedSpeechInputProfile = SpeechInputProfileCatalogue.Profiles[0];
        SelectedSpeechInputResource = SpeechInputResource.WindowsManaged;
        SelectedSpeechInputResidency = SpeechInputResidency.CaptureLifetime;
        await ApplySpeechInputAsync();
    }

    private long BeginWakeWordChange(string progress)
    {
        var operation = ++wakeWordOperationRevision;
        wakeWordChanging = true;
        wakeWordFailed = false;
        wakeWordStartupFailed = false;
        wakeWordDiagnosticIssue = null;
        wakeWordFailureFeedback = null;
        wakeWordMessage = progress;
        NotifyWakeWord();
        return operation;
    }

    private void EndWakeWordChange(long operation, string? message, bool failed, bool startupFailure = false)
    {
        if (operation != wakeWordOperationRevision) { return; }
        wakeWordChanging = false;
        wakeWordFailed = failed;
        wakeWordStartupFailed = startupFailure;
        wakeWordMessage = message;
        NotifyWakeWord();
    }

    private void NotifyWakeWord()
    {
        Interlocked.Increment(ref wakeWordFeedbackRevision);
        OnPropertyChanged(nameof(WakeWordDescription));
        OnPropertyChanged(nameof(IsWakeWordAvailable));
        OnPropertyChanged(nameof(IsWakeWordOn));
        OnPropertyChanged(nameof(CanChangeWakeWord));
        OnPropertyChanged(nameof(CanRemoveWakeWordData));
        OnPropertyChanged(nameof(HasWakeWordFailure));
        OnPropertyChanged(nameof(WakeWordStatus));
        OnPropertyChanged(nameof(WakeWordStatusFeedback));
        OnPropertyChanged(nameof(CanViewWakeWordDiagnostics));
        NotifyVoiceEnablementChanged();
    }
}
