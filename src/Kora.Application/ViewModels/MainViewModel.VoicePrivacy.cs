using Kora.Application.Diagnostics;
using Kora.Application.Communication;
using Kora.Core;
using Kora.Core.Diagnostics;
using Kora.Core.Platform;
using Kora.Core.Communication;
using Kora.Core.Voice;
using Kora.Core.Hosting;
using Kora.Application.Voice;
using Kora.Application.Hosting;
using Kora.Core.Auditing;
using Kora.Core.Commands;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private CancellationTokenSource? captureOpenCancellation;
    private int pushToTalkHeld;
    private CallPolicyObservation? pushToTalkCall;
    private long acceptedTranscriptGeneration = -1;
    private Task privacyClosureTask = Task.CompletedTask;
    private long observedTopologyRevision = -1;
    private bool disposed;
    private readonly ListeningStopAction listeningStop;
    private int listeningStopRequests;
    private readonly BoundedMicrophoneCatalog microphoneCatalog;
    private readonly Lock microphoneRefreshGate = new();
    private CancellationTokenSource? microphoneRefreshCancellation;
    private long catalogPrivacyRevision;
    private bool microphoneCatalogCurrent = true;
    private bool microphoneRefreshDeferred;
    private bool isRefreshingMicrophones;
    private Task microphoneRefreshTask = Task.CompletedTask;
#pragma warning disable VSTHRD003 // Exposes the owned metadata refresh for asynchronous observation without starting another discovery.
    internal Task MicrophoneRefreshTask => microphoneRefreshTask;
