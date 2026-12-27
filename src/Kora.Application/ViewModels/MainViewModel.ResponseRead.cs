using Kora.Application.Infrastructure;
using Kora.Application.Diagnostics;
using Kora.Application.Voice;
using Kora.Application.Communication;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Kora.Tools.Speech;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel : ISpeechReadOncePlayback
{
    private readonly SpeechReadOnce speechReadOnce;
    private sealed record CurrentResponseSpeech(Guid Id, long Revision, AssistantState State,
        string Title, string Body, HostRequest? Request)
    {
        internal FinalizedModelAnswer? ModelAnswer { get; init; }
    }
    private CurrentResponseSpeech? ordinaryResponse;
    private long ordinaryResponseRevision;
    private CancellationTokenSource? responseReadCancellation;
    private Task responseReadQuiescence = Task.CompletedTask;
    private Task responseReadPlaybackQuiescence = Task.CompletedTask;
    private SecurityAuditEvent? responseReadAudit;
    private Func<bool> responseReadDecisionsEligible = static () => true;

    public void BindResponseReadDecisionGate(Func<bool> eligible)
    {
        RetireCurrentResponseSpeech();
        responseReadDecisionsEligible = eligible;
        NotifyResponseReadDecisionAvailability();
    }

    private sealed record ResponseReadInput(ResponseSpeechTarget? Target, SecurityAuditInitiator Initiator, Func<bool> Eligible,
        Func<CancellationToken, Task>? SelectedAnswerRead, Func<bool> ChannelEligible);

    public AsyncCommand ReadCurrentResponseCommand { get; }
    public string ReadCurrentResponseStatus { get; private set; } = string.Empty;
    public SpeechReadOutcome? LastResponseReadOutcome { get; private set; }
    public string ResponseReadModelUnavailableReason => SpeechReadOnce.ModelLaneUnavailableReason;
    public bool IsCurrentResponseReadActive => responseReadCancellation is not null;
    public bool CanReadCurrentResponse => Volatile.Read(ref ordinaryResponse) is not null && IsSpeechResponseEnabled
        && !speechInterruptionActive
        && !IsProtectedCall && !IsResponseInteractionPending
        && responseReadDecisionsEligible() && !IsSpeechProviderOperationActive
        && !IsBusy && !IsSpeaking && responseReadCancellation is null;

    private ResponseReadInput CaptureResponseReadInput(SecurityAuditInitiator initiator = SecurityAuditInitiator.LocalUser,
        CallSpeechLease? callSpeechLease = null)
    {
        var target = retainedAnswerSpeech?.Target ?? (Volatile.Read(ref ordinaryResponse) is { } source
            ? new ResponseSpeechTarget(source.Id, source.Revision, CallPolicyRevision)
            : (ResponseSpeechTarget?)null);
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (origin == RequestOrigin.ActivatedVoice) { initiator = SecurityAuditInitiator.VoiceCommand; }
        var privacy = privacyObservation.Current;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var owner = auditImpactOwnerRevision();
        var speech = speechConfiguration.Get().Revision;
        var output = SelectedOutputDevice;
        var effectiveOutput = EffectiveOutputDevice;
        var mode = EffectiveResponseMode;
        var volume = audioPlaybackSettings.VolumeState?.Revision;
        var rate = audioPlaybackSettings.RateState?.Revision;
        var outputRevision = outputConfiguration?.Get(CallPolicyRevision).Revision;
        var responseModeRevision = responseModeConfiguration?.Get().Revision;
        var feedbackRevision = inCallFeedbackConfiguration?.Get().Revision;
        var voiceGeneration = voiceRecognition.Generation;
        var operationRevision = Interlocked.Read(ref responseReadOperationRevision);
        bool ChannelEligible() => origin is RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice
            && IsResponseSpeechEligible(callSpeechLease) && (!IsProtectedCall || callSpeechLease is not null)
            && !IsResponseInteractionPending
            && responseReadDecisionsEligible() && !IsBusy && !IsSpeechProviderOperationActive
            && privacyObservation.Current.TopologyRevision == privacy.TopologyRevision
            && privacyObservation.Current.MicrophoneAccess == privacy.MicrophoneAccess
            && privacyObservation.Current.SessionState == privacy.SessionState
            && recovery == Interlocked.Read(ref voiceRecoveryRevision)
            && owner == auditImpactOwnerRevision()
            && speech == speechConfiguration.Get().Revision
            && SelectedOutputDevice == output && EffectiveOutputDevice == effectiveOutput
            && EffectiveResponseMode == mode
            && volume == audioPlaybackSettings.VolumeState?.Revision
            && rate == audioPlaybackSettings.RateState?.Revision
            && outputRevision == outputConfiguration?.Get(CallPolicyRevision).Revision
            && responseModeRevision == responseModeConfiguration?.Get().Revision
            && feedbackRevision == inCallFeedbackConfiguration?.Get().Revision
            && operationRevision == Interlocked.Read(ref responseReadOperationRevision)
            && (origin != RequestOrigin.ActivatedVoice || IsVoiceEnabled && HasVoiceConsent
                && CallObservation.AllowActivation && voiceRecognition.Generation == voiceGeneration);
        bool SelectedChannelEligible() => ChannelEligible() && CanEnterRetainedAnswerRead;
        return new(target, initiator, () => target is { } exact && IsCurrentResponseSpeechTarget(exact)
            && ChannelEligible(), captureSelectedAnswerRead?.Invoke(SelectedChannelEligible), SelectedChannelEligible);
    }

    private bool IsCurrentResponseSpeechTarget(ResponseSpeechTarget target)
    {
        return retainedAnswerSpeech is { } retained ? retained.Target == target && retained.Admitted()
            && HostActivity.Current?.Request == retained.Request
            && target.PolicyRevision == CallPolicyRevision
            : Volatile.Read(ref ordinaryResponse)?.Id == target.ResponseId
                && target.Revision == Interlocked.Read(ref ordinaryResponseRevision)
                && target.PolicyRevision == CallPolicyRevision;
    }

    private void RetireResponseReadPlayback()
    {
        activeCallSpeechLease?.Dispose();
        if (responseReadCancellation is { } cancellation)
        {
            cancellation.Cancel();
            textToSpeech.InvalidateOutput();
        }
    }

    public void RetireCurrentResponseSpeech()
    {
        RetireResponseReadProposal();
        RetireCallSpeechReview();
        Interlocked.Exchange(ref ordinaryResponse, null);
        Interlocked.Increment(ref ordinaryResponseRevision);
        RetireResponseReadPlayback();
        uiDispatcher.Post(() => CurrentResponseChanged?.Invoke(this, EventArgs.Empty));
        uiDispatcher.Post(NotifyResponseReadChanged);
        uiDispatcher.Post(() => OnPropertyChanged(nameof(IsDetailsOfferPending)));
    }

    public event EventHandler? CurrentResponseChanged;

    private void BindCurrentResponseSpeech(bool eligible, FinalizedModelAnswer? modelAnswer = null)
    {
        if (eligible)
        {
            Volatile.Write(ref ordinaryResponse, new(Guid.NewGuid(), Interlocked.Read(ref ordinaryResponseRevision),
                State, ResponseTitle, ResponseBody, HostActivity.Current?.Request) { ModelAnswer = modelAnswer });
        }
        ReadCurrentResponseStatus = string.Empty;
        NotifyResponseReadChanged();
    }

    private void NotifyResponseReadChanged()
    {
        NotifyCallSpeechChanged();
        OnPropertyChanged(nameof(CanReadCurrentResponse));
        OnPropertyChanged(nameof(ReadCurrentResponseStatus));
        OnPropertyChanged(nameof(IsCurrentResponseReadActive));
        ReadCurrentResponseCommand.NotifyCanExecuteChanged();
    }

    private void ReportResponseRead(string status)
    {
        ReadCurrentResponseStatus = status;
        OnPropertyChanged(nameof(ReadCurrentResponseStatus));
        Transcript = status;
    }

    private void LogSpokenResponseFailure(Exception exception, string operation, bool oneShot)
    {
        if (oneShot) { ResponseReadFailed(logger, exception.GetType().Name); }
        else { ApplicationLog.Error(logger, exception, operation); }
    }

    private async Task ExecuteResponseReadCommandAsync(ResponseReadCommand command, string originalInput,
        SecurityAuditInitiator initiator, ResponseReadInput? capturedInput)
    {
        if (!command.IsValid)
        {
            ReportResponseRead("Response read command was not accepted. Use exactly read that aloud or read current response, with the optional current assistant name; no extra source, text or controls. Nothing was played, answered, approved or sent to a model.");
            return;
        }
        if (!isAssistantNameAvailable && commandRouter.IsActivationPrefixed(originalInput, AssistantName))
        {
            ReportResponseRead("Assistant prefix routing is unavailable; no response playback was dispatched.");
            return;
        }
        var input = capturedInput ?? CaptureResponseReadInput(initiator);
        if (command.SelectedAnswer)
        {
            if (input.SelectedAnswerRead is not { } read || !input.ChannelEligible())
            {
                ReportResponseRead("Select one exact retained ASSISTANT answer in the open conversation, then request read selected answer. Speech unavailable or changed input is not replayed; no current-answer fallback.");
                return;
            }
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(OriginalOrigin(initiator), async () =>
            {
                if (!input.ChannelEligible())
                { throw new OperationCanceledException("The original selected-answer input channel expired."); }
                await read(CancellationToken.None);
            });
            return;
        }
        await Kora.Application.Hosting.HostRequestRunner.RunAsync(OriginalOrigin(initiator),
            () => ReadCurrentResponseAsync(input));
    }

    private async Task ReadCurrentResponseAsync(ResponseReadInput input)
    {
        if (input.Target is not { } target || !input.Eligible() || IsSpeaking || responseReadCancellation is not null)
        {
            LastResponseReadOutcome = SpeechReadOutcome.Denied;
            ReportResponseRead("Read current response is unavailable: use an eligible current ordinary response, no pending decision, and the owning unlocked host. Normal speech mode, call/privacy, voice, volume and output admission still apply; inspect Speech and audio settings. No replay was queued.");
            return;
        }
        // Both native and exact command routes invoke the same action with no raw-text argument.
        if (State == AssistantState.Listening && Volatile.Read(ref ordinaryResponse) is { } source)
        {
            State = source.State;
        }
        await speechReadOnce.ExecuteAsync(target, input.Initiator, CancellationToken.None);
    }

    async Task<SpeechReadOutcome> ISpeechReadOncePlayback.ReadOnceAsync(ResponseSpeechTarget target, SecurityAuditInitiator initiator,
        CancellationToken cancellationToken)
    {
        LastResponseReadOutcome = await ReadResponseOnceAsync(target, initiator, cancellationToken: cancellationToken);
        OnPropertyChanged(nameof(LastResponseReadOutcome));
        return LastResponseReadOutcome.Value;
    }

    private async Task<SpeechReadOutcome> ReadResponseOnceAsync(ResponseSpeechTarget target, SecurityAuditInitiator initiator,
        CallSpeechLease? callSpeechLease = null, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) { return SpeechReadOutcome.Cancelled; }
        var input = CaptureResponseReadInput(initiator, callSpeechLease);
        if (target.ResponseId == Guid.Empty || input.Target != target || !input.Eligible()
            || IsSpeaking || responseReadCancellation is not null)
        {
            ReportResponseRead("Read current response was refused: its exact source, policy or speech admission is no longer current.");
            return SpeechReadOutcome.Denied;
        }
        var request = HostActivity.RequireCurrent().Request;
        initiator = input.Initiator;
        if (request.Origin == RequestOrigin.LocalUi
            && initiator is not (SecurityAuditInitiator.LocalUser or SecurityAuditInitiator.TypedCommand))
        {
            ReportResponseRead("Response playback requires original native, typed or activated-voice input.");
            return SpeechReadOutcome.Denied;
        }
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,
            callSpeechLease?.Expiration ?? CancellationToken.None);
        cancellation.CancelAfter(TimeSpan.FromMinutes(2));
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var playbackReleased = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        responseReadCancellation = cancellation;
        using var invalidation = cancellation.Token.Register(() => textToSpeech.InvalidateOutput());
        responseReadQuiescence = released.Task;
        responseReadPlaybackQuiescence = playbackReleased.Task;
        NotifyResponseReadChanged();
        SecurityAuditEvent? audit = null;
        var retained = retainedAnswerSpeech;
        var outcome = SpeechReadOutcome.Cancelled;
        var playbackCompleted = false;
        var terminalAuditStarted = false;
        var wakeOwner = voiceRecognition as HandsFreeVoiceRecognitionService;
        WakeSpeechInterruptionCapture? wakeInterruption = null;
        using var activity = HostActivity.BeginChild(HostActivityLayer.Application, HostOperation.Presentation);
        try
        {
            audit = await StartAuditAsync(SecurityAuditCategory.ApplicationExecution,
                callSpeechLease is null ? SpeechReadOnce.AuditActionId : CallSpeechAuditAction, initiator,
                target.ResponseId.ToString("D"));
            responseReadAudit = audit;
            if (retained is not null)
            {
                var sourceActivity = HostActivity.RequireCurrent().Activity!;
                sourceActivity.SetTag("kora.source.request.id", retained.Source.Request.RequestId.Value);
                sourceActivity.SetTag("kora.source.task.id", retained.Source.Request.TaskId.Value);
                sourceActivity.SetTag("kora.source.revision", retained.Target.Revision);
            }
            bool Eligible() => input.Eligible() && !cancellation.IsCancellationRequested;
            if (retained is { Attention: false } && wakeOwner is not null)
            { wakeInterruption = await StartWakeSpeechInterruptionAsync(wakeOwner, cancellation.Token); }
            var played = Eligible() && await TrySpeakCurrentResponseAsync(cancellationToken: cancellation.Token,
                additionalEligibility: Eligible, spokenText: callSpeechLease?.Text ?? retained?.Source.Text,
                validateReadSource: retained?.Validate,
                callSpeechLease: callSpeechLease, readOutcome: actual => outcome = actual);
            playbackCompleted = played;
            terminalAuditStarted = true;
            await WriteAuditAsync(audit.WithOutcome(played ? SecurityAuditOutcome.Succeeded
                    : outcome == SpeechReadOutcome.Failed ? SecurityAuditOutcome.Failed : SecurityAuditOutcome.Cancelled,
                played ? retained is null ? "current-response-played" : "retained-answer-played"
                    : "speech-unavailable-or-retired"), retiredResponseReadCancellation: !played);
            audit = null;
            outcome = played ? Eligible() ? SpeechReadOutcome.Played : SpeechReadOutcome.Unknown : outcome;
            if (retained is not null && outcome == SpeechReadOutcome.Played)
            { retained.Result = retained.Attention ? "Playback finished. The item is still in Sessions."
                : "Exact retained ASSISTANT answer playback completed once. No replay is queued."; }
            else if (retained is { Interrupted: true } && !textToSpeech.IsSpeaking)
            {
                retained.InterruptionConfirmed = true;
                retained.Result = retained.Attention ? "Playback stopped. The item is still in Sessions."
                    : "Exact retained ASSISTANT answer playback interrupted. No successful full reading or replay is claimed.";
            }
            activity.Complete(ResponseReadActivityOutcome(outcome));
            if (outcome == SpeechReadOutcome.Unknown)
            {
                PreserveSpokenResponseFailure("Read terminal publication is unconfirmed after source retirement. Full visual output retained; no success or replay is claimed.");
                ReportResponseRead("Read terminal publication is unconfirmed. Full visual output retained; no replay.");
            }
            else if (IsCurrentResponseSpeechTarget(target))
            {
                ReportResponseRead(retained?.Result ?? (played ? "Current response playback completed once. No replay is queued."
                    : "Current response was not played completely. Full visual output is retained; inspect speech length, privacy, voice, volume and output recovery. Make a fresh explicit request after recovery."));
            }
        }
        catch (OperationCanceledException)
        {
            outcome = playbackCompleted ? SpeechReadOutcome.Unknown : SpeechReadOutcome.Cancelled;
            if (audit is not null && !terminalAuditStarted)
            {
                if (!await RetireResponseReadAudit(audit, SecurityAuditOutcome.Cancelled, "cancelled"))
                { outcome = SpeechReadOutcome.Unknown; }
            }
            if (terminalAuditStarted) { outcome = SpeechReadOutcome.Unknown; }
            if (callSpeechLease is not null)
            { ReportResponseRead("Reviewed call speech was cancelled or retired. No successful full reading or replay is claimed."); }
            else if (!disposed)
            {
                PreserveSpokenResponseFailure("Response reading was cancelled or its terminal evidence is unconfirmed. Full visual output retained; no success or replay is claimed.");
                ReportResponseRead("Current response reading cancelled or unconfirmed. Full visual output retained; no replay.");
            }
            activity.Complete(ResponseReadActivityOutcome(outcome));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or AggregateException)
        {
            outcome = SpeechReadOutcome.Unknown;
            ResponseReadFailed(logger, exception.GetType().Name);
            if ((retained is not null || callSpeechLease is not null) && audit is not null && !terminalAuditStarted)
            {
                await RetireResponseReadAudit(audit, SecurityAuditOutcome.Failed, "retained-source-or-playback-unconfirmed");
            }
            if (!disposed)
            {
                if (textToSpeech.IsSpeaking) { ClearActiveSpeechVoice(); }
                PreserveSpokenResponseFailure("Response playback or its audit/resource completion could not be confirmed. The full answer remains visual; no successful read is claimed. Inspect speech readiness before a fresh explicit request.");
                ReportResponseRead("Read current response is unavailable: playback/audit completion could not be confirmed.");
            }
            activity.Complete(HostOperationOutcome.Unknown);
        }
        finally
        {
            responseReadAudit = null;
            responseReadCancellation = null;
            // The interruption action joins playback; release that receipt before joining its callback.
            playbackReleased.TrySetResult();
            if (wakeInterruption is not null)
            {
                try
                {
                    await wakeInterruption.DisposeAsync();
                    await wakeOwner!.ResumeAfterActivatedInputAsync();
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    SpeechInterruptionFailed(logger, exception.GetType().Name);
                    outcome = SpeechReadOutcome.Unknown;
                    HoldVoiceInput("Microphone closed - wake interruption capture or cleanup failed");
                    ReportResponseRead("Wake interruption is unconfirmed. No capture readiness or successful interruption is claimed; inspect voice recovery.");
                    retained!.Result = ReadCurrentResponseStatus;
                }
            }
            released.TrySetResult();
            NotifyResponseReadChanged();
        }
        return outcome;
    }

    private static HostOperationOutcome ResponseReadActivityOutcome(SpeechReadOutcome outcome) => outcome switch
    {
        SpeechReadOutcome.Played => HostOperationOutcome.Completed,
        SpeechReadOutcome.Cancelled or SpeechReadOutcome.Denied => HostOperationOutcome.Cancelled,
        SpeechReadOutcome.Failed => HostOperationOutcome.Failed,
        _ => HostOperationOutcome.Unknown,
    };

    private async Task<bool> RetireResponseReadAudit(SecurityAuditEvent audit, SecurityAuditOutcome outcome, string reason)
    {
        try
        {
            await WriteAuditAsync(audit.WithOutcome(outcome, reason), retiredResponseReadCancellation: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or AggregateException or OperationCanceledException)
        {
            ResponseReadFailed(logger, exception.GetType().Name);
            ReportResponseRead("Read terminal evidence is unconfirmed. Full visual output retained; no success or replay is claimed.");
            return false;
        }
    }
}
