using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel : ISpeechCaptionPresentation
{
    private readonly SpeechTextConfigurationService? speechTextConfiguration;
    private readonly SpeechCaption speechCaption = new();
    private Guid captionResponseId = Guid.NewGuid();
    private string? speechCaptionText;
    private bool speechTextControlActive;
    private SpeechTextChoice? selectedSpeechTextChoice;
    private Func<HostActivity>? captionPresentationContext;
    private SpeechCaptionOption selectedSpeechCaptionOption;
    private SpeechTextChoice? selectedSpeechCaptionChoice;
    private bool notifiedCaptionPinned;
    private bool notifiedPreviousCaption;
    private SpeechCaptionEmphasis? notifiedCaptionEmphasis;

    public string? SpeechCaptionText => speechCaptionText;
    public SpeechCaptionEmphasis? SpeechCaptionEmphasis => speechCaption.Emphasis;
    public bool IsSpeechCaptionPinned => speechCaption.IsPinned;
    public bool IsPreviousSpeechCaption => speechCaption.IsPreviousSpeech;
    public string SpeechCaptionLabel => IsPreviousSpeechCaption ? "PREVIOUS SPEECH"
        : speechTextConfiguration?.Get().Effective == SpeechTextMode.CurrentSentence
            ? "CURRENT PLAYBACK - SENTENCE" : "CURRENT PLAYBACK - UTTERANCE";
    public string SpeechCaptionPinLabel => IsSpeechCaptionPinned ? "Unpin" : "Pin";
    public SpeechCaptionPlacement? SpeechCaptionPlacement =>
        speechTextConfiguration?.Get().EffectiveCaptionOptions?.Placement;
    public bool IsSpeechCaptionVisible => speechCaptionText is not null && CanRevealPrivatePresentation
        && IsCallMutationHostEligible && (activeCallSpeechLease is { } lease
            ? IsCallSpeechOtherwiseEligible && lease.IsPlaybackCurrent : IsSpeechResponseEnabled);
    public IReadOnlyList<SpeechTextChoice> SpeechTextChoices => speechTextConfiguration?.Choices ?? [];
    public SpeechTextChoice? SelectedSpeechTextChoice
    {
        get => selectedSpeechTextChoice;
        set => SetProperty(ref selectedSpeechTextChoice, value);
    }
    public bool CanChangeSpeechText => speechTextConfiguration is not null && IsCallMutationHostEligible
        && !speechTextControlActive && !IsResponseInteractionPending;
    public bool HasSavedCaptionEmphasis => speechTextConfiguration?.Get().EffectiveCaptionOptions?.WordEmphasis == true;
    public bool CanChooseSpeechCaptionDisplay => !disposed && CanChangeSpeechText && CanRevealPrivatePresentation;

    public void ReportSpeechCaptionDisplayUnavailable(bool reportRecovery = true)
    {
        RetireSpeechCaption();
        if (!disposed && reportRecovery)
        {
            ReportTranscriptFeedback("The caption display is unavailable. In Settings > Responses, choose a current display or Return to primary. Earlier text is not restored; required panels and caption-setting recovery are unchanged.",
                actions: [new(ResponseActionKind.OpenSettings, "Open caption display", "settings.responses.presentation.speech-text-screen")]);
        }
    }
    public string SpeechTextConfigurationStatus => speechTextConfiguration is null
        ? "Caption settings aren't available in this app instance, so captions remain off. There is no available setup action here."
        : Presentation.SettingsText.Describe(speechTextConfiguration.Get());
    public Presentation.SettingsFeedbackActions? SpeechTextConfigurationStatusFeedback => speechTextConfiguration is null
        ? new([new(ResponseActionKind.OpenSettings, "Open caption settings", "settings.responses.presentation.speech-text")],
            () => !disposed && speechTextConfiguration is null)
        : null;
    public AsyncCommand RefreshSpeechTextCommand { get; }
    public AsyncCommand SaveSpeechTextCommand { get; }
    public AsyncCommand ResetSpeechTextCommand { get; }
    public AsyncCommand ToggleSpeechCaptionPinCommand { get; }
    public AsyncCommand SaveSpeechCaptionOptionCommand { get; }
    public AsyncCommand ResetSpeechCaptionOptionCommand { get; }
    public AsyncCommand SaveCaptionPlacementCommand { get; }
    public AsyncCommand ResetCaptionPlacementCommand { get; }
    public AsyncCommand SaveCaptionDelayCommand { get; }
    public AsyncCommand ResetCaptionDelayCommand { get; }
    public AsyncCommand SaveCaptionEmphasisCommand { get; }
    public AsyncCommand ResetCaptionEmphasisCommand { get; }
    private readonly Dictionary<SpeechCaptionOption, SpeechCaptionValue?> captionRowDrafts = [];
    private bool synchronizingCaptionRows;
    public IReadOnlyList<SpeechTextChoice> CaptionPlacementChoices => CaptionRowChoices(SpeechCaptionOption.Placement);
    public IReadOnlyList<SpeechTextChoice> CaptionEmphasisChoices => CaptionRowChoices(SpeechCaptionOption.WordEmphasis);
    public SpeechTextChoice? SelectedCaptionPlacementChoice
    {
        get => CaptionRowChoice(SpeechCaptionOption.Placement);
        set => SetCaptionRowChoice(SpeechCaptionOption.Placement, value);
    }
    public SpeechTextChoice? SelectedCaptionEmphasisChoice
    {
        get => CaptionRowChoice(SpeechCaptionOption.WordEmphasis);
        set => SetCaptionRowChoice(SpeechCaptionOption.WordEmphasis, value);
    }
    public int? CaptionRowDelaySeconds
    {
        get => CaptionRowValue(SpeechCaptionOption.DismissalDelay) is SpeechCaptionValue.Delay delay
            ? delay.Seconds : null;
        set => SetCaptionRowValue(SpeechCaptionOption.DismissalDelay, value is { } seconds
            ? new SpeechCaptionValue.Delay(seconds)
            : null);
    }

    private SpeechTextChoice[] CaptionRowChoices(SpeechCaptionOption option) =>
        speechTextConfiguration?.CaptionChoices.Where(choice => choice.CaptionValue!.Option == option).ToArray() ?? [];

    private SpeechCaptionValue? CaptionRowValue(SpeechCaptionOption option)
    {
        if (!captionRowDrafts.TryGetValue(option, out var value)
            && speechTextConfiguration?.Get().EffectiveCaptionOptions is { } saved)
        {
            value = option switch
            {
                SpeechCaptionOption.Placement => new SpeechCaptionValue.Placement(saved.Placement),
                SpeechCaptionOption.DismissalDelay => new SpeechCaptionValue.Delay(saved.DismissalDelaySeconds),
                _ => new SpeechCaptionValue.WordEmphasis(saved.WordEmphasis),
            };
        }
        return value;
    }

    private SpeechTextChoice? CaptionRowChoice(SpeechCaptionOption option) =>
        CaptionRowChoices(option).FirstOrDefault(choice => choice.CaptionValue == CaptionRowValue(option));

    private void SetCaptionRowChoice(SpeechCaptionOption option, SpeechTextChoice? choice)
    {
        if (choice?.CaptionValue is { } value && value.Option != option)
        { throw new ArgumentException("The caption choice belongs to another setting.", nameof(choice)); }
        SetCaptionRowValue(option, choice?.CaptionValue);
    }

    private long captionRowDraftRevision;

    private void SetCaptionRowValue(SpeechCaptionOption option, SpeechCaptionValue? value)
    {
        if (synchronizingCaptionRows) { return; }
        captionRowDrafts[option] = value;
        captionRowDraftRevision = checked(captionRowDraftRevision + 1);
        NotifyCaptionRows();
    }

    private void NotifyCaptionRows()
    {
        synchronizingCaptionRows = true;
        try
        {
            OnPropertyChanged(nameof(CaptionPlacementChoices));
            OnPropertyChanged(nameof(CaptionEmphasisChoices));
            OnPropertyChanged(nameof(SelectedCaptionPlacementChoice));
            OnPropertyChanged(nameof(SelectedCaptionEmphasisChoice));
            OnPropertyChanged(nameof(CaptionRowDelaySeconds));
        }
        finally { synchronizingCaptionRows = false; }
    }

    private Task RunNativeCaptionRowAsync(SpeechCaptionOption option, AppearanceCommandOperation operation)
    {
        var revision = captionRowDraftRevision;
        var current = CapturePreferenceEligibility(SecurityAuditInitiator.LocalUser);
        var value = operation == AppearanceCommandOperation.Set
            ? CaptionRowValue(option) ?? throw new InvalidOperationException("Choose a valid value for this caption setting before saving.")
            : null;
        return ExecuteSpeechTextCommandAsync(new(operation, CaptionOption: option, CaptionValue: value),
            SecurityAuditInitiator.LocalUser, null, () => current() && revision == captionRowDraftRevision, CancellationToken.None);
    }

    public IReadOnlyList<SpeechCaptionOptionChoice> SpeechCaptionOptionsList { get; } =
    [
        new(SpeechCaptionOption.Placement, "Position on screen"),
        new(SpeechCaptionOption.DismissalDelay, "Seconds to keep captions after speech"),
        new(SpeechCaptionOption.WordEmphasis, "Word emphasis (requires qualified alignment)"),
    ];
    public SpeechCaptionOptionChoice SelectedSpeechCaptionOptionChoice
    {
        get => SpeechCaptionOptionsList.Single(choice => choice.Option == SelectedSpeechCaptionOption);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            SelectedSpeechCaptionOption = value.Option;
        }
    }
    public SpeechCaptionOption SelectedSpeechCaptionOption
    {
        get => selectedSpeechCaptionOption;
        set
        {
            if (SetProperty(ref selectedSpeechCaptionOption, value))
            {
                OnPropertyChanged(nameof(SelectedSpeechCaptionOptionChoice));
                OnPropertyChanged(nameof(SpeechCaptionOptionChoices));
                SelectedSpeechCaptionChoice = CurrentSpeechCaptionChoice();
                OnPropertyChanged(nameof(IsCaptionDelaySelected));
            }
        }
    }
    public IReadOnlyList<SpeechTextChoice> SpeechCaptionOptionChoices =>
        speechTextConfiguration?.CaptionChoices.Where(choice => choice.CaptionValue!.Option == SelectedSpeechCaptionOption).ToArray() ?? [];
    public SpeechTextChoice? SelectedSpeechCaptionChoice
    {
        get => selectedSpeechCaptionChoice;
        set
        {
            if (SetProperty(ref selectedSpeechCaptionChoice, value))
            {
                OnPropertyChanged(nameof(CaptionDelaySeconds));
            }
        }
    }
    public bool IsCaptionDelaySelected => SelectedSpeechCaptionOption == SpeechCaptionOption.DismissalDelay;

    /// <summary>The saved caption delay, so the delay field applies only a changed value.</summary>
    public int? SavedCaptionDelaySeconds => speechTextConfiguration?.Get().EffectiveCaptionOptions?.DismissalDelaySeconds;
    public int? CaptionDelaySeconds
    {
        get => SelectedSpeechCaptionChoice?.CaptionValue is SpeechCaptionValue.Delay delay ? delay.Seconds : null;
        set => SelectedSpeechCaptionChoice = value is { } seconds
            ? SpeechCaptionOptionChoices.Single(choice => choice.CaptionValue == new SpeechCaptionValue.Delay(seconds))
            : null;
    }

    private Task StartCaptionedSpeechAsync(string exactText, Func<bool> playbackEligible,
        AudioOutputDevice? reviewedOutput = null, CancellationToken cancellationToken = default)
    {
        RetireSpeechCaption();
        var captionState = speechTextConfiguration?.Get();
        if (captionState?.Effective is not (SpeechTextMode.CurrentUtterance or SpeechTextMode.CurrentSentence))
        {
            return textToSpeech.SpeakAsync(exactText, activeSpeechVoice!, reviewedOutput ?? SelectedOutputDevice!, cancellationToken);
        }
        if (captionState.Effective == SpeechTextMode.CurrentSentence)
        {
            forceVisualResponse = true;
            NotifyOutputPolicyChanged();
            if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
            if (!playbackEligible()) { throw new OperationCanceledException("Speech output was retired before playback."); }
        }
        var request = HostActivity.RequireCurrent().Request;
        captionPresentationContext = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation);
        var response = captionResponseId;
        var callRevision = CallPolicyRevision;
        var privacy = privacyObservation.Current;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var voiceGeneration = voiceRecognition.Generation;
        bool Eligible() => !disposed && playbackEligible() && response == captionResponseId
            && IsCallMutationHostEligible && CanRevealPrivatePresentation
            && callRevision == CallPolicyRevision
            && privacyObservation.Current.TopologyRevision == privacy.TopologyRevision
            && privacyObservation.Current.MicrophoneAccess == privacy.MicrophoneAccess
            && recovery == Interlocked.Read(ref voiceRecoveryRevision)
            && (request.Origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == voiceGeneration)
            && speechTextConfiguration?.Get() is { Available: true } current
            && current.Effective == captionState.Effective
            && current.Revision == captionState.Revision;
        var id = speechCaption.Bind(response, request, exactText, Eligible, captionState.EffectiveCaptionOptions,
            captionState.Effective.Value);
        return textToSpeech.SpeakAsync(exactText, activeSpeechVoice!, reviewedOutput ?? SelectedOutputDevice!, id, cancellationToken);
    }

    private void RetireSpeechCaptionSource()
    {
        captionResponseId = Guid.NewGuid();
        RetireSpeechCaption();
    }

    private void RetireSpeechCaption()
    {
        speechCaption.Retire();
        captionPresentationContext = null;
        SetSpeechCaptionText(null);
        NotifyCaptionState();
    }

    private void CompleteSpeechCaption()
    {
        speechCaption.Complete();
        SetSpeechPlaybackFrame(SpeechPlaybackFrame.Inactive);
        NotifyCaptionState();
    }

    private void NotifyCaptionState()
    {
        SetProperty(ref notifiedCaptionEmphasis, SpeechCaptionEmphasis, nameof(SpeechCaptionEmphasis));
        if (SetProperty(ref notifiedCaptionPinned, IsSpeechCaptionPinned, nameof(IsSpeechCaptionPinned)))
        {
            OnPropertyChanged(nameof(SpeechCaptionPinLabel));
        }
        if (SetProperty(ref notifiedPreviousCaption, IsPreviousSpeechCaption, nameof(IsPreviousSpeechCaption)))
        {
            OnPropertyChanged(nameof(SpeechCaptionLabel));
        }
    }

    private void ChangeSpeechCaptionPin(bool pinned, SecurityAuditInitiator initiator)
    {
        var accepted = false;
        var denied = communicationPolicy.CommitVoiceSetting(OriginalOrigin(initiator), CallPolicyRevision,
            () => IsCallMutationHostEligible && CanRevealPrivatePresentation
                && initiator is SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand or SecurityAuditInitiator.VoiceCommand,
            () => accepted = speechCaption.SetPinned(pinned, captionResponseId, speechPlaybackFrame));
        if (denied is not null || !accepted)
        {
            Transcript = "Pinning requires an eligible, already-observed current caption; inspect current speech text.";
            RefreshSpeechPlaybackFrame();
            return;
        }
        RefreshSpeechPlaybackFrame();
        NotifyCaptionState();
        Transcript = pinned ? "Current caption pinned until unpinned or its source/privacy is retired."
            : "Current caption unpinned; the original completion deadline applies.";
    }

    public void ReportSpeechCaptionPresentationFailure(string exceptionType)
    {
        using var activity = captionPresentationContext?.Invoke();
        RetireSpeechCaption();
        if (activity is not null) { CaptionPresentationFailed(logger, exceptionType); }
        if (!disposed)
        {
            Transcript = "Speech-text presentation is unavailable until restart. The complete answer and required recovery remain visual.";
            forceVisualResponse = true;
            NotifyOutputPolicyChanged();
            if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
        }
        activity?.Complete(HostOperationOutcome.Failed);
    }

    private void SetSpeechCaptionText(string? text)
    {
        if (SetProperty(ref speechCaptionText, text, nameof(SpeechCaptionText)))
        {
            OnPropertyChanged(nameof(IsSpeechCaptionVisible));
        }
    }

    private void OnSpeechTextConfigurationChanged(object? sender, EventArgs args)
    {
        speechCaption.Retire();
        uiDispatcher.Post(SynchronizeSpeechTextConfiguration);
    }

    private void SynchronizeSpeechTextConfiguration()
    {
        RetireSpeechCaption();
        if (disposed) { return; }
        var captionState = speechTextConfiguration!.Get();
        // Publish the new choices first: a selector given a choice from a list it has not received yet shows no selection.
        OnPropertyChanged(nameof(SpeechTextChoices));
        SelectedSpeechTextChoice = SpeechTextChoices.FirstOrDefault(choice => choice.Mode == captionState.Effective);
        OnPropertyChanged(nameof(SpeechTextConfigurationStatus));
        OnPropertyChanged(nameof(HasSavedCaptionEmphasis));
        OnPropertyChanged(nameof(SpeechCaptionLabel));
        OnPropertyChanged(nameof(CanChangeSpeechText));
        OnPropertyChanged(nameof(SpeechCaptionOptionChoices));
        SelectedSpeechCaptionChoice = CurrentSpeechCaptionChoice();
        OnPropertyChanged(nameof(SavedCaptionDelaySeconds));
        OnPropertyChanged(nameof(SpeechCaptionPlacement));
        NotifyCaptionRows();
    }

    // The value dropdown shows the saved value of the selected caption option rather than an empty placeholder.
    private SpeechTextChoice? CurrentSpeechCaptionChoice()
    {
        if (speechTextConfiguration?.Get().EffectiveCaptionOptions is not { } options) { return null; }
        SpeechCaptionValue value = SelectedSpeechCaptionOption switch
        {
            SpeechCaptionOption.Placement => new SpeechCaptionValue.Placement(options.Placement),
            SpeechCaptionOption.DismissalDelay => new SpeechCaptionValue.Delay(options.DismissalDelaySeconds),
            _ => new SpeechCaptionValue.WordEmphasis(options.WordEmphasis),
        };
        return SpeechCaptionOptionChoices.FirstOrDefault(choice => choice.CaptionValue == value);
    }

    private Task RunNativeSpeechTextAsync(AppearanceCommandOperation operation) =>
        ExecuteSpeechTextCommandAsync(new(operation, Value: operation == AppearanceCommandOperation.Set
            ? SelectedSpeechTextChoice?.Mode ?? throw new InvalidOperationException("Choose a valid caption mode before saving.")
            : null), SecurityAuditInitiator.LocalUser);

    internal Task ExecuteSpeechTextCommandAsync(SpeechTextCommand command, SecurityAuditInitiator initiator,
        SpeechTextChoice? nativeChoice = null, CancellationToken cancellationToken = default) =>
        ExecuteSpeechTextCommandAsync(command, initiator, nativeChoice, null, cancellationToken);

    private async Task ExecuteSpeechTextCommandAsync(SpeechTextCommand command, SecurityAuditInitiator initiator,
        SpeechTextChoice? nativeChoice, Func<bool>? nativeCurrent, CancellationToken cancellationToken)
    {
        if (command.IsPinControl)
        {
            if (command.Operation == AppearanceCommandOperation.Get)
            {
                RefreshSpeechPlaybackFrame();
                Transcript = SpeechTextState.SerializePin(new(IsSpeechCaptionPinned, IsSpeechCaptionVisible));
            }
            else { ChangeSpeechCaptionPin(command.PinValue!.Value, initiator); }
            return;
        }
        if (!CanChangeSpeechText)
        {
            if (!disposed) { Transcript = "To change captions, finish the pending question or approval and use the unlocked window that owns Settings."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            Transcript = command.Error!;
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Set &&
            (command.Value == SpeechTextMode.CurrentSentence || command.CaptionValue is SpeechCaptionValue.WordEmphasis { Enabled: true }))
        {
            ReportSettingsCommandFeedback("Sentence captions and word emphasis are unavailable. No settings changed. Choose Show spoken words in Speech captions to see the full spoken text.",
                SpeechTextCommand.OptionId);
            return;
        }
        var service = speechTextConfiguration!;
        var origin = OriginalOrigin(initiator);
        var admitted = CaptureAudioControlEligibility(origin);
        bool Eligible() => admitted() && (nativeCurrent?.Invoke() ?? true);
        var presentationEligible = CapturePreferenceEligibility(initiator);
        var callRevision = CallPolicyRevision;
        var id = command.CaptionOption is { } caption ? SpeechTextCommand.IdFor(caption) : SpeechTextCommand.OptionId;
        speechTextControlActive = true;
        OnPropertyChanged(nameof(CanChangeSpeechText));
        try
        {
            if (nativeChoice is null) { await service.RefreshAsync(origin, Eligible, cancellationToken); }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var mode = command.Operation == AppearanceCommandOperation.Reset ? SpeechTextMode.Off : command.Value;
                var captionValue = command.Operation == AppearanceCommandOperation.Reset
                    ? command.CaptionOption switch
                    {
                        SpeechCaptionOption.Placement => (SpeechCaptionValue)new SpeechCaptionValue.Placement(SpeechCaptionOptions.Default.Placement),
                        SpeechCaptionOption.DismissalDelay => new SpeechCaptionValue.Delay(SpeechCaptionOptions.DefaultDelaySeconds),
                        SpeechCaptionOption.WordEmphasis => new SpeechCaptionValue.WordEmphasis(false),
                        _ => null,
                    } : command.CaptionValue;
                var choice = nativeChoice ?? (command.CaptionOption is null
                    ? service.Choices.Single(item => item.Mode == mode)
                    : service.CaptionChoices.Single(item => item.CaptionValue == captionValue));
                saved = await service.SelectAsync(choice, callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken);
                if (saved)
                {
                    await service.RefreshAsync(origin, Eligible, cancellationToken);
                    if (command.CaptionOption is { } changedOption) { captionRowDrafts.Remove(changedOption); }
                }
            }
            if (!Eligible()) { throw new InvalidOperationException("Speech-text presentation admission changed."); }
            var outcome = command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset
                ? saved ? "saved" : "denied" : "observed";
            var captionState = service.Get(outcome) with { PinControl = new(IsSpeechCaptionPinned, IsSpeechCaptionVisible) };
            var result = command.CaptionOption is { } option
                ? SpeechTextState.Serialize(captionState, option) : SpeechTextState.Serialize(captionState);
            if (IsSpeaking) { Transcript = result; }
            else
            {
                PresentSettingResult(initiator, id, command.Operation, saved && captionState.Available && captionState.Recovery is null,
                    "Speech-text configuration.", result, revealWindow: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            service.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Inspecting or saving speech-text presentation preference");
            if (presentationEligible())
            {
                Transcript = "Speech-text preference not confirmed. Captions remain off.";
                // A requested audit can still be preparing the required panel. Do not wait on or replace that owned preparation.
                if (!IsSpeaking && !IsResponseInteractionPending && Volatile.Read(ref activeApprovalPreparations) == 0)
                {
                    ShowSettingFailure(initiator, id, "Speech-text preference not confirmed.", "Captions remain off. Inspect saved state and audit receipts before explicit repair.");
                }
            }
        }
        finally { speechTextControlActive = false; SynchronizeSpeechTextConfiguration(); }
    }
}