#pragma warning restore VSTHRD003

    public bool IsRefreshingMicrophones => isRefreshingMicrophones;
    public bool IsMicrophoneCatalogCurrent => microphoneCatalogCurrent;
    public bool IsSystemMicrophoneAvailable => systemDefaultMicrophone is not null;
    public bool CanUseTrayMicrophoneRecovery => IsCallMutationHostEligible;

    public string TrayInputStatus => applicationExitStatus ?? (!IsCallMutationHostEligible
        ? "Microphone input is unavailable. Use the unlocked window that owns this app instance; private access must be confirmed first."
        : !microphoneCatalogCurrent
            ? "Microphone input is unavailable. Use Refresh from the microphone setting's menu in Settings > Speech & audio."
        : !HasVoiceConsent
            ? "The microphone is off. Allow listening using the microphone consent control in Settings > Speech & audio."
        : MicrophoneAccessStatus.State != MicrophoneAccessState.Allowed
            ? "The microphone is off because Windows access is denied or unconfirmed. Check Windows microphone privacy, then refresh microphones."
        : EffectiveMicrophone is null
            ? "The microphone is off because the selected microphone is unavailable. Choose an available microphone in Settings > Speech & audio."
        : ActiveHandsFreeVoiceStatus is { } handsFreeStatus
            ? handsFreeStatus
        : AutomaticListeningStatus is { } automaticStatus
            ? automaticStatus
        : IsListening && voiceRecognition.IsListening
            ? "Push-to-talk capture active"
        : IsVoiceEnabled
            ? "Push-to-talk ready - microphone closed - wake word off"
            : "The microphone is off. Select Enable listening when you want to restore listening readiness.");
    private long trayInputFeedbackRevision;
    public Presentation.SettingsFeedbackActions? TrayInputStatusFeedback
    {
        get
        {
            if (applicationExitStatus is not null || !IsCallMutationHostEligible || !microphoneCatalogCurrent || HasVoiceConsent)
            { return null; }
            var revision = Interlocked.Read(ref trayInputFeedbackRevision);
            var call = CallPolicyRevision;
            var privacy = privacyObservation.Current.TopologyRevision;
            return new([new(ResponseActionKind.OpenSettings, "Open listening permission", "settings.speech-audio.input.listening-permission")],
                () => !disposed && revision == Interlocked.Read(ref trayInputFeedbackRevision)
                    && call == CallPolicyRevision && privacy == privacyObservation.Current.TopologyRevision
                    && applicationExitStatus is null && IsCallMutationHostEligible && microphoneCatalogCurrent && !HasVoiceConsent);
        }
    }
    private readonly Lock voiceReadinessGate = new();
    private long automaticUnlockRecoveryRevision = -1;

    // A message that only describes a locked Windows session; it is removed once Windows reports the session unlocked.
    private (string Title, string Body)? lockOnlyNotice;

    private void RetireLockOnlyNotice()
    {
        if (lockOnlyNotice is not { } notice) { return; }
        lockOnlyNotice = null;
        // A newer message replaced the notice, so it stays.
        if (!notice.Equals((ResponseTitle, ResponseBody))) { return; }
        State = AssistantState.Information;
        ResponseTitle = string.Empty;
        ResponseBody = string.Empty;
    }
    private Task voiceUnlockRecoveryTask = Task.CompletedTask;
    private Func<bool> voiceOwnershipEligible = static () => false;

    private long voiceOwnershipBindingRevision;
    public void BindVoiceOwnershipGate(Func<bool> gate)
    {
        voiceOwnershipEligible = gate;
        Interlocked.Increment(ref voiceOwnershipBindingRevision);
        BindHandsFreeVoiceRuntime();
        if (voiceRecognition is HandsFreeVoiceRecognitionService handsFree) { handsFree.Revalidate(); }
    }

    public bool IsPrivacyPresentationHeld => Volatile.Read(ref privacyPresentationHeld) != 0;

    // A Windows lock, disconnect or unknown session keeps presented content; only new input waits for an unlocked session.
    private bool IsLocalPresentationEligible => !auditEvidenceUnavailable && !lifecycleAdmissionClosed && !IsPrivacyPresentationHeld;

    private bool IsHostInputEligible => IsLocalPresentationEligible
        && sessionController.IsCurrentSessionUnlocked()
        && privacyObservation.Current.SessionState == WindowsSessionState.Unlocked;

    public bool CanRevealPrivatePresentation => !disposed && IsLocalPresentationEligible && callOwnershipEligible();

    // Presented windows stay across a lock, but Kora doesn't pop a window open until the session is unlocked.
    public bool CanShowPrivatePresentation => CanRevealPrivatePresentation && sessionController.IsCurrentSessionUnlocked();

    internal string ActivityHistoryAccessFailure()
    {
        if (disposed || lifecycleAdmissionClosed)
        { return $"{AssistantName} is closing. Open Activity history from the workbench the next time you start the app."; }
        if (auditEvidenceUnavailable)
        { return $"{AssistantName} couldn't confirm a required audit record. Activity history must stay closed until audit recording is available."; }
        var session = privacyObservation.Current.SessionState;
        if (session == WindowsSessionState.Locked)
        { return "Windows reports this session is locked. Unlock it, then open Activity history from the workbench."; }
        if (session == WindowsSessionState.Disconnected)
        { return "Windows reports this session is disconnected. Reconnect to it, then open Activity history from the workbench."; }
        if (session != WindowsSessionState.Unlocked || !sessionController.IsCurrentSessionUnlocked())
        { return $"{AssistantName} can't confirm that this Windows session is active and unlocked. Return to the active desktop, then open Activity history from the workbench."; }
        if (IsPrivacyPresentationHeld)
        { return $"Private windows are hidden. Choose Show {AssistantName} from the tray, then open Activity history from the workbench."; }
        return $"{AssistantName} couldn't confirm access to private records. Open Activity history from the workbench in the app that owns this session.";
    }

    public void ReportPrivateWindowUnavailable(string window, bool ownsInstance) =>
        ShowFailure($"{window} can't open right now.", !ownsInstance
            ? $"{AssistantName} hasn't confirmed ownership of this app instance. Use the instance that owns the session; private windows stay closed until ownership is confirmed."
            : !sessionController.IsCurrentSessionUnlocked() || privacyObservation.Current.SessionState == WindowsSessionState.Locked
                ? $"Windows reports that this PC is locked, so {AssistantName} keeps private windows closed until it is unlocked. "
                    + "Return to an unlocked Windows session before opening private content."
            : communicationPolicy.Current.EffectiveState == CallState.Active
                ? $"You're in a call, so {AssistantName} keeps private windows closed until the call ends."
            : IsProtectedCall
                ? $"{AssistantName} can't confirm whether a call is active, so private windows stay closed. Review call detection in Settings > Calls."
                : $"{AssistantName} can't confirm that private content can be shown safely. Keep private windows closed until Windows privacy and ownership are confirmed.");

    private void OnWindowsPrivacyChanged(object? sender, WindowsPrivacyChangedEventArgs eventArgs)
    {
        if (disposed) { return; }
        speechComparison?.Clear();
        communicationActivity?.Refresh();
        auditImpactPreview?.Retire("Private/lock/desktop revision changed; preview retired.");
        diagnosticImpactPreview?.Retire("Private/lock/desktop revision changed; preview retired.");
        sessionRetentionPlanner?.Retire("Private/lock/desktop revision changed; preview retired.");
        RetireQuestionVoiceReply();
        var snapshot = eventArgs.Current;
        RetireComposerDictation();
        var voicePrivacyChanged = (eventArgs.Reason & (WindowsPrivacyChangeReason.Power
            | WindowsPrivacyChangeReason.MicrophonePermission | WindowsPrivacyChangeReason.InputTopology
            | WindowsPrivacyChangeReason.DefaultMicrophone)) != WindowsPrivacyChangeReason.Unknown
            || (eventArgs.Reason & WindowsPrivacyChangeReason.DeviceTopology) != WindowsPrivacyChangeReason.Unknown
                && (eventArgs.Reason & WindowsPrivacyChangeReason.OutputTopology) == WindowsPrivacyChangeReason.Unknown;
        if (snapshot.SessionState != WindowsSessionState.Unlocked)
        {
            var restoreOnUnlock = snapshot.SessionState == WindowsSessionState.Locked
                && eventArgs.Reason != WindowsPrivacyChangeReason.Unknown && !voicePrivacyChanged
                && snapshot.MicrophoneAccess == MicrophoneAccessState.Allowed
                && (IsVoiceEnabled || Interlocked.Read(ref automaticUnlockRecoveryRevision) >= 0);
            // Whoever can unlock this Windows session owns its windows, so a lock stops only voice input and speech.
            CloseForObservedPrivacyEvent("Windows session is " + snapshot.SessionState,
                hidePresentation: false, sessionState: snapshot.SessionState, restoreOnUnlock: restoreOnUnlock);
        }
        else if (snapshot.MicrophoneAccess != MicrophoneAccessState.Allowed
            || SelectedMicrophone is { } microphone && IsVoiceEnabled && !snapshot.CanCaptureFrom(microphone))
        {
            CloseForObservedPrivacyEvent("Microphone permission or selected endpoint is unavailable", hidePresentation: false);
        }
        if (SelectedOutputDevice?.IsSystemDefault == true && snapshot.DefaultSpeakerId is null)
        {
            InvalidateUnavailableOutput();
        }
        settingsUndo.Clear();
        if (Interlocked.Exchange(ref observedTopologyRevision, snapshot.TopologyRevision) != snapshot.TopologyRevision)
        {
            uiDispatcher.Post(() =>
            {
                if (disposed)
                {
                    return;
                }
                TopologyRefresh = RefreshTopologyAsync(snapshot, eventArgs.Previous, eventArgs.Reason, voicePrivacyChanged);
            });
        }
        if (snapshot.SessionState == WindowsSessionState.Unlocked)
        {
            var revision = Interlocked.Read(ref automaticUnlockRecoveryRevision);
            var closure = privacyClosureTask;
            var beginRecovery = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Policy);
            uiDispatcher.Post(() =>
            {
                if (!disposed) { RetireLockOnlyNotice(); }
                if (!disposed && listeningPauseSessionState is not null)
                {
                    SetListeningPauseReason(listeningPauseReason, snapshot.SessionState);
                }
                if (!disposed && revision >= 0 && eventArgs.Previous.SessionState == WindowsSessionState.Locked)
                {
                    voiceUnlockRecoveryTask = RestoreVoiceAfterUnlockAsync(revision, closure, beginRecovery);
                }
            });
        }
    }

    public Task TopologyRefresh { get; private set; } = Task.CompletedTask;

    private async Task RefreshTopologyAsync(WindowsPrivacySnapshot snapshot, WindowsPrivacySnapshot previous,
        WindowsPrivacyChangeReason reason, bool voicePrivacyChanged)
    {
        var begin = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Recovery);
        using var activity = begin();
        if (snapshot.SessionState == WindowsSessionState.Locked && !voicePrivacyChanged
                    && (reason & WindowsPrivacyChangeReason.OutputTopology) != WindowsPrivacyChangeReason.Unknown
                    && Interlocked.Read(ref automaticUnlockRecoveryRevision) >= 0
                    && microphoneCatalogCurrent && catalogPrivacyRevision == previous.TopologyRevision
                    && privacyObservation.Current == snapshot
                    && snapshot.MicrophoneAccess == previous.MicrophoneAccess
                    && string.Equals(snapshot.DefaultMicrophoneId, previous.DefaultMicrophoneId, StringComparison.Ordinal)
                    && snapshot.ActiveMicrophoneIds.SequenceEqual(previous.ActiveMicrophoneIds, StringComparer.Ordinal))
        {
            // Output-only revisions retain validated input metadata, not input admission or capture.
            catalogPrivacyRevision = snapshot.TopologyRevision;
        }
        else { await RefreshInputMetadataAsync(CancellationToken.None, automatic: true); }
        if (!disposed && !lifecycleAdmissionClosed) { await RefreshOutputEndpointsAsync(); }
        activity.Complete(HostOperationOutcome.Completed);
    }

    private void InvalidateUnavailableOutput()
    {
        if (textToSpeech.IsSpeaking)
        {
            textToSpeech.InvalidateOutput();
            privacyClosureTask = StopOutputAfterTopologyChangeAsync();
        }
    }

    private async Task StopOutputAfterTopologyChangeAsync()
    {
        try
        {
            await textToSpeech.StopAsync();
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        {
            ApplicationLog.Error(logger, exception, "Stopping output after a Windows route change");
            uiDispatcher.Post(() => ShowFailure("Audio output route changed.", "The cause is unknown. No safe recovery is currently available from this message."));
        }
    }

    public Task<bool> OutputRefresh { get; private set; } = Task.FromResult(true);
    private Task outputDiscoveryPersistence = Task.CompletedTask;

    private Task<bool> RefreshOutputEndpointsAsync(bool preserveResponse = false, CancellationToken token = default)
    {
        if (!OutputRefresh.IsCompleted) { return OutputRefresh.WaitAsync(token); }
        return OutputRefresh = DiscoverOutputEndpointsAsync(preserveResponse, token);
    }

    private async Task<bool> DiscoverOutputEndpointsAsync(bool preserveResponse, CancellationToken token)
    {
        var topology = privacyObservation.Current.TopologyRevision;
        var previousOutput = selectedOutputDevice;
        try
        {
            var work = Task.Run(async () =>
            {
                var observed = await outputCatalog.RefreshAsync(token).ConfigureAwait(false);
                if (!disposed && !lifecycleAdmissionClosed && privacyObservation.Current.TopologyRevision == topology)
                {
                    outputConfiguration?.Observe(observed);
                }
                return observed;
            }, token);
            outputDiscoveryPersistence = work;
            var snapshot = await work;
            if (disposed || lifecycleAdmissionClosed || privacyObservation.Current.TopologyRevision != topology
                || !string.Equals(selectedOutputDevice?.Id, previousOutput?.Id, StringComparison.Ordinal)) { return false; }
            var devices = snapshot.Devices;
            systemDefaultOutputDevice = snapshot.Default;
            suppressAudioDevicePreferenceSave = true;
            try
            {
                OutputDevices.Clear();
                OutputDevices.Add(SystemAudioDevices.Output);
                foreach (var device in devices)
                {
                    OutputDevices.Add(device);
                }
                if (previousOutput is not null)
                {
                    SetOutputDeviceSnapshot(OutputDevices.FirstOrDefault(device =>
                        string.Equals(device.Id, previousOutput.Id, StringComparison.Ordinal)) ?? previousOutput);
                }
            }
            finally
            {
                suppressAudioDevicePreferenceSave = false;
            }
            UpdateOutputDeviceAvailability(selectedDeviceUnavailable: SelectedOutputDevice is null
                || !OutputDevices.Contains(SelectedOutputDevice));
            PreviewVoiceCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(IsSpeechOutputAvailable));
            NotifyOutputPolicyChanged();
            if (EffectiveOutputDevice is not { IsMuted: false })
            {
                InvalidateUnavailableOutput();
            }
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (disposed || lifecycleAdmissionClosed) { return false; }
            InvalidateUnavailableOutput();
            try { LogSpokenResponseFailure(exception, "Refreshing Windows output endpoint availability", preserveResponse); }
            finally
            {
                if (preserveResponse)
                {
                    PreserveSpokenResponseFailure("Audio output discovery is unavailable. Full visual output is retained; explicitly refresh output devices before a fresh read request.");
                }
                else { ShowFailure("Audio output is unavailable.", "The cause is unknown. No safe recovery is currently available from this message."); }
            }
            return false;
        }
        finally
        {
            if (!disposed)
            {
                OnPropertyChanged(nameof(IsSpeechOutputAvailable));
                NotifyOutputPolicyChanged();
            }
        }
    }

    public void Dispose()
    {
        RetireCommandSettingReview();
        microphoneCommandReview = null;
        lock (auditPersistenceGate)
        {
            if (disposed) { return; }
            disposed = true;
        }
        dependencyCheckCancellation.Cancel();
        automationConversation?.Retire();
        RetireSessionRoutingVoice();
        RetireDetailsOffer();
        UnbindPresenceActivity();
        PrivacyClosureRequested -= OnDetailsOfferPrivacyClosure;
        if (speechComparison is not null)
        {
            speechComparison.Changed -= OnSpeechComparisonChanged;
            PropertyChanged -= RevalidateSpeechComparison;
            appearanceConfiguration.Changed -= OnSpeechComparisonSettingsChanged;
            speechConfiguration.Changed -= OnSpeechComparisonSettingsChanged;
            audioPlaybackSettings.Changed -= OnSpeechComparisonAudioSettingsChanged;
            if (responseModeConfiguration is not null)
            { responseModeConfiguration.Changed -= OnSpeechComparisonSettingsChanged; }
            speechComparison.Clear();
        }
        completionNotices?.Retire();
        PropertyChanged -= CompletionNoticeHostChanged;
        if (sessionCommands is not null) { sessionCommands.NoticeRecorded -= OnFreshSessionNotice; }
        settingsUndo.Changed -= OnSettingsUndoChanged;
        settingsUndo.Dispose();
        if (auditImpactPreview is not null)
        {
            auditImpactPreview.Changed -= OnAuditImpactPreviewChanged;
            auditImpactPreview.Dispose();
        }
        if (diagnosticImpactPreview is not null)
        {
            diagnosticImpactPreview.Changed -= OnDiagnosticImpactPreviewChanged;
            diagnosticImpactPreview.Dispose();
        }
        PropertyChanged -= OnDiagnosticImpactHostPropertyChanged;
        if (sessionRetentionPlanner is not null)
        {
            sessionRetentionPlanner.Changed -= OnSessionRetentionPlannerChanged;
            sessionRetentionPlanner.Dispose();
        }
        RetireWebResultDetails();
        RetireSessionCommandReviews();
        PrivacyClosureRequested -= OnSessionRequestPrivacyClosure;
        RetireCurrentResponseSpeech();
        RetireSpeechCaption();
        lifecycleAdmissionClosed = true;
        handoffSubmittedWork?.Dispose();
        handoffSubmittedWork = null;
        if (speechPreparation is not null)
        {
            speechPreparation.Changed -= OnSpeechPreparationChanged;
            speechPreparation.Request(null);
        }
        questionVoiceReplies?.CloseAdmission();
        CancelLogonStartupReview();
        CancelQuietHoursReview();
        CancelDetailPresentationReview();
        CancelMarkdownDisplayReview();
        PropertyChanged -= OnMarkdownDisplayHostChanged;
        if (markdownDisplay is not null) { markdownDisplay.Changed -= OnMarkdownDisplayChanged; }
        NotifyDetailPresentationAvailability();
        PropertyChanged -= OnDetailPresentationHostChanged;
        if (composerDictation is not null) { composerDictation.Changed -= OnDetailPresentationDecisionChanged; }
        if (questionVoiceReplies is not null) { questionVoiceReplies.Changed -= OnDetailPresentationDecisionChanged; }
        if (detailPresentation is not null) { detailPresentation.Changed -= OnDetailPresentationChanged; }
        CancelStartupPresentationReview();
        if (conversationalReplies is not null) { conversationalReplies.Changed -= OnConversationalReplyPreferenceChanged; }
        RetireQuestionVoiceReply();
        PropertyChanged -= OnQuestionVoiceReadinessChanged;
        PropertyChanged -= ComposerVoiceReadinessChanged;
        composerDictation?.CloseAdmission();
        if (dictationQuestions is not null) { dictationQuestions.ReplyTargetChanging -= OnComposerQuestionChanging; }
        // Refresh cancellation can release an awaiting caller before Dispose returns.
        HoldVoiceInput("Microphone closed · host disposed");
        RetireMicrophoneRefresh();
        clipboardPreview.Changed -= OnClipboardPreviewChanged;
        if (clipboardExplanation is not null)
        {
            clipboardExplanation.Changed -= OnClipboardPreviewChanged;
            clipboardExplanation.Dispose();
        }
        clipboardPreview.Dispose();
        DisposeFilePreview();
        privacyObservation.Changed -= OnWindowsPrivacyChanged;
        voiceRecognition.TranscriptRecognized -= OnTranscriptRecognized;
        voiceRecognition.RecognitionFailed -= OnRecognitionFailed;
        voiceRecognition.CaptureStateChanged -= OnCaptureStateChanged;
        voiceRecognition.RecognitionCompleted -= OnRecognitionCompleted;
        communicationPolicy.Changed -= OnCommunicationPolicyChanged;
        communicationPolicy.Dispose();
        if (communicationActivity is not null)
        {
            communicationActivity.Changed -= OnCommunicationActivityChanged;
            communicationActivity.BindHost(static () => false);
        }
        textToSpeech.InvalidateOutput();
        appearanceConfiguration.Changed -= OnAppearanceChanged;
        speechConfiguration.Changed -= OnSpeechConfigurationChanged;
        if (outputConfiguration is not null) { outputConfiguration.Changed -= OnOutputConfigurationChanged; }
        audioPlaybackSettings.OutputInvalidated -= OnAudioPlaybackOutputInvalidated;
        audioPlaybackSettings.Changed -= OnAudioPlaybackSettingsChanged;
        audioPlaybackSettings.Dispose();
        if (diagnosticRetentionConfiguration is not null) { diagnosticRetentionConfiguration.Changed -= OnDiagnosticRetentionChanged; }
        if (sessionRetentionConfiguration is not null) { sessionRetentionConfiguration.Changed -= OnSessionRetentionConfigurationChanged; }
        if (auditRetentionConfiguration is not null) { auditRetentionConfiguration.Changed -= OnAuditRetentionChanged; }
        if (responseModeConfiguration is not null) { responseModeConfiguration.Changed -= OnResponseModeConfigurationChanged; }
        if (conversationExecution is not null) { conversationExecution.Changed -= OnConversationExecutionChanged; }
        if (providerModeConfiguration is not null) { providerModeConfiguration.Changed -= OnProviderModeConfigurationChanged; }
        if (providerProfileConfiguration is not null)
        {
            providerProfileConfiguration.Changed -= OnProviderProfileConfigurationChanged;
            providerProfileConfiguration.SuggestionChanged -= OnProviderSuggestionChanged;
        }
        if (pinnedModels is not null) { pinnedModels.Changed -= OnPinnedModelsChanged; }
        if (inCallFeedbackConfiguration is not null) { inCallFeedbackConfiguration.Changed -= OnInCallFeedbackChanged; }
        if (speechTextConfiguration is not null) { speechTextConfiguration.Changed -= OnSpeechTextConfigurationChanged; }
        if (foregroundPtt is not null) { foregroundPtt.Changed -= OnForegroundPttChanged; }
        assistantNameConfiguration.Changed -= OnAssistantNameConfigurationChanged;
        artifactCatalogue.Changed -= OnArtifactCatalogueChanged;
        artifactCatalogue.ReloadFailed -= OnArtifactCatalogueReloadFailed;
        if (mcpServerConfiguration is not null)
        {
            mcpServerConfiguration.Changed -= OnMcpServerConfigurationChanged;
        }
    }

    public event EventHandler? PrivacyClosureRequested;

    public event EventHandler? VoiceRecoveryRequested;

    private void OnCaptureStateChanged(object? sender, VoiceCaptureStateChangedEventArgs eventArgs)
    {
        uiDispatcher.Post(() => OnPropertyChanged(nameof(IsPushToTalkVisible)));
        if (sessionRoutingVoiceReply is not null) { return; }
        if (eventArgs.IsListening)
        {
            return;
        }
        uiDispatcher.Post(() =>
        {
            if (eventArgs.Generation != Interlocked.Read(ref acceptedTranscriptGeneration)
                || eventArgs.Generation != voiceRecognition.CaptureGeneration || voiceRecognition.IsListening)
            {
                return;
            }
            Interlocked.Exchange(ref pushToTalkHeld, 0);
            IsListening = false;
            NotifyVoiceEnablementChanged();
        });
    }

    private void OnRecognitionCompleted(object? sender, VoiceRecognitionCompletedEventArgs eventArgs)
    {
        if (sessionRoutingVoiceReply is not null) { return; }
        uiDispatcher.Post(() =>
        {
            if (eventArgs.Generation != Interlocked.Read(ref acceptedTranscriptGeneration)
                || voiceRecognition.IsListening || !IsHostInputEligible)
            {
                return;
            }
            switch (eventArgs.Reason)
            {
                case VoiceRecognitionCompletionReason.EmptySpeechTimeout:
                case VoiceRecognitionCompletionReason.NoSpeechRecognized:
                    RetireNamedSkillCapture();
                    Interlocked.CompareExchange(ref acceptedTranscriptGeneration, -1, eventArgs.Generation);
                    Interlocked.Exchange(ref pushToTalkHeld, 0);
                    IsListening = false;
                    ShowInformation("No command was heard.", "The microphone is closed. Use a new push-to-talk activation to try again.");
                    break;
                case VoiceRecognitionCompletionReason.MaximumDuration:
                    IsListening = false;
                    ShowInformation("Command capture reached its duration limit.",
                        "The microphone is closed; any final result still belongs only to this activation.");
                    break;
            }
        });
    }

