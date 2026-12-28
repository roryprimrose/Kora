using Kora.Application.Interaction;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Storage;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private ConversationCompletionVoiceNotices? completionNotices;
    private long explicitVoiceActivationRevision = -1;
    private long completionPromptRevision;
    private bool completionNoticeSpeaking;
    private sealed record NoticePresence(DateTimeOffset At, Func<bool> Foreground);
    private NoticePresence? noticePresence;

    public string CompletionNoticeDisclosure => ConversationCompletionVoiceNotices.Disclosure;
    public string SessionNoticeDisclosure => ConversationCompletionVoiceNotices.NoticeDisclosure;
    public string CompletionNoticeStatus => "Task completion voice notices for this run: "
        + (completionNotices?.Enabled == true ? "On" : "Off") + ". "
        + "Read new AI notifications aloud: " + (completionNotices?.ReadsNotifications == true ? "On" : "Off") + ". "
        + (CanEnableCompletionNotices ? "Explicit current-run voice readiness is active."
            : "Unavailable: explicitly Enable listening this run and keep an active conversation foreground; restored readiness is not sufficient.")
        + " Last speech outcome: " + (completionNotices?.Outcome.ToString() ?? "NotRequested") + ".";
    public bool CanEnableCompletionNotices => completionNotices is not null && ExplicitCompletionVoiceCurrent()
        && !IsProtectedCall && !IsSpeaking && !textToSpeech.IsSpeaking && !IsResponseInteractionPending
        && pendingPowerAction is null && foregroundRequestReview is null
        && IsSpeechOutputAvailable && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly
        && foregroundConversationTarget is { IsCurrent: true, Entry.Authority.IsActive: true };

    private bool ExplicitCompletionVoiceCurrent() => !disposed && !lifecycleAdmissionClosed && IsHostInputEligible
        && voiceOwnershipEligible() && HasVoiceConsent && IsVoiceEnabled
        && Interlocked.Read(ref explicitVoiceActivationRevision) >= 0
        && Interlocked.Read(ref explicitVoiceActivationRevision) == Interlocked.Read(ref voiceRecoveryRevision);

    public Task ChangeCompletionNoticesNativeAsync(HostId<SessionIdentity> session, HostRevision generation,
        bool enabled, Func<bool> nativeCurrent, CancellationToken token, bool readNotifications = false) =>
        ChangeCompletionNoticesAsync(session, generation, enabled, CompletionNoticeChoiceRevision,
            RequestOrigin.LocalUi, nativeCurrent, token, readNotifications);

    public long CompletionNoticeChoiceRevision => completionNotices?.Revision ?? -1;

    public Task ChangeCompletionNoticesAsync(HostId<SessionIdentity> session, HostRevision generation,
        bool enabled, long expectedRevision, RequestOrigin origin, Func<bool> nativeCurrent, CancellationToken token,
        bool readNotifications = false)
    {
        var notices = completionNotices ?? throw new InvalidOperationException("Completion voice notices are unavailable.");
        var foreground = Volatile.Read(ref foregroundConversationTarget);
        if (enabled && (!CanEnableCompletionNotices || foreground!.Entry.Authority.SessionId != session
            || foreground.Entry.Authority.Generation != generation))
        { throw new InvalidOperationException("The exact explicitly active current-run voice conversation is unavailable."); }
        var recovery = Interlocked.Read(ref explicitVoiceActivationRevision);
        var privacy = privacyObservation.Current;
        var ownership = settingsOwnershipRevision();
        var binding = Interlocked.Read(ref voiceOwnershipBindingRevision);
        var call = CallPolicyRevision;
        bool VoiceCurrent() => ExplicitCompletionVoiceCurrent()
            && recovery == Interlocked.Read(ref explicitVoiceActivationRevision)
            && privacyObservation.Current.TopologyRevision == privacy.TopologyRevision
            && settingsOwnershipRevision() == ownership
            && CallPolicyRevision == call
            && Interlocked.Read(ref voiceOwnershipBindingRevision) == binding;
        return notices.ChangeAsync(session, generation, enabled, expectedRevision, origin, VoiceCurrent, nativeCurrent, token,
            readNotifications);
    }

    public void RetireCompletionNotices() => completionNotices?.Retire();

    public void ObservePrivateSessionInput(Func<bool> foreground)
    {
        if (localEvents is not { } broker || !CanRevealPrivatePresentation || !foreground()) { return; }
        Volatile.Write(ref noticePresence, new(broker.CompletionSpeechClock.GetUtcNow(), foreground));
        completionNotices!.Revalidate();
    }

    private void OnFreshSessionNotice(FreshSessionNotice notice)
    {
        _ = PresentFreshNoticeAsync(notice);
    }

    private async Task PresentFreshNoticeAsync(FreshSessionNotice notice)
    {
        try { await TryPresentFreshNoticeAsync(notice).ConfigureAwait(false); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { SessionNoticeSpeechFailed(logger, exception.GetType().Name); }
    }

    private async Task TryPresentFreshNoticeAsync(FreshSessionNotice notice)
    {
        var interaction = Volatile.Read(ref noticePresence);
        var target = Volatile.Read(ref foregroundConversationTarget);
        // The notice handler subscribes only after its store becomes the bound session command owner.
        var workspace = sessionCommands!;
        if (disposed || completionNotices is not { ReadsNotifications: true } notices || localEvents is not { } broker
            || interaction is null || target is null || workspace.NoticeAdmission is not { } admission
            || notice.RecordedAt < interaction.At || notice.RecordedAt - interaction.At >= TimeSpan.FromSeconds(30))
        { return; }
        var revision = notices.Revision;
        var quiet = broker.RoutineQuiet;
        var schedule = quietHours?.SpeechRevision ?? 0;
        var input = voiceRecognition.Generation;
        var prompt = Interlocked.Read(ref completionPromptRevision);
        var response = Interlocked.Read(ref webResponseRevision);
        var output = EffectiveOutputDevice;
        var voice = activeSpeechVoice;
        var settings = speechConfiguration.Get().Revision;
        var volume = audioPlaybackSettings.VolumeState?.Revision;
        var rate = audioPlaybackSettings.RateState?.Revision;
        var mode = EffectiveResponseMode;
        bool Current() => !disposed && revision == notices.Revision && ReferenceEquals(workspace, sessionCommands)
            && workspace.NoticeAdmission == admission && ReferenceEquals(target, Volatile.Read(ref foregroundConversationTarget))
            && output == EffectiveOutputDevice && voice == activeSpeechVoice && settings == speechConfiguration.Get().Revision
            && mode == EffectiveResponseMode && volume == audioPlaybackSettings.VolumeState?.Revision
            && rate == audioPlaybackSettings.RateState?.Revision && CanEnterRetainedAnswerRead
            && input == voiceRecognition.Generation && prompt == Interlocked.Read(ref completionPromptRevision)
            && response == Interlocked.Read(ref webResponseRevision) && !quiet.Enabled && broker.RoutineQuiet == quiet
            && (quietHours is null || quietHours.AllowsSpeech(schedule))
            && ReferenceEquals(interaction, Volatile.Read(ref noticePresence)) && interaction.Foreground()
            && broker.CompletionSpeechClock.GetUtcNow() >= notice.RecordedAt
            && broker.CompletionSpeechClock.GetUtcNow() - interaction.At < TimeSpan.FromSeconds(30);
        if (!Current() || !CanEnableCompletionNotices || IsBusy || IsListening || voiceRecognition.IsListening
            || !voiceRecognition.IsCaptureQuiescent) { return; }
        // Never hold a model tool callback or its I/O lease until the speech device joins.
        var begin = HostActivity.CaptureContinuation(HostActivityLayer.Application, HostOperation.Presentation);
        await uiDispatcher.InvokeAsync(async () =>
        {
            using var operation = begin();
            await DeliverSessionSpeechAsync(null, notice, Current, CancellationToken.None);
            operation.Complete(HostOperationOutcome.Completed);
        }).ConfigureAwait(false);
    }

    public Task DeliverAttentionDigestAsync(SessionAttentionDigest digest, Func<bool> nativeCurrent,
        CancellationToken token) => DeliverSessionSpeechAsync(digest, null, nativeCurrent, token);

    private async Task DeliverSessionSpeechAsync(SessionAttentionDigest? digest, FreshSessionNotice? notice,
        Func<bool> nativeCurrent, CancellationToken token)
    {
        if (completionNotices is not { Enabled: true } notices || !CanEnableCompletionNotices
            || foregroundConversationTarget is not { IsCurrent: true } foreground
            || activeSpeechVoice is not { } voice || SelectedOutputDevice is not { } output
            || speechConfiguration.Get() is not { SummaryLimits: { } limits } settings
            || digest is not null && digest.Speech(limits) is null) { return; }
        var input = voiceRecognition.Generation;
        var prompt = Interlocked.Read(ref completionPromptRevision);
        var response = Interlocked.Read(ref webResponseRevision);
        var command = CommandText;
        bool Gap() => nativeCurrent() && ExplicitCompletionVoiceCurrent() && CanRevealPrivatePresentation
            && foreground.IsCurrent && ReferenceEquals(foreground, foregroundConversationTarget)
            && !IsBusy && !IsProtectedCall && !IsResponseInteractionPending && pendingPowerAction is null
            && foregroundRequestReview is null && !IsListening && !voiceRecognition.IsListening
            && voiceRecognition.IsCaptureQuiescent && voiceRecognition.Generation == input
            && promptInputVoice?.IsActive != true && composerDictation?.IsActive != true && questionVoiceReplies?.IsActive != true
            && prompt == Interlocked.Read(ref completionPromptRevision) && response == Interlocked.Read(ref webResponseRevision)
            && string.Equals(command, CommandText, StringComparison.Ordinal) && IsSpeechOutputAvailable
            && activeSpeechVoice == voice && SelectedOutputDevice == output && speechConfiguration.Get().Revision == settings.Revision
            && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly;
        if (!Gap()) { return; }
        completionNoticeSpeaking = true;
        IsSpeaking = true;
        try
        {
            if (digest is not null)
            {
                await notices.DeliverDigestAsync(digest, limits, foreground.Entry.Authority.SessionId,
                    foreground.Entry.Authority.Generation, Gap, voice, output, token);
            }
            else if (notice is not null && sessionCommands is { } workspace)
            {
                await notices.DeliverNewNoticeAsync(notice, limits, foreground.Entry.Authority.SessionId,
                    foreground.Entry.Authority.Generation, Gap, voice, output, workspace.StartNoticeSpeechAsync, token);
            }
        }
        finally
        {
            completionNoticeSpeaking = false;
            IsSpeaking = textToSpeech.IsSpeaking;
            OnPropertyChanged(nameof(CompletionNoticeStatus));
            OnPropertyChanged(nameof(CanEnableCompletionNotices));
        }
    }

    public async Task DeliverCompletionNoticesAsync(LocalEventSnapshot snapshot, Func<bool> nativeCurrent,
        CancellationToken token)
    {
        if (completionNotices is not { } notices) { return; }
        var foreground = Volatile.Read(ref foregroundConversationTarget);
        var privacy = privacyObservation.Current;
        var recovery = Interlocked.Read(ref voiceRecoveryRevision);
        var call = CallPolicyRevision;
        var response = Interlocked.Read(ref webResponseRevision);
        var prompt = Interlocked.Read(ref completionPromptRevision);
        var input = voiceRecognition.Generation;
        var command = CommandText;
        var voice = activeSpeechVoice;
        var output = SelectedOutputDevice;
        var speechSettings = speechConfiguration.Get();
        var fixedMeasure = Kora.Core.Voice.SpokenSummaryMeasure.Count(ConversationCompletionVoiceNotices.Statement);
        bool Gap() => !disposed && ExplicitCompletionVoiceCurrent() && nativeCurrent()
            && foreground is { IsCurrent: true } && ReferenceEquals(foreground, foregroundConversationTarget)
            && snapshot.Events.Any(view => view.Event.SessionId == foreground.Entry.Authority.SessionId
                && view.Event.Generation == foreground.Entry.Authority.Generation.Value)
            && !IsProtectedCall && call == CallPolicyRevision && !IsResponseInteractionPending
            && pendingPowerAction is null && foregroundRequestReview is null
            && !IsListening && !voiceRecognition.IsListening && voiceRecognition.IsCaptureQuiescent
            && promptInputVoice?.IsActive != true && composerDictation?.IsActive != true && questionVoiceReplies?.IsActive != true
            && recovery == Interlocked.Read(ref voiceRecoveryRevision) && input == voiceRecognition.Generation
            && privacyObservation.Current.TopologyRevision == privacy.TopologyRevision
            && response == Interlocked.Read(ref webResponseRevision) && prompt == Interlocked.Read(ref completionPromptRevision)
            && string.Equals(command, CommandText, StringComparison.Ordinal)
            && activeSpeechVoice == voice && SelectedOutputDevice == output && IsSpeechOutputAvailable
            && speechConfiguration.Get().Revision == speechSettings.Revision
            && speechSettings.SummaryLimits is { } limits && fixedMeasure.Fits(limits)
            && EffectiveResponseMode != Kora.Core.Voice.ResponseOutputMode.VisualOnly
            && (!IsSpeaking || completionNoticeSpeaking) && (!textToSpeech.IsSpeaking || completionNoticeSpeaking);
        var reserve = notices.Enabled && snapshot.Events.Any(view => view.Reason == LocalEventReason.Eligible
            && view.Event.Source == LocalEventSource.ConversationTask && view.Event.Type == LocalEventType.Completed)
            && !IsSpeaking && !textToSpeech.IsSpeaking && Gap();
        if (reserve) { completionNoticeSpeaking = true; IsSpeaking = true; }
        try { await notices.DeliverAsync(snapshot, () => reserve && Gap(), voice, output, token); }
        finally
        {
            if (reserve) { completionNoticeSpeaking = false; IsSpeaking = textToSpeech.IsSpeaking; }
            OnPropertyChanged(nameof(CompletionNoticeStatus));
            OnPropertyChanged(nameof(CanEnableCompletionNotices));
        }
    }

    private void CompletionNoticeHostChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
        completionNotices!.Revalidate();
}