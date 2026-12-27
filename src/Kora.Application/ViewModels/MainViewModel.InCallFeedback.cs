using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Application.Communication;
using Kora.Application.Voice;
using CallSettingOperation = Kora.Application.Configuration.InCallFeedbackCommand.CallSettingOperation;
using CallSettingsVoiceReview = Kora.Application.Communication.CallVoiceActivationReview.CallSettingsVoiceReview;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly InCallFeedbackConfigurationService? inCallFeedbackConfiguration;
    private InCallFeedbackChoice? selectedInCallFeedbackChoice;
    private bool inCallFeedbackControlActive;
    private Func<bool> inCallFeedbackNativeLifetime = static () => false;
    private CallSettingsVoiceReview? callSettingsVoiceReview;
    private bool callSettingsVoicePending;
    private long callSettingsVoiceRevision;

    public void BindInCallFeedbackNativeLifetime(Func<bool> lifetime)
    {
        inCallFeedbackNativeLifetime = lifetime;
        OnPropertyChanged(nameof(CanInspectInCallFeedbackNative));
        OnPropertyChanged(nameof(CanChangeInCallFeedbackNative));
    }

    public AsyncCommand RefreshInCallFeedbackCommand { get; }
    public AsyncCommand SaveInCallFeedbackCommand { get; }
    public AsyncCommand ResetInCallFeedbackCommand { get; }
    public IReadOnlyList<InCallFeedbackChoice> InCallFeedbackChoices => inCallFeedbackConfiguration?.Choices ?? [];
    public InCallFeedbackChoice? SelectedInCallFeedbackChoice
    {
        get => selectedInCallFeedbackChoice;
        set => SetProperty(ref selectedInCallFeedbackChoice, value);
    }
    public bool CanInspectInCallFeedback => inCallFeedbackConfiguration is not null && IsCallMutationHostEligible
        && !inCallFeedbackControlActive && !IsResponseInteractionPending;
    public bool CanInspectInCallFeedbackNative => CanInspectInCallFeedback && inCallFeedbackNativeLifetime();
    public bool CanChangeInCallFeedbackNative => CanInspectInCallFeedbackNative && inCallFeedbackConfiguration!.Get().Available;
    public string InCallFeedbackStatus => inCallFeedbackConfiguration is null
        ? "Call response settings are unavailable. Call and privacy protections still apply."
        : SettingsText.Describe(DescribeInCallFeedback(), SelectedInCallFeedbackChoice?.Mode);

    private InCallFeedbackMode DesiredInCallFeedback => inCallFeedbackConfiguration?.Get().Desired ?? InCallFeedbackRules.Default;
    public bool IsInCallFeedbackOverrideApplied => communicationPolicy.Current.EffectiveState is CallState.Active or CallState.Suspected
        && DesiredInCallFeedback != InCallFeedbackMode.Inherit
        && (inCallFeedbackConfiguration is null || inCallFeedbackConfiguration.Get().Available);

    private InCallFeedbackCommandResult DescribeInCallFeedback(string outcome = "observed") =>
        inCallFeedbackConfiguration!.Get(CallPolicyRevision, outcome) with
        {
            CallState = communicationPolicy.Current.EffectiveState,
            Applied = IsInCallFeedbackOverrideApplied,
            Effective = inCallFeedbackConfiguration.Get().Available ? EffectiveResponseMode : null,
            SpeechEligible = IsSpeechResponseEnabled,
            MandatoryVisual = IsCallVisualOverrideActive || forceVisualResponse || !IsSpeechOutputAvailable,
            OutputPolicy = ResponseOutputStatus,
        };

    private void OnInCallFeedbackChanged(object? sender, EventArgs args)
    {
        RetireSpeechCaptionSource();
        if (IsSpeaking) { forceVisualResponse = true; }
        uiDispatcher.Post(SynchronizeInCallFeedback);
    }

    private void SynchronizeInCallFeedback()
    {
        if (disposed) { return; }
        // Publish the new choices first: a selector given a choice from a list it has not received yet shows no selection.
        OnPropertyChanged(nameof(InCallFeedbackChoices));
        SelectedInCallFeedbackChoice = InCallFeedbackChoices.FirstOrDefault(choice => choice.Mode == DesiredInCallFeedback);
        NotifyOutputPolicyChanged();
    }

    internal async Task ExecuteInCallFeedbackCommandAsync(InCallFeedbackCommand command, SecurityAuditInitiator initiator,
        InCallFeedbackChoice? nativeChoice = null, CancellationToken cancellationToken = default)
    {
        if (command.SettingId is not null)
        {
            await ExecuteCallSettingVoiceAsync(command, initiator, cancellationToken);
            return;
        }
        var nativeLifetime = inCallFeedbackNativeLifetime;
        if (!CanInspectInCallFeedback || initiator == SecurityAuditInitiator.LocalUser && !nativeLifetime())
        {
            if (!disposed) { Transcript = "Call feedback requires the owning unlocked host, admitted audio session, current native surface and no pending question/approval."; }
            return;
        }
        if (command.Operation == AppearanceCommandOperation.Clarify)
        {
            ShowFailure("Clarify the call feedback setting.", command.Error!);
            return;
        }
        var service = inCallFeedbackConfiguration!;
        var origin = OriginalOrigin(initiator);
        var hostEligible = CaptureAudioControlEligibility(origin);
        var nameRevision = assistantNameConfiguration.Get().Revision;
        var generation = voiceRecognition.Generation;
        bool Eligible() => hostEligible() && (initiator != SecurityAuditInitiator.LocalUser
            || ReferenceEquals(nativeLifetime, inCallFeedbackNativeLifetime) && nativeLifetime())
            && assistantNameConfiguration.Get().Revision == nameRevision
            && (origin != RequestOrigin.ActivatedVoice || voiceRecognition.Generation == generation);
        var callRevision = CallPolicyRevision;
        var preserveResponse = IsSpeaking;
        inCallFeedbackControlActive = true;
        NotifyOutputPolicyChanged();
        try
        {
            if (nativeChoice is null) { await service.RefreshAsync(origin, callRevision, Eligible, cancellationToken); }
            var saved = false;
            if (command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset)
            {
                var reset = command.Operation == AppearanceCommandOperation.Reset;
                var mode = reset ? InCallFeedbackRules.Default : command.Value;
                var choice = nativeChoice ?? service.Choices.Single(item => item.Mode == mode);
                saved = await service.SelectAsync(choice, reset, callRevision, origin, initiator, communicationPolicy, Eligible, cancellationToken);
            }
            if (!Eligible()) { throw new InvalidOperationException("Call feedback admission changed before presentation."); }
            preserveResponse |= IsSpeaking;
            if (saved && IsSpeaking) { await textToSpeech.StopAsync(CancellationToken.None); }
            if (!Eligible()) { throw new InvalidOperationException("Call feedback admission changed during output retirement."); }
            SynchronizeInCallFeedback();
            var result = InCallFeedbackCommandResult.Serialize(DescribeInCallFeedback(
                command.Operation is AppearanceCommandOperation.Set or AppearanceCommandOperation.Reset ? saved ? "saved" : "denied" : "observed"));
            if (preserveResponse)
            {
                Transcript = result;
                PreserveSpokenResponseFailure("Call feedback result is in Settings/transcript; the complete interrupted response remains visual.");
            }
            else
            {
                PresentResponse(AssistantState.Information, "In-call feedback configuration.", result, refreshOutput: false);
                forceVisualResponse = true;
                NotifyOutputPolicyChanged();
                if (CanRevealPrivatePresentation) { WindowActionRequested?.Invoke(this, WindowAction.Show); }
            }

        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException or TimeoutException or ArgumentOutOfRangeException)
        {
            service.HoldUnavailable();
            ApplicationLog.Error(logger, exception, "Inspecting or saving in-call feedback");
            if (!disposed)
            {
                if (preserveResponse || IsResponseInteractionPending)
                {
                    Transcript = "Call feedback preference not confirmed. " + "The cause is unknown. No safe recovery is currently available from this message.";
                    PreserveSpokenResponseFailure("Call feedback was not confirmed; the complete response remains visual.");
                }
                else { ShowFailure("Call feedback preference not confirmed.", "The cause is unknown. No safe recovery is currently available from this message."); }
            }
        }
        finally
        {
            inCallFeedbackControlActive = false;
            SynchronizeInCallFeedback();
        }
    }

    private async Task ExecuteCallSettingVoiceAsync(InCallFeedbackCommand command, SecurityAuditInitiator initiator,
        CancellationToken token)
    {
        const string refused = "Call setting voice operation refused. Use the native Calls setting; call, privacy and listening protections remain.";
        var origin = OriginalOrigin(initiator);
        if (origin != RequestOrigin.ActivatedVoice || initiator != SecurityAuditInitiator.VoiceCommand
            || HostActivity.Current is not { Outcome: HostOperationOutcome.Unknown } input
            || input.Request.InvocationId is not null || !IsCallMutationHostEligible
            || !HasVoiceConsent || !IsVoiceEnabled
            || command.SettingOperation is not (CallSettingOperation.Get or CallSettingOperation.Set or CallSettingOperation.Confirm or CallSettingOperation.Cancel)
            || !InCallFeedbackCommand.ReviewedSettingIds.Contains(command.SettingId!, StringComparer.Ordinal)
            || command.SettingOperation == CallSettingOperation.Set && (command.Enabled is null
                || command.SettingId is InCallFeedbackCommand.SpeechOnceId && command.Enabled != true))
        { Transcript = refused; return; }
        if (command.SettingOperation == CallSettingOperation.Cancel && command.SettingId is not InCallFeedbackCommand.SpeechOnceId)
        {
            if (callSettingsVoicePending || string.Equals(callSettingsVoiceReview?.SettingId, command.SettingId, StringComparison.Ordinal))
            {
                callSettingsVoiceReview = null;
                Interlocked.Increment(ref callSettingsVoiceRevision);
            }
            try
            {
                var cancellationAudit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation,
                    "call.setting.voice-cancel", initiator, command.SettingId!);
                await CompleteAuditAsync(cancellationAudit, SecurityAuditOutcome.Succeeded, "proposal-retired");
                Transcript = "Cancelled " + command.SettingId + ". No call preference was saved.";
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                ApplicationLog.Error(logger, exception, "Auditing call setting voice cancellation");
                Transcript = "Call proposal retired, but cancellation audit is unconfirmed. Inspect native Calls settings; no retry is claimed.";
            }
            return;
        }
        if (callSettingsVoicePending) { Transcript = refused; return; }
        if (command.SettingId is InCallFeedbackCommand.SpeechOnceId)
        {
            await ExecuteCallSpeechVoiceAsync(command.SettingOperation.Value);
            return;
        }
        callSettingsVoicePending = true;
        bool? reply = null;
        SecurityAuditEvent? audit = null;
        try
        {
            var enablingActivation = command.SettingId is InCallFeedbackCommand.VoiceActivationId
                && (command.SettingOperation == CallSettingOperation.Set && command.Enabled == true
                    || command.SettingOperation == CallSettingOperation.Confirm
                        && callSettingsVoiceReview?.Desired.AllowVoiceActivationDuringCalls == true);
            if (enablingActivation && !await Task.Run(IsCallVoiceActivationVoiceEnablementAllowed, token))
            {
                callSettingsVoiceReview = null;
                const string gateRefusal = "Voice enabling refused. Turn On Allow voice to enable call voice activation by clicking in Settings > Calls first. No call preference was saved.";
                audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "call.setting.voice-readback",
                    initiator, command.SettingId!);
                Transcript = gateRefusal;
                await SpeakExactQuestionAsync(gateRefusal, CaptureAudioControlEligibility(origin), token);
                await CompleteAuditAsync(audit, SecurityAuditOutcome.Denied, "native-voice-enablement-required");
                audit = null;
                return;
            }
            if (command.SettingOperation == CallSettingOperation.Confirm)
            {
                var review = callSettingsVoiceReview;
                callSettingsVoiceReview = null;
                if (review is null || !review.Confirm(command.SettingId!))
                { Transcript = refused; return; }
                var outcome = await SetCallSettingsAsync(review.Desired, voiceReview: review);
                Transcript = outcome is CallMutationOutcome.Applied or CallMutationOutcome.Unchanged
                    ? "Saved " + review.SettingId + " on this device. No listening, consent, grant or response replay was started."
                    : "Call preference save not confirmed. Inspect native Calls settings; no retry or rollback is claimed.";
                return;
            }
            var call = communicationPolicy.Current;
            var saved = await Task.Run(callAwarePreferences.Load, token);
            var captured = CaptureAudioControlEligibility(origin);
            var name = assistantNameConfiguration.Get().Revision;
            var owner = settingsOwnershipRevision();
            var ownerBinding = Interlocked.Read(ref settingsOwnershipBindingRevision);
            var revision = Interlocked.Read(ref callSettingsVoiceRevision);
            var voiceEnablement = Interlocked.Read(ref callVoiceActivationVoiceEnablementRevision);
            var nativeAlways = Interlocked.Read(ref spokenAlwaysApprovalsNativeRevision);
            var enabling = command.SettingOperation == CallSettingOperation.Set && command.Enabled == true;
            bool Eligible() => captured() && !disposed && CanRevealPrivatePresentation
                && communicationPolicy.Current == call && (saved ?? CallAwareSettings.Default) == call.Settings
                && assistantNameConfiguration.Get().Revision == name && settingsOwnershipRevision() == owner
                && ownerBinding == Interlocked.Read(ref settingsOwnershipBindingRevision)
                && revision == Interlocked.Read(ref callSettingsVoiceRevision)
                && (!enabling || command.SettingId is not InCallFeedbackCommand.VoiceActivationId
                    || voiceEnablement == Interlocked.Read(ref callVoiceActivationVoiceEnablementRevision)
                        && IsCallVoiceActivationVoiceEnablementAllowed())
                && (!enabling || command.SettingId is not InCallFeedbackCommand.SpokenAlwaysApprovalsId
                    || nativeAlways == Interlocked.Read(ref spokenAlwaysApprovalsNativeRevision)
                        && spokenAlwaysApprovalsNativeLifetime());
            var current = command.SettingId switch
            {
                InCallFeedbackCommand.SpokenApprovalsId => call.Settings.AllowSpokenApprovalsDuringCalls,
                InCallFeedbackCommand.SpokenAlwaysApprovalsId => call.Settings.AllowSpokenAlwaysApprovalsDuringCalls,
                _ => call.Settings.AllowVoiceActivationDuringCalls,
            };
            if (!Eligible() || call.IsProtected && enabling && (!current
                || command.SettingId is InCallFeedbackCommand.SpokenAlwaysApprovalsId && !call.Settings.AllowSpokenApprovalsDuringCalls))
            { Transcript = refused; return; }
            var label = command.SettingId switch
            {
                InCallFeedbackCommand.SpokenApprovalsId => "Allow spoken approvals during calls",
                InCallFeedbackCommand.SpokenAlwaysApprovalsId => "Allow spoken Always approvals during calls",
                _ => "Allow voice activation during calls",
            };
            var readback = label + ": currently " + (current ? "On" : "Off") + ".";
            CallSettingsVoiceReview? proposed = null;
            if (command.SettingOperation == CallSettingOperation.Set)
            {
                callSettingsVoiceReview = null;
                var desiredValue = command.Enabled!.Value;
                var desired = command.SettingId switch
                {
                    InCallFeedbackCommand.SpokenApprovalsId => call.Settings with { AllowSpokenApprovalsDuringCalls = desiredValue },
                    InCallFeedbackCommand.SpokenAlwaysApprovalsId => call.Settings with { AllowSpokenAlwaysApprovalsDuringCalls = desiredValue },
                    _ => call.Settings with { AllowVoiceActivationDuringCalls = desiredValue },
                };
                readback += " Proposed " + (desiredValue ? "On" : "Off") + " on this device."
                    + (desiredValue && !current
                        ? " Warning: this reduces call protection. "
                            + (command.SettingId is InCallFeedbackCommand.SpokenAlwaysApprovalsId
                                ? "Spoken Always can create perpetual exact-operation grants; spoken approvals must also be On."
                                : command.SettingId is InCallFeedbackCommand.VoiceActivationId
                                    ? $"Call audio may be captured while {AssistantName} listens during calls. Otherwise eligible activated commands and question replies can run during calls; listening consent and holds remain."
                                    : "Spoken Once and Session approvals can authorize exact operations during calls; spoken Always still requires its separate setting.")
                        : " Protection is not reduced.")
                    + (desiredValue && current && command.SettingId is InCallFeedbackCommand.VoiceActivationId
                        ? $" Call audio may be captured while {AssistantName} listens during calls." : string.Empty)
                    + " No setting is saved yet. Separately say confirm " + command.SettingId + " or cancel " + command.SettingId + ".";
                proposed = new(communicationPolicy, call, saved, desired, command.SettingId!, Eligible,
                    speechSuggestionBinding?.Time ?? TimeProvider.System);
            }
            audit = await StartAuditAsync(SecurityAuditCategory.ProtectedOperation, "call.setting.voice-readback",
                initiator, command.SettingId!);
            Transcript = readback;
            if (proposed is null) { await SpeakExactQuestionAsync(readback, Eligible, token); }
            else
            {
                reply = await SpeakExactQuestionAsync(readback, Eligible,
                    new("confirm " + command.SettingId, "cancel " + command.SettingId), token);
            }
            if (!Eligible()) { throw new InvalidOperationException("Call setting changed during readback."); }
            await CompleteAuditAsync(audit, SecurityAuditOutcome.Succeeded, "exact-setting-readback-completed");
            audit = null;
            if (!Eligible()) { throw new InvalidOperationException("Call setting changed before review publication."); }
            proposed?.CompleteReadback();
            if (proposed is not null) { callSettingsVoiceReview = proposed; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or OperationCanceledException)
        {
            callSettingsVoiceReview = null;
            if (audit is not null) { await CompleteAuditAsync(audit, SecurityAuditOutcome.Failed, "readback-unconfirmed"); }
            ApplicationLog.Error(logger, exception, "Reviewing the exact call setting by voice");
            Transcript = "Call preference operation unconfirmed. Inspect native Calls settings; no automatic retry or replay.";
        }
        finally { callSettingsVoicePending = false; }
        if (reply is { } confirm)
        {
            await Kora.Application.Hosting.HostRequestRunner.RunAsync(RequestOrigin.ActivatedVoice,
                () => ExecuteCallSettingVoiceAsync(command with
                {
                    SettingOperation = confirm ? CallSettingOperation.Confirm : CallSettingOperation.Cancel,
                }, SecurityAuditInitiator.VoiceCommand, token));
        }
    }
}