#pragma warning disable VSTHRD003 // Exposes the owned privacy closure; observers await asynchronously while leaving the dispatcher available.
    internal Task PrivacyClosureTask => privacyClosureTask;
#pragma warning restore VSTHRD003

#pragma warning disable VSTHRD003 // Exposes the event-started recovery for asynchronous observation, not renewed voice admission.
    internal Task VoiceUnlockRecoveryTask => voiceUnlockRecoveryTask;
#pragma warning restore VSTHRD003

    internal void CloseForObservedPrivacyEvent(string reason, bool hidePresentation,
        WindowsSessionState? sessionState = null, bool restoreOnUnlock = false)
    {
        automationConversation?.Retire();
        var presentationRevision = hidePresentation ? BeginPrivatePresentationRetirement() : -1;
        RetireCurrentResponseSpeech();
        speechPreparation?.Request(null);
        RetireWebResultDetails();
        speechCaption.Retire();
        uiDispatcher.Post(RetireSpeechCaption);
        if (hidePresentation)
        {
            ClearClipboardPreview();
            ClearFilePreview();
        }
        HoldVoiceInput("Microphone closed · " + reason + "; use Enable listening", sessionState, restoreOnUnlock);
        textToSpeech.InvalidateOutput();
        settingsUndo.Clear();
        privacyClosureTask = CompletePrivacyClosureAsync(reason, hidePresentation, presentationRevision,
            sessionClosure: sessionState is not null);
    }

    private async Task CompletePrivacyClosureAsync(string reason, bool hidePresentation, long presentationRevision,
        bool sessionClosure)
    {
        try
        {
            var presentation = uiDispatcher.InvokeAsync(async () =>
            {
                var actionRetirement = Task.CompletedTask;
                var grantRetirement = Task.CompletedTask;
                IsListening = false;
                IsSpeaking = false;
                activeSpokenText = null;
                OnPropertyChanged(nameof(IsPrivacyPresentationHeld));
                if (hidePresentation)
                {
                    ReportTranscriptFeedback("Voice input is paused. Return to an unlocked Windows session and review listening recovery before starting another command.",
                        actions: [new(ResponseActionKind.OpenSettings, "Open microphone settings", "settings.speech-audio.input.device")]);
                    ResponseTitle = "Windows privacy recovery";
                    ResponseBody = "Return to an unlocked interactive session. Normal unlock can restore previously enabled "
                        + "readiness after fresh checks; other privacy failures require Enable listening.";
                    lockOnlyNotice = (ResponseTitle, ResponseBody);
                    PrivacyClosureRequested?.Invoke(this, EventArgs.Empty);
                }
                else if (!sessionClosure)
                {
                    ShowInformation("Voice recovery is required.", reason + ". Refresh microphones and explicitly enable listening.");
                }
                NotifyVoiceEnablementChanged();
                await Task.WhenAll(actionRetirement, grantRetirement);
            });
            // Capture release never waits for speech synthesis or the UI dispatcher.
            var captureClosure = StopOwnedVoiceCaptureAsync();
            var outputClosure = textToSpeech.StopAsync();
            await Task.WhenAll(captureClosure, outputClosure, presentation);
            if (completionNotices is not null) { await completionNotices.RetireAndJoinAsync(); }
            await JoinCustomizationClarification();
            await JoinSessionRoutingVoice();
            await ClosePromptPreparation();
            if (bundledActionShutdown is not null) { await bundledActionShutdown(); }
            if (hidePresentation) { CompletePrivatePresentationRetirement(presentationRevision); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Interlocked.Exchange(ref automaticUnlockRecoveryRevision, -1);
            ApplicationLog.Error(logger, exception, "Closing capture and output after a Windows privacy event");
            uiDispatcher.Post(() => ShowFailure("Audio privacy closure needs attention.", "The cause is unknown. No safe recovery is currently available from this message."));
        }
    }

    public void RequestVoiceRecovery()
    {
        if (!sessionController.IsCurrentSessionUnlocked() || lifecycleAdmissionClosed)
        {
            ApplicationLog.Information(logger, "Denied voice recovery display outside an eligible Windows session");
            return;
        }
        ShowSettings();
        VoiceRecoveryRequested?.Invoke(this, EventArgs.Empty);
    }

    private void NotifyVoiceEnablementChanged()
    {
        Interlocked.Increment(ref trayInputFeedbackRevision);
        RefreshSubmittedWorkActivity();
        OnPropertyChanged(nameof(TrayInputStatus));
        OnPropertyChanged(nameof(TrayInputStatusFeedback));
        OnPropertyChanged(nameof(IsVoiceEnabled));
        OnPropertyChanged(nameof(IsPushToTalkVisible));
        OnPropertyChanged(nameof(CanPushToTalk));
        OnPropertyChanged(nameof(ListeningButtonText));
        OnPropertyChanged(nameof(ListeningStatus));
        OnPropertyChanged(nameof(CanChangeAudioOutputDevice));
        OnPropertyChanged(nameof(CanChangePlaybackVolume));
        OnPropertyChanged(nameof(CanChangePlaybackVolumeNative));
        OnPropertyChanged(nameof(IsMicrophoneUnavailable));
        OnPropertyChanged(nameof(WakeWordStatus));
        OnPropertyChanged(nameof(WakeWordDescription));
        OnPropertyChanged(nameof(IsWakeWordAvailable));
        OnPropertyChanged(nameof(CanChangeWakeWord));
        ToggleListeningCommand.NotifyCanExecuteChanged();
        BeginPushToTalkCommand.NotifyCanExecuteChanged();
    }

    private void HoldVoiceInput(string reason, WindowsSessionState? sessionState = null, bool restoreOnUnlock = false)
    {
        automaticListeningStarting = false;
        automaticListeningRecovery = null;
        Interlocked.Exchange(ref explicitVoiceActivationRevision, -1);
        completionNotices?.Retire();
        if (disposed) { RetireHandsFreeVoiceBinding(); }
        RetireSessionCommandReviews();
        long revision;
        lock (voiceReadinessGate)
        {
            revision = Interlocked.Increment(ref voiceRecoveryRevision);
            Interlocked.Increment(ref microphoneTopologyRevision);
            Interlocked.Exchange(ref automaticUnlockRecoveryRevision, restoreOnUnlock ? revision : -1);
            Interlocked.Exchange(ref voiceEnabled, 0);
            Interlocked.Exchange(ref acceptedTranscriptGeneration, -1);
            Interlocked.Exchange(ref pushToTalkHeld, 0);
        }
        InvalidateOwnedVoiceCapture();
        captureOpenCancellation?.Cancel();
        RetireSessionRoutingVoice();
        RetireQuestionVoiceReply();
        RetireComposerDictation();
        uiDispatcher.Post(() =>
        {
            if (revision != Interlocked.Read(ref voiceRecoveryRevision))
            {
                return;
            }
            IsListening = false;
            SetListeningPauseReason(reason, sessionState);
            NotifyVoiceEnablementChanged();
            OnPropertyChanged(nameof(MicrophoneTopologyRevision));
        });
    }

    private bool RefreshVoiceReadiness(bool pushToTalk = false)
    {
        var privacy = privacyObservation.Refresh();
        MicrophoneAccessStatus = microphoneAccessService.GetStatus();
        return IsVoiceReadinessEligible(privacy, pushToTalk) && sessionController.IsCurrentSessionUnlocked();
    }

    private bool IsPushToTalkActivationAvailable
    {
        get
        {
            var call = CallObservation;
            return isAssistantNameAvailable && (call.AllowActivation
                || call.AllowsPushToTalkCallException && IsCallMutationHostEligible && voiceOwnershipEligible());
        }
    }

    private bool IsCurrentPushToTalkCall(CallPolicyObservation? capture) =>
        capture is null || capture.Revision == CallPolicyRevision && IsPushToTalkActivationAvailable;

    private bool IsVoiceReadinessEligible(WindowsPrivacySnapshot privacy, bool pushToTalk = false) =>
        HasVoiceConsent && EffectiveMicrophone is not null
            && MicrophoneAccessStatus.State == MicrophoneAccessState.Allowed
            && (pushToTalk ? IsPushToTalkActivationAvailable : IsVoiceActivationAvailable)
            && !disposed && !lifecycleAdmissionClosed
            && SelectedMicrophone is { } microphone && privacy.CanCaptureFrom(microphone);

    private bool TryEnableVoiceReadiness(long revision, bool requireUnlockRecovery = false,
        bool explicitListeningRecovery = false)
    {
        lock (voiceReadinessGate)
        {
            if (requireUnlockRecovery && !voiceOwnershipEligible())
            {
                return false;
            }
            if (revision != Interlocked.Read(ref voiceRecoveryRevision) || disposed || lifecycleAdmissionClosed
                || !IsVoiceReadinessEligible(privacyObservation.Current)
                || listeningStop.IsHeld && (!explicitListeningRecovery || OriginalOrigin() != RequestOrigin.LocalUi
                    || Volatile.Read(ref listeningStopRequests) != 0)
                || requireUnlockRecovery && revision != Interlocked.Read(ref automaticUnlockRecoveryRevision))
            {
                return false;
            }
            if (listeningStop.IsHeld && !listeningStop.TryRecover()) { return false; }
            Interlocked.Exchange(ref automaticUnlockRecoveryRevision, -1);
            Interlocked.Exchange(ref voiceEnabled, 1);
            return true;
        }
    }

    private async Task RestoreVoiceAfterUnlockAsync(long revision, Task closure, Func<HostActivity> beginRecovery)
    {
        using var activity = beginRecovery();
        var startupRevision = ObserveVoiceStartupRevision();
        try
        {
#pragma warning disable VSTHRD003 // Await the owned native privacy transition asynchronously after returning to the dispatcher.
            await closure;
#pragma warning restore VSTHRD003
            if (revision != Interlocked.Read(ref automaticUnlockRecoveryRevision)
                || startupRevision != ObserveVoiceStartupRevision() || disposed || lifecycleAdmissionClosed)
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            if (!RefreshVoiceReadiness() || !voiceOwnershipEligible() || !voiceRecognition.IsCaptureQuiescent || IsBusy)
            {
                HoldVoiceInput("Microphone closed · unlock readiness checks failed; use Enable listening");
                ApplicationLog.Information(logger, "Automatic voice recovery after Windows unlock was blocked by readiness checks");
                activity.Complete(HostOperationOutcome.Failed);
                return;
            }
            if (!TryEnableVoiceReadiness(revision, requireUnlockRecovery: true))
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            SetListeningPauseReason(null);
            OnPropertyChanged(nameof(IsPrivacyPresentationHeld));
            NotifyVoiceEnablementChanged();
            ApplicationLog.Information(logger, "Previously enabled voice readiness was restored after Windows unlock");
            var started = await StartHandsFreeVoiceAsync();
            if (disposed || startupRevision != ObserveVoiceStartupRevision())
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            if (IsWakeWordOn && !started.Started)
            {
                var recovery = started.Recovery;
                SetListeningPauseReason(recovery);
                automaticListeningRecovery = recovery;
                NotifyVoiceEnablementChanged();
                ShowInformation("Automatic listening is unavailable.", recovery,
                    actions: [new(ResponseActionKind.OpenSettings, "Review automatic listening", "settings.speech-audio.input.automatic-listening")]);
                activity.Complete(HostOperationOutcome.Failed);
            }
            else { activity.Complete(HostOperationOutcome.Completed); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (disposed || startupRevision != ObserveVoiceStartupRevision())
            {
                activity.Complete(HostOperationOutcome.Cancelled);
                return;
            }
            HoldVoiceInput("Microphone closed · unlock recovery failed; use Enable listening");
            ApplicationLog.Error(logger, exception, "Restoring voice readiness after Windows unlock");
            ShowFailure("Voice recovery needs attention.", "The cause is unknown. No safe recovery is currently available from this message.");
            activity.Complete(HostOperationOutcome.Failed);
        }
    }

    private Task consentPersistence = Task.CompletedTask;
    private long consentRevision;

    public async Task SetVoiceConsentAsync(bool consent)
    {
        if (disposed) { return; }
        if (consent && OriginalOrigin() == RequestOrigin.ActivatedVoice && !HasVoiceConsent)
        {
            ApplicationLog.Information(logger, "Denied original voice consent grant without existing microphone consent");
            ShowFailure("Voice consent requires a click.", "Voice cannot grant first or withdrawn consent. Use the native microphone consent control.");
            return;
        }
        if (!AdmitVoiceOptionMutation("configuration.voice-consent",
            eligible: consent ? null : () => IsPrivatePresentationRecoveryEligible)) { return; }
        var origin = OriginalOrigin();
        var callRevision = CallPolicyRevision;
        var revision = Interlocked.Increment(ref consentRevision);
        var privacy = privacyObservation.Current.TopologyRevision;
        var owner = auditImpactOwnerRevision();

        // Withdrawal closes capture even if persisting the preference subsequently fails.
        if (!consent)
        {
            voiceConsent = false;
            OnPropertyChanged(nameof(HasVoiceConsent));
            OnPropertyChanged(nameof(NeedsVoiceConsent));
            OnPropertyChanged(nameof(IsMicrophoneUnavailable));
            HoldVoiceInput("Microphone closed · ongoing voice consent withdrawn");
        }
        var captureClosure = consent ? Task.CompletedTask : StopListeningAsync();

        try
        {
            var previous = consentPersistence.IsCompleted ? Task.CompletedTask : consentPersistence;
            var persist = Task.Run(async () =>
            {
#pragma warning disable VSTHRD003 // Serialise owned consent writes; the predecessor is a thread-pool operation, not dispatcher work.
                // The predecessor's caller owns its failure; serialization must still persist a later explicit withdrawal.
                await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
#pragma warning restore VSTHRD003
                if (revision != Interlocked.Read(ref consentRevision))
                {
                    throw new OperationCanceledException("The voice-consent choice was superseded.");
                }
                if (consent && (!IsHostInputEligible || origin == RequestOrigin.ActivatedVoice && !HasVoiceConsent
                    || privacyObservation.Current.TopologyRevision != privacy
                    || auditImpactOwnerRevision() != owner || CallPolicyRevision != callRevision))
                {
                    throw new InvalidOperationException("Voice-consent admission changed before persistence. Initiate a fresh choice.");
                }
                voiceConsentPreferences.Save(consent);
            });
            consentPersistence = persist;
            await Task.WhenAll(persist, captureClosure);
            if (disposed || revision != Interlocked.Read(ref consentRevision)) { return; }
            voiceConsent = consent;
            OnPropertyChanged(nameof(HasVoiceConsent));
            OnPropertyChanged(nameof(NeedsVoiceConsent));
            OnPropertyChanged(nameof(IsMicrophoneUnavailable));
            NotifyVoiceEnablementChanged();
            if (consent)
            {
                await StartListeningAsync(origin, callRevision);
            }
            else
            {
                ShowInformation("Voice consent declined or withdrawn.",
                    "The microphone remains closed across restart. Native and typed controls remain available.");
            }
        }
        catch (OperationCanceledException)
        {
            if (disposed) { return; }
            ApplicationLog.Information(logger, "Voice-consent persistence was retired before commit");
            if (revision != Interlocked.Read(ref consentRevision)) { return; }
            HoldVoiceInput("Microphone closed · voice-consent choice retired");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            if (disposed) { return; }
            ApplicationLog.Error(logger, exception, "Saving ongoing voice consent");
            if (revision != Interlocked.Read(ref consentRevision)) { return; }
            ShowFailure("Voice consent could not be saved.",
                "Capture remains closed. The consent save could not be confirmed. Check listening permission in Settings > Speech & audio and its audit result before restarting.",
                actions: [new(ResponseActionKind.OpenSettings, "Open listening permission", "settings.speech-audio.input.listening-permission")]);
            HoldVoiceInput("Microphone closed · consent persistence failed");
        }
    }

    public async Task BeginPushToTalkAsync()
    {
        var call = CallObservation;
        var callCapture = call.AllowActivation ? null : call with { };
        if (callCapture is not null && (!IsPushToTalkActivationAvailable
            || HostActivity.Current is not { Request: { Origin: RequestOrigin.LocalUi, InvocationId: null } }))
        {
            ApplicationLog.Information(logger, "Denied call-time push-to-talk without an eligible original native hold");
            ShowInformation("Push-to-talk is unavailable.",
                $"Press and hold the push-to-talk key or button while you speak. {AssistantName} also needs microphone permission, and can't listen while your PC is locked.",
                actions: [new(ResponseActionKind.OpenSettings, "Open microphone settings", "settings.speech-audio.input.device")]);
            return;
        }
        if (sessionRoutingVoiceRequest is not null)
        {
            ReportHostInteractionFailure("Choose where to send your last request before starting another voice request.");
            return;
        }
        var detailsTarget = CurrentDetailsOffer?.Key;
        var editorTarget = Volatile.Read(ref customizationVoiceTarget);
        var speechInput = CaptureSpeechInterruptionInput();
        if (speechInput.Playback is not null && !voiceRecognition.IsSpeechInterruptionAvailable)
        {
            ReportResponseRead("Spoken interruption is unavailable for this speech-input profile. Use the selected answer's native Cancel reading or typed stop speaking; playback was not stopped by activation.");
            return;
        }
        using var opening = new CancellationTokenSource();
        if (Volatile.Read(ref pushToTalkHeld) != 0
            || Interlocked.CompareExchange(ref captureOpenCancellation, opening, null) is not null)
        {
            return;
        }
        Interlocked.Exchange(ref pushToTalkHeld, 1);
        Interlocked.Exchange(ref acceptedTranscriptGeneration, -1);
        Volatile.Write(ref pushToTalkCall, callCapture);
        var revision = Interlocked.Read(ref voiceRecoveryRevision);
        var ownsBusyState = false;
        long generationToAccept = -1;
        try
        {
            BeginNamedSkillCapture();
            NotifyVoiceEnablementChanged();
            RetirePromptInputVoice();
#pragma warning disable VSTHRD003 // Ordinary command activation joins the retired prompt input's exact capture receipt.
            if (promptInputVoice is not null) { await promptInputVoice.Quiescence; }
#pragma warning restore VSTHRD003
            RetireComposerDictation();
#pragma warning disable VSTHRD003 // Explicit command activation joins the independently owned native dictation release first.
            if (composerDictation is not null) { await composerDictation.Quiescence; }
#pragma warning restore VSTHRD003
            RetireQuestionVoiceReply();
            await JoinCustomizationClarification();
            if (voiceRecognition is HandsFreeVoiceRecognitionService handsFree)
            {
                try { await handsFree.PauseWakeForReplyAsync(); }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    HoldVoiceInput("Microphone closed - wake capture release failed before manual activation");
                    ApplicationLog.Error(logger, exception, "Retiring wake capture before push-to-talk");
                    ShowFailure("Microphone cleanup needs attention.", "No manual capture was opened. " + "The cause is unknown. No safe recovery is currently available from this message.");
                    return;
                }
            }
            if (opening.IsCancellationRequested)
            {
                ApplicationLog.Information(logger, "Push-to-talk retired during prior input cleanup; no command capture opened");
                return;
            }
            if (Volatile.Read(ref listeningStopRequests) != 0 || !listeningStop.CanRecover
                || lifecycleAdmissionClosed || IsBusy && !IsSpeaking
                || !IsHostInputEligible || !RefreshVoiceReadiness(pushToTalk: true)
                || !IsCurrentPushToTalkCall(callCapture))
            {
                if (IsVoiceEnabled)
                {
                    HoldVoiceInput("Microphone closed · push-to-talk readiness checks failed");
                }
                ApplicationLog.Information(logger, "Denied push-to-talk without eligible one-shot capture readiness");
                ShowInformation("Push-to-talk is unavailable.",
                    "Wait for confirmed microphone release, review voice consent, microphone availability and Windows privacy, then try again.");
                return;
            }
            ownsBusyState = !IsBusy && speechInput.Playback is null;
            if (ownsBusyState)
            {
                IsBusy = true;
            }
            opening.CancelAfter(TimeSpan.FromSeconds(5));
            MicrophoneAccessStatus = microphoneAccessService.GetStatus();
            var privacy = privacyObservation.Refresh();
            if (!IsVoiceReadinessEligible(privacy, pushToTalk: true) || !IsCurrentPushToTalkCall(callCapture))
            {
                throw new InvalidOperationException("The selected microphone, permission or voice policy is unavailable.");
            }

            if (speechInput.Playback is null)
            {
                RetireResponseReadPlayback();
                RetireSpeechCaption();
                textToSpeech.InvalidateOutput();
                await textToSpeech.StopAsync(opening.Token);
                IsSpeaking = false;
                activeSpokenText = null;
            }
            await voiceRecognition.BeginPushToTalkAsync(SelectedMicrophone!, GetRecognitionPhrases(), AssistantName, opening.Token);
            if (revision != Interlocked.Read(ref voiceRecoveryRevision)
                || !IsVoiceReadinessEligible(privacyObservation.Current, pushToTalk: true)
                || !IsCurrentPushToTalkCall(callCapture)
                || Volatile.Read(ref pushToTalkHeld) == 0 || !sessionController.IsCurrentSessionUnlocked())
            {
                InvalidateOwnedVoiceCapture();
                await TryStopFailedCaptureAsync("Closing an ineligible push-to-talk activation");
                return;
            }

            CaptureCustomizationVoice(editorTarget);
            Volatile.Write(ref capturedSpeechInterruption, speechInput with { Generation = voiceRecognition.Generation });
            CaptureDetailsReply(detailsTarget);
            Interlocked.Exchange(ref acceptedTranscriptGeneration, voiceRecognition.Generation);
            AcknowledgeNamedSkillCapture(voiceRecognition.Generation);
            IsListening = voiceRecognition.IsListening;
            BeginPushToTalkCommand.NotifyCanExecuteChanged();
            if (speechInput.Playback is not null)
            {
                Transcript = "Capturing an explicit speech command for the original session. Release a hold to finish; a short Response/global tap ends on silence, another press or the capture limit. Playback is unchanged until an admitted stop.";
            }
            else if (HasWebResultDetails)
            {
                // Activated input must not replace the exact source before the user can name it.
                ReportWebResultDetailStatus("Capturing your command. Release a hold to finish; a short Response/global tap ends on silence, another press or the capture limit.");
            }
            else if (IsResponseInteractionPending)
            {
                Transcript = "Release a hold to finish; a short Response/global tap ends on silence, another press or the capture limit. The pending question or approval remains unchanged.";
            }
            else if (Volatile.Read(ref ordinaryResponse) is not null)
            {
                State = AssistantState.Listening;
                Transcript = "Release a hold to finish; a short Response/global tap ends on silence, another press or the capture limit. Only this explicitly activated command is transcribed locally. The current response remains unchanged.";
            }
            else
            {
                PresentResponse(AssistantState.Listening, "Capturing your command.",
                    "Release a hold to finish; a short Response/global tap ends on silence, another press or the capture limit. Only this explicitly activated command is transcribed locally.");
            }
            if (editorTarget is not null)
            { Transcript += "\nVoice context: " + editorTarget.Context.Kind + " / " + editorTarget.Context.Scope + " / " + editorTarget.Context.Name; }
            generationToAccept = voiceRecognition.Generation;
        }
        catch (OperationCanceledException) when (opening.IsCancellationRequested)
        {
            HoldVoiceInput("Microphone closed · capture open cancelled or timed out");
            if (await TryStopFailedCaptureAsync("Closing a cancelled push-to-talk activation"))
            {
                ShowInformation("Command capture did not start.", "Use Enable listening and try push-to-talk again.");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException
            or IOException or UnauthorizedAccessException)
        {
            HoldVoiceInput("Microphone closed · capture failed");
            ApplicationLog.Error(logger, exception, "Opening explicit push-to-talk capture");
            if (await TryStopFailedCaptureAsync("Closing a failed push-to-talk activation"))
            {
                ShowFailure(exception is ArgumentOutOfRangeException
                    ? "The selected microphone is unavailable."
                    : "Windows speech recognition is unavailable.",
                    exception is ArgumentOutOfRangeException
                        ? "The selected microphone could not be opened. Choose an available microphone in Settings before enabling listening again."
                        : "Speech recognition could not start for an unknown reason. Review the speech-input profile in Settings; typed commands remain available.",
                    actions: [exception is ArgumentOutOfRangeException
                        ? new(ResponseActionKind.OpenSettings, "Open microphone settings", "settings.speech-audio.input.device")
                        : new(ResponseActionKind.OpenSettings, "Open automatic listening settings", "settings.speech-audio.input.automatic-listening")]);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            HoldVoiceInput("Microphone closed · unexpected capture failure");
            ApplicationLog.Error(logger, exception, "Opening explicit push-to-talk capture unexpectedly");
            if (await TryStopFailedCaptureAsync("Closing an unexpectedly failed push-to-talk activation"))
            {
                ShowFailure("Voice capture failed.", "The cause is unknown. No safe recovery is currently available from this message.");
            }
        }
        finally
        {
            if (generationToAccept < 0)
            {
                RetireNamedSkillCapture();
                Interlocked.Exchange(ref pushToTalkHeld, 0);
                Interlocked.CompareExchange(ref pushToTalkCall, null, callCapture);
            }
            Interlocked.Exchange(ref captureOpenCancellation, null);
            if (ownsBusyState)
            {
                IsBusy = false;
            }
            NotifyVoiceEnablementChanged();
        }
        if (generationToAccept >= 0 && !voiceRecognition.AcceptCaptureGeneration(generationToAccept))
        {
            RetireNamedSkillCapture();
            HoldVoiceInput("Microphone closed · activation was retired before acknowledgement");
            if (await TryStopFailedCaptureAsync("Closing a retired push-to-talk activation"))
            {
                ShowInformation("Command activation is no longer current.",
                    "No buffered command was accepted. Review microphone readiness and activate push-to-talk again.");
            }
        }
    }

    private async Task<bool> TryStopFailedCaptureAsync(string operation)
    {
        try
        {
            await StopOwnedVoiceCaptureAsync();
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ApplicationLog.Error(logger, exception, operation);
            ShowFailure("Microphone cleanup needs attention.",
                "The cause is unknown." + $" Restart {AssistantName} before using voice again.");
            return false;
        }
    }

    public async Task EndPushToTalkAsync()
    {
        Interlocked.Exchange(ref pushToTalkHeld, 0);
        if (captureOpenCancellation is { } opening)
        {
            await opening.CancelAsync();
            return;
        }
        if (!IsListening)
        {
            return;
        }

        try
        {
            await voiceRecognition.EndPushToTalkAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            HoldVoiceInput("Microphone closed · command completion failed");
            ApplicationLog.Error(logger, exception, "Completing explicit push-to-talk");
            ShowFailure("Command capture failed.", "The cause is unknown. No safe recovery is currently available from this message.");
        }
        finally
        {
            IsListening = false;
            NotifyVoiceEnablementChanged();
        }
    }

    public Task<bool> SelectMicrophoneAsync(MicrophoneDevice microphone, long topologyRevision) =>
        SelectMicrophoneFromRecoveryAsync(microphone, topologyRevision, CancellationToken.None);

    public Task<bool> SelectMicrophoneFromRecoveryAsync(MicrophoneDevice microphone, long topologyRevision,
        CancellationToken cancellationToken) =>
        SelectMicrophonePreferenceAsync(microphone, topologyRevision,
            Kora.Core.Auditing.SecurityAuditInitiator.LocalUser, cancellationToken);

    private async Task<bool> TryValidateMicrophoneRecoveryAsync(long revision, MicrophoneDevice? candidate,
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await microphoneCatalog.RefreshAsync(cancellationToken);
            var privacy = snapshot.Privacy;
            return !disposed && IsCallMutationHostEligible && !IsBusy && !IsRefreshingMicrophones
                && microphoneCatalogCurrent && revision == MicrophoneTopologyRevision
                && privacy.TopologyRevision == catalogPrivacyRevision
                && privacy.TopologyRevision == privacyObservation.Current.TopologyRevision
                && snapshot.DefaultMicrophone == systemDefaultMicrophone
                && privacy.MicrophoneAccess == MicrophoneAccessState.Allowed
                && snapshot.Access.State == MicrophoneAccessState.Allowed
                && (candidate?.IsSystemDefault == true
                    || candidate is { } microphone && snapshot.Devices.Contains(microphone)
                    && privacy.CanCaptureFrom(microphone)
                    && privacyObservation.Current.CanCaptureFrom(microphone));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (disposed) { return false; }
            microphoneCatalogCurrent = false;
            HoldVoiceInput("Microphone closed · privacy observation failed");
            ApplicationLog.Error(logger, exception, "Validating native microphone recovery");
            ShowFailure("Microphone recovery needs attention.", "Refresh devices after checking Windows privacy.");
            return false;
        }
    }

    public Task EnableListeningFromTrayAsync(long revision) =>
        EnableListeningFromRecoveryAsync(revision, SelectedMicrophone, CancellationToken.None);

    public async Task EnableListeningFromRecoveryAsync(long revision, MicrophoneDevice? displayedMicrophone,
        CancellationToken cancellationToken)
    {
        if (disposed) { return; }
        var origin = OriginalOrigin();
        var callRevision = CallPolicyRevision;
        var microphone = displayedMicrophone;
        var valid = await TryValidateMicrophoneRecoveryAsync(revision, microphone, cancellationToken);
        if (disposed) { return; }
        if (!valid || cancellationToken.IsCancellationRequested || microphone != SelectedMicrophone
            || communicationPolicy.CheckMutation(origin, callRevision, () => IsCallMutationHostEligible) is not null)
        {
            ShowFailure("Listening cannot be enabled.", "The menu or privacy state changed. Refresh devices and review voice consent in Settings.");
            return;
        }
        if (!IsVoiceEnabled)
        {
            await ToggleListeningAsync();
        }
    }

    public Task DisableListeningFromTrayAsync() => disposed ? Task.CompletedTask
        : Kora.Application.Hosting.HostRequestRunner.RunAsync(OriginalOrigin(), () => DisableListeningAsync());

    private bool IsListeningStopCommand(string text) =>
        commandRouter.Match(text, AssistantName).Command?.Action == BuiltInAction.DisableListening;

    private async Task DisableListeningAsync(SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser)
    {
        Interlocked.Increment(ref listeningStopRequests);
        try { await CompleteListeningStopAsync(initiator); }
        finally
        {
            Interlocked.Decrement(ref listeningStopRequests);
            if (!disposed && !lifecycleAdmissionClosed) { NotifyVoiceEnablementChanged(); }
        }
    }

    private async Task CompleteListeningStopAsync(SecurityAuditInitiator initiator)
    {
        if (disposed) { return; }
        RetireSessionRoutingVoice();
        using var activity = HostActivity.BeginOperation(HostActivityLayer.Application, HostOperation.Policy, OriginalOrigin(initiator));
        // Release must not wait for audit storage or be cancelled by an unrelated request.
        var release = listeningStop.DisableAsync(() =>
            HoldVoiceInput("Microphone closed · listening was disabled manually"));
        PresentListeningStop("Listening stop accepted.", "Voice input is disabled. Native capture release is pending.");
        SecurityAuditEvent? audit = null;
        var auditFailed = false;
        try
        {
            audit = await StartAuditAsync(SecurityAuditCategory.ConfigurationWrite,
                "configuration.listening-disabled", initiator, DeviceLocalPreferencesTarget);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            auditFailed = true;
            ApplicationLog.Error(logger, exception, "Recording listening stop request");
        }
        var outcome = await release;
        await JoinSessionRoutingVoice();
        if (audit is not null)
        {
            try
            {
                await CompleteAuditAsync(audit,
                    outcome == ListeningStopOutcome.ReleaseUnconfirmed ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Succeeded,
                    outcome == ListeningStopOutcome.ReleaseUnconfirmed ? "capture-release-unconfirmed" : null);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                auditFailed = true;
                ApplicationLog.Error(logger, exception, "Recording listening stop outcome");
            }
        }
        activity.Complete(outcome == ListeningStopOutcome.ReleaseUnconfirmed || auditFailed
            ? HostOperationOutcome.Failed : HostOperationOutcome.Completed);
        if (disposed || lifecycleAdmissionClosed) { return; }
        NotifyVoiceEnablementChanged();
        var released = outcome != ListeningStopOutcome.ReleaseUnconfirmed;
        PresentListeningStop(released ? outcome == ListeningStopOutcome.AlreadyDisabled
                ? "Listening already disabled." : "Listening disabled."
                : "Listening disabled; microphone release unconfirmed.",
            (released ? "Native microphone capture release is confirmed."
                : $"Native microphone release could not be confirmed. Restart {AssistantName} if native recovery remains unavailable.")
            + " Saved voice consent is unchanged. A fresh deliberate Push to talk can capture one command after confirmed release. Native Enable listening restores readiness; capture will not reopen automatically."
            + (auditFailed ? " Required audit evidence is unavailable; this is not an audited success." : string.Empty));
    }

    private void PresentListeningStop(string title, string body)
    {
        if (disposed || lifecycleAdmissionClosed || !sessionController.IsCurrentSessionUnlocked() || IsPrivacyPresentationHeld) { return; }
        if (IsResponseInteractionPending)
        {
            Transcript = title + " " + body;
        }
        else
        {
            PresentResponse(AssistantState.Information, title, body, requestWindow: false, refreshOutput: false);
        }
        forceVisualResponse = true;
        NotifyOutputPolicyChanged();
        WindowActionRequested?.Invoke(this, WindowAction.Show);
    }

    public Task StopSpeakingFromTrayAsync() => disposed ? Task.CompletedTask : StopSpeakingAsync();

    public Task RefreshMicrophonesAsync() => RefreshInputMetadataAsync(CancellationToken.None);

    /// <summary>Repeats a device-change check that arrived while Kora could not take input, once it can.</summary>
    public void RetryDeferredMicrophoneRefresh()
    {
        if (!microphoneRefreshDeferred || disposed || !IsCallMutationHostEligible) { return; }
        microphoneRefreshDeferred = false;
        TopologyRefresh = RefreshInputMetadataAsync(CancellationToken.None, automatic: true);
    }

    private Task RefreshInputMetadataAsync(CancellationToken cancellationToken, bool automatic = false)
    {
        Task refresh;
        TaskCompletionSource start;
        lock (microphoneRefreshGate)
        {
            if (disposed) { return Task.CompletedTask; }
            if (IsRefreshingMicrophones) { return microphoneRefreshTask.WaitAsync(cancellationToken); }
            start = new TaskCompletionSource();
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var token = cancellation.Token;
            microphoneRefreshCancellation = cancellation;
            isRefreshingMicrophones = true;
            refresh = microphoneRefreshTask = RefreshMicrophonesCoreAsync(cancellation, start.Task, automatic, token);
        }
        // Publish the task before synchronous completion can admit a replacement through a UI callback.
        start.SetResult();
        return refresh;
    }

    private void RetireMicrophoneRefresh()
    {
        CancellationTokenSource? cancellation;
        lock (microphoneRefreshGate)
        {
            cancellation = microphoneRefreshCancellation;
            microphoneRefreshCancellation = null;
        }
        if (cancellation is null) { return; }
        // Detachment transfers disposal to this caller, including while cancellation callbacks are running.
        try { cancellation.Cancel(); }
        finally { cancellation.Dispose(); }
    }

    private async Task RefreshMicrophonesCoreAsync(CancellationTokenSource cancellation,
        Task start, bool automatic, CancellationToken cancellationToken)
    {
#pragma warning disable VSTHRD003 // The synchronous owner releases this task-publication barrier before returning.
        await start;
#pragma warning restore VSTHRD003
        using var activity = HostActivity.Current is not null
            ? HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Recovery)
            : HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Recovery);
        var recoveryRevision = Interlocked.Read(ref voiceRecoveryRevision);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            microphoneCatalogCurrent = false;
            Interlocked.Increment(ref microphoneTopologyRevision);
            OnPropertyChanged(nameof(IsRefreshingMicrophones));
            OnPropertyChanged(nameof(MicrophoneTopologyRevision));
            NotifyVoiceEnablementChanged();
            var previousMicrophone = selectedMicrophone;
            var snapshot = await microphoneCatalog.RefreshAsync(cancellationToken);
            if (disposed || recoveryRevision != Interlocked.Read(ref voiceRecoveryRevision))
            {
                activity.Complete(HostOperationOutcome.Failed);
                return;
            }
            var privacy = snapshot.Privacy;
            if (!IsCallMutationHostEligible || privacy.SessionState != WindowsSessionState.Unlocked)
            {
                HoldVoiceInput("Microphone closed · microphones need checking again");
                // A device change during startup or while Windows is locked is checked again once Kora can take input;
                // the microphone stays unusable until then, so no alert is needed.
                if (automatic) { microphoneRefreshDeferred = true; }
                else { ShowFailure("Couldn't check microphones.", "Microphones couldn't be checked because access or the current operation doesn't permit it. Finish the current operation and open the unlocked window that owns Settings, then use Refresh.",
                    actions: [new(ResponseActionKind.OpenSettings, "Open microphone settings", "settings.speech-audio.input.device")]); }
                activity.Complete(HostOperationOutcome.Failed);
                return;
            }
            catalogPrivacyRevision = privacy.TopologyRevision;
            systemDefaultMicrophone = snapshot.DefaultMicrophone;
            suppressAudioDevicePreferenceSave = true;
            try
            {
                Microphones.Clear();
                Microphones.Add(SystemAudioDevices.Microphone);
                foreach (var device in snapshot.Devices)
                {
                    Microphones.Add(device);
                }
                if (previousMicrophone is not null)
                {
                    SelectedMicrophone = Microphones.FirstOrDefault(device =>
                        string.Equals(device.Id, previousMicrophone.Id, StringComparison.Ordinal)) ?? previousMicrophone;
                }
            }
            finally
            {
                suppressAudioDevicePreferenceSave = false;
            }
            MicrophoneAccessStatus = snapshot.Access;
            microphoneCatalogCurrent = true;
            UpdateMicrophoneAvailability(selectedMicrophoneUnavailable: EffectiveMicrophone is null);
            if (IsVoiceEnabled && (EffectiveMicrophone is null || !privacy.CanCaptureFrom(SelectedMicrophone!)))
            {
                HoldVoiceInput("Microphone closed · endpoint or permission unavailable");
                await TryStopFailedCaptureAsync("Releasing unavailable input after metadata refresh");
            }
            OnPropertyChanged(nameof(MicrophoneTopologyRevision));
            NotifyVoiceEnablementChanged();
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            if (!disposed)
            {
                HoldVoiceInput("Microphone closed · metadata refresh was canceled");
                await TryStopFailedCaptureAsync("Releasing input after canceled metadata refresh");
            }
            activity.Complete(HostOperationOutcome.Failed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (disposed) { activity.Complete(HostOperationOutcome.Failed); return; }
            HoldVoiceInput("Microphone closed · device enumeration failed");
            ApplicationLog.Error(logger, exception, "Refreshing native microphone recovery");
            await TryStopFailedCaptureAsync("Releasing input after metadata refresh failure");
            ShowFailure("Microphone recovery needs attention.",
                "Refresh devices to retry, or review voice consent and Windows privacy in Settings. The cause is unknown. ",
                actions: [new(ResponseActionKind.OpenSettings, "Open listening permission", "settings.speech-audio.input.listening-permission")]);
            activity.Complete(HostOperationOutcome.Failed);
        }
        finally
        {
            bool ownsCancellation;
            lock (microphoneRefreshGate)
            {
                ownsCancellation = ReferenceEquals(microphoneRefreshCancellation, cancellation);
                if (ownsCancellation) { microphoneRefreshCancellation = null; }
                isRefreshingMicrophones = false;
            }
            if (ownsCancellation) { cancellation.Dispose(); }
            if (!disposed)
            {
                OnPropertyChanged(nameof(IsMicrophoneCatalogCurrent));
                OnPropertyChanged(nameof(IsRefreshingMicrophones));
                NotifyVoiceEnablementChanged();
            }
        }
    }

    public async Task<bool> TryPrepareHandoffAsync()
    {
        if (voluntaryShutdownRunning)
        {
            ApplicationLog.Information(logger, "Handoff is blocked until current work finishes and Windows is eligible");
            return false;
        }
        voluntaryShutdownRunning = true;
        ApplicationLifecycleShutdown? submitted = null;
        try
        {
            await pauseProviderCatalogue();
            if (!AreHandoffResourcesQuiescent) { return false; }
            if (ownedSkillAuthoringShutdown is not null && !await ownedSkillAuthoringShutdown()) { return false; }
            var conversationCurrent = await PrepareConversationShutdown();
            if (conversationCurrent is null) { return false; }
            submitted = await PrepareSubmittedWorkShutdown(Hosting.ApplicationLifecycleOperation.DebugHandoff, conversationCurrent);
            if (submitted is null) { return false; }
            if (customizationShutdown is not null && !await customizationShutdown()) { return false; }
            await ClosePromptPreparation();
            if (!AreHandoffResourcesQuiescent
                || !RequireConversationShutdownCurrent(() => conversationCurrent() && submitted.IsCurrent)) { return false; }

            RetireWebResultDetails();
            ClearClipboardPreview();
            ClearFilePreview();
            HoldVoiceInput("Microphone closed · host handoff");
            textToSpeech.InvalidateOutput();
            try
            {
                await StopAudioAsync();
                if (!RequireConversationShutdownCurrent(() => conversationCurrent() && submitted.IsCurrent)) { return false; }
                if (AreHandoffResourcesQuiescent && voiceRecognition.IsCaptureQuiescent && !textToSpeech.IsSpeaking)
                {
                    handoffSubmittedWork = submitted;
                    submitted = null;
                    lifecycleAdmissionClosed = true;
                    Interlocked.Exchange(ref handoffPreparationActive, 1);
                    return true;
                }
                ShowFailure("Handoff could not confirm quiescence.",
                    "The original retains ownership. Audio remains disabled; inspect readiness before trying again.");
                return false;
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException)
            {
                ApplicationLog.Error(logger, exception, "Quiescing the host for handoff");
                ShowFailure("Handoff could not release host resources.", "The cause is unknown. No safe recovery is currently available from this message.");
                return false;
            }
        }
        finally
        {
            submitted?.Dispose();
            EndVoluntaryShutdown();
        }
    }

    private bool AreHandoffResourcesQuiescent =>
        !disposed && !(lifecycleAdmissionClosed || applyingAppearance || drainingPreferences || preferenceWriteActive
            || !consentPersistence.IsCompleted || Volatile.Read(ref activeApprovalPreparations) != 0
            || !outputCatalog.IsQuiescent || !OutputRefresh.IsCompleted || !outputDiscoveryPersistence.IsCompleted
            || Volatile.Read(ref pendingAuditWrites) != 0
            || Volatile.Read(ref stoppingAudioOperations) != 0
            || !IsHandoffReviewQuiescent || !copilotSetupQuiescent()
            || speechPreparation?.IsQuiescent == false || IsBusy || IsDependencyCheckActive || IsWebPageRetrievalActive || IsWebSummaryActive
            || !clipboardPreview.IsQuiescent || clipboardExplanation?.IsQuiescent == false
            || filePreview?.IsQuiescent == false || sessionFiles?.IsQuiescent == false
            || IsLocalModelSetupActive || IsPowerShellSetupActive || IsCopilotCliSetupActive || IsSpeechProviderOperationActive
            || !sessionController.IsCurrentSessionUnlocked());

    internal void AbandonHandoffPreparation()
    {
        if (Interlocked.Exchange(ref handoffPreparationActive, 0) == 0 || hostExitRequested)
        {
            return;
        }
        handoffSubmittedWork?.Dispose();
        handoffSubmittedWork = null;
        lifecycleAdmissionClosed = false;
        resumeProviderCatalogue();
        conversationShutdownReleased?.Invoke();
        ApplicationLog.Information(logger, "Handoff preparation was abandoned; original ownership and native recovery are retained");
        NotifyVoiceEnablementChanged();
        ShowInformation("Handoff was not completed.",
            "The original keeps ownership. Input remains disabled; use Enable listening explicitly when ready.");
    }
}