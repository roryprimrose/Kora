using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private Func<Task<bool>>? conversationShutdown;
    private Func<bool>? conversationShutdownCurrent;
    private Func<Func<bool>>? retiredConversationShutdown;
    private Action? conversationShutdownReleased;
    private HostRequest? quarantinedExitRequest;
    private string? applicationExitStatus;
    private Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? submittedWorkShutdown;
    private bool voluntaryShutdownRunning;
    private ApplicationLifecycleShutdown? handoffSubmittedWork;

    public bool CanReviewApplicationExit => IsPrivacyPresentationHeld && !disposed && !auditEvidenceUnavailable
        && !lifecycleAdmissionClosed && !hostExitRequested
        && sessionController.IsCurrentSessionUnlocked()
        && privacyObservation.Current.SessionState == WindowsSessionState.Unlocked && callOwnershipEligible()
        && HostActivity.Current?.Request is { Origin: RequestOrigin.LocalUi, InvocationId: null } request
        && ReferenceEquals(request, quarantinedExitRequest);

    private void SetApplicationExitStatus(string? status)
    {
        applicationExitStatus = status;
        OnPropertyChanged(nameof(TrayInputStatus));
    }

    public void BindSubmittedWorkShutdown(
        Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? prepare,
        TimeProvider? retryTime = null)
    {
        submittedWorkShutdown = prepare;
        exitRetryTime = retryTime ?? TimeProvider.System;
    }

    private static readonly TimeSpan ExitRetryFirstDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ExitRetryLongestDelay = TimeSpan.FromSeconds(5);
    // After this long without an accepted stop, Exit closes and host shutdown cancels and joins the remaining work.
    private static readonly TimeSpan ExitStopFallbackAfter = TimeSpan.FromSeconds(10);
    private TimeProvider exitRetryTime = TimeProvider.System;

    // Holds Exit's current stop attempt; the admission hold stays until close even after the review window lapses.
    private sealed class ExitSubmittedWork(long stopStarted) : IDisposable
    {
        internal ApplicationLifecycleShutdown? Attempt { get; set; }
        internal bool Joined { get; set; }
        // No stop was accepted; nothing was joined here, so host shutdown owns cancelling and joining the work.
        internal bool HostShutdownOwnsWork { get; set; }
        // Exit started while conversations are hidden may close only past retired input and empty work.
        internal bool Quarantined { get; init; }
        // Exit stopped without closing; a late attempt can no longer accept a stop.
        internal bool Refused { get; set; }
        internal bool Admitted => !HostShutdownOwnsWork && !Refused;
        // Monotonic timestamp of Exit's stop work; later attempts and retries never move the limit.
        internal long StopStarted { get; } = stopStarted;
        internal int Attempts { get; set; }
        public void Dispose() => Attempt?.Dispose();
    }

    // Explicit Exit keeps preparing its stop until requests can be stopped or the time limit passes.
    // Loss of the exit request's own authority, or hidden work it may not control, ends it without closing.
    private async Task<bool> PrepareExitSubmittedWorkAsync(ExitSubmittedWork work, Func<bool> current, ExitAttemptEvidence evidence)
    {
        evidence.Phase = ExitPhase.SubmittedWorkPreparation;
        var prepare = submittedWorkShutdown;
        if (prepare is null)
        {
            work.Attempt = new(current, () => Task.CompletedTask, () => { });
            return true;
        }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        var delay = ExitRetryFirstDelay;
        while (true)
        {
            if (!ExitAuthorityCurrent(prepare, evidence)) { return false; }
            string? failure = null;
            try
            {
                // Once Exit has refused or host shutdown owns the work, a late attempt can no longer accept a stop.
                var preparing = prepare(ApplicationLifecycleOperation.Exit, origin,
                    () => work.Admitted && ReferenceEquals(submittedWorkShutdown, prepare) && current());
                if (!preparing.IsCompleted && !await CompletesBeforeExitStopLimitAsync(work, preparing))
                {
                    if (work.Quarantined) { return RefuseQuarantinedExitStop(work, evidence, ExitPhase.SubmittedWorkPreparation, preparing); }
                    HandExitStopToHostShutdown(work, ExitPhase.SubmittedWorkPreparation, preparing);
                    return true;
                }
                var prepared = await preparing;
                if (prepared is not null)
                {
                    work.Attempt = prepared;
                    return true;
                }
                if (work.Quarantined) { return RefuseExitStop(work, evidence, null); }
            }
            catch (ApplicationLifecycleRefusedException refused) when (refused.Reason == ApplicationLifecycleRefusal.PrivateReviewRequired)
            {
                return RefuseExitStop(work, evidence, refused);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (work.Quarantined) { return RefuseExitStop(work, evidence, exception); }
                failure = exception.GetType().Name;
            }
            if (!await RetryExitStopAsync(work, ExitPhase.SubmittedWorkPreparation, failure, delay)) { return true; }
            delay = Min(delay * 2, ExitRetryLongestDelay);
        }
    }

    // Exit refused before any stop was accepted, so nothing was stopped and no failure leads host shutdown to stop hidden work.
    private bool RefuseExitStop(ExitSubmittedWork work, ExitAttemptEvidence evidence, Exception? failure)
    {
        work.Refused = true;
        if (failure is null or ApplicationLifecycleRefusedException { Reason: ApplicationLifecycleRefusal.PrivateReviewRequired })
        {
            const string detail = "The requests review did not confirm that closing can continue. Review the current closing notice.";
            evidence.Reject(failure is null ? ExitReason.OwnerNotConfirmed : ExitReason.SubmittedWorkPrivateReview, detail);
            ShowInformation($"{AssistantName} didn't close.", detail);
        }
        else
        {
            evidence.Fail(failure, reason: failure is ApplicationLifecycleRefusedException refused
                ? SubmittedWorkRefusals[(int)refused.Reason] : ExitReason.OperationFailed);
            ReportApplicationShutdownFailure(failure);
        }
        return false;
    }

    // A hidden-conversation attempt still running at the limit is refused; it only releases what it holds when it ends.
    private bool RefuseQuarantinedExitStop(ExitSubmittedWork work, ExitAttemptEvidence evidence, ExitPhase phase, Task late)
    {
        ExitStopAttemptOutlastedLimit(logger, phase, work.Attempts + 1);
        var refused = RefuseExitStop(work, evidence, null);
        _ = ObserveLateExitStopAsync(late);
        return refused;
    }

    // Returns false once the time limit has passed and host shutdown takes over the remaining work.
    private async Task<bool> RetryExitStopAsync(ExitSubmittedWork work, ExitPhase phase, string? failure, TimeSpan delay)
    {
        var attempt = ++work.Attempts;
        var remaining = ExitStopTimeLeft(work);
        if (remaining > TimeSpan.Zero)
        {
            // Retries are logged at attempts 1, 2, 4, 8… so a long wait stays visible without one entry per retry.
            if ((attempt & (attempt - 1)) == 0) { ExitSubmittedWorkRetrying(logger, phase, attempt, failure); }
            SetApplicationExitStatus("Closing: waiting for current requests to stop.");
            await Task.Delay(Min(delay, remaining), exitRetryTime);
            if (ExitStopTimeLeft(work) > TimeSpan.Zero) { return true; }
        }
        work.HostShutdownOwnsWork = true;
        ExitClosingThroughHostShutdown(logger, phase, attempt, failure);
        return false;
    }

    private TimeSpan ExitStopTimeLeft(ExitSubmittedWork work) =>
        ExitStopFallbackAfter - exitRetryTime.GetElapsedTime(work.StopStarted);

    private async Task<bool> CompletesBeforeExitStopLimitAsync(ExitSubmittedWork work, Task attempt)
    {
        var remaining = ExitStopTimeLeft(work);
        if (remaining <= TimeSpan.Zero) { return false; }
        using var limit = new CancellationTokenSource();
        var expired = Task.Delay(remaining, exitRetryTime, limit.Token);
#pragma warning disable VSTHRD003 // The host-owned stop attempt is only raced against the limit here, never blocked on.
        var first = await Task.WhenAny(attempt, expired);
#pragma warning restore VSTHRD003
        await limit.CancelAsync();
        return ReferenceEquals(first, attempt);
    }

    // A stop attempt still running at the limit is left to finish on its own; host shutdown cancels and joins the work.
    private void HandExitStopToHostShutdown(ExitSubmittedWork work, ExitPhase phase, Task late)
    {
        work.HostShutdownOwnsWork = true;
        ExitStopAttemptOutlastedLimit(logger, phase, work.Attempts + 1);
        _ = ObserveLateExitStopAsync(late);
    }

    // A preparation that finishes after the limit only releases what it holds; its failure is recorded, never rethrown.
    private async Task ObserveLateExitStopAsync(Task late)
    {
        try
        {
#pragma warning disable VSTHRD003 // The host-owned late attempt is observed asynchronously so its hold is released after close.
            await late;
#pragma warning restore VSTHRD003
            if (late is Task<ApplicationLifecycleShutdown?> { Result: { } prepared }) { prepared.Dispose(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ExitLateStopAttemptFailed(logger, exception.GetType().Name);
        }
    }

    // A failed stop releases its review and prepares again, so whatever is still running is stopped by the next attempt.
    private async Task<bool> JoinExitSubmittedWorkAsync(ExitSubmittedWork work, Func<bool> current, ExitAttemptEvidence evidence)
    {
        var delay = ExitRetryFirstDelay;
        while (!work.HostShutdownOwnsWork)
        {
            evidence.Phase = ExitPhase.SubmittedWorkJoin;
            string? failure = null;
            var stopping = work.Attempt!;
            try
            {
                // A review that lapsed before its stop is prepared again instead of being joined.
                if (stopping.IsCurrent)
                {
                    var joining = stopping.StopAndJoinAsync();
                    // A stop that may already be cancelling work is joined without a limit so its resources are released.
                    if (!joining.IsCompleted && !stopping.StopAccepted
                        && !await CompletesBeforeExitStopLimitAsync(work, joining) && !stopping.StopAccepted)
                    {
                        if (work.Quarantined) { return RefuseQuarantinedExitStop(work, evidence, ExitPhase.SubmittedWorkJoin, joining); }
                        HandExitStopToHostShutdown(work, ExitPhase.SubmittedWorkJoin, joining);
                        return true;
                    }
                    await joining;
                    work.Joined = true;
                    return true;
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (work.Quarantined) { return RefuseExitStop(work, evidence, exception); }
                failure = exception.GetType().Name;
            }
            if (work.Quarantined) { return RefuseExitStop(work, evidence, null); }
            stopping.Dispose();
            work.Attempt = null;
            if (!await RetryExitStopAsync(work, ExitPhase.SubmittedWorkJoin, failure, delay)) { return true; }
            delay = Min(delay * 2, ExitRetryLongestDelay);
            if (!await PrepareExitSubmittedWorkAsync(work, current, evidence)) { return false; }
        }
        return true;
    }

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;

    // The conversation check that runs first covers the same exit authority as the prepared stop's own check.
    private bool ExitAuthorityCurrent(
        Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>> prepare,
        ExitAttemptEvidence evidence)
    {
        if (!RequireConversationShutdownCurrent(evidence.ConversationCurrent, evidence)) { return false; }
        if (ReferenceEquals(submittedWorkShutdown, prepare)) { return true; }
        const string detail = "Closing stopped because the app's request controls were replaced while it was closing. Choose Exit again.";
        evidence.Reject(ExitReason.SubmittedWorkNotCurrent, detail);
        ShowFailure($"{AssistantName} didn't close.", detail);
        return false;
    }

    private async Task<ApplicationLifecycleShutdown?> PrepareSubmittedWorkShutdown(ApplicationLifecycleOperation operation, Func<bool> current)
    {
        var prepare = submittedWorkShutdown;
        if (prepare is null) { return new(current, () => Task.CompletedTask, () => { }); }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        try
        {
            var attempt = await prepare(operation, origin, () => ReferenceEquals(submittedWorkShutdown, prepare) && current());
            if (attempt is null)
            { ShowInformation($"{AssistantName} didn't close.", "You chose to keep your requests running, so nothing was closed."); }
            return attempt;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception);
            return null;
        }
    }

    private async Task<bool> JoinSubmittedWorkShutdown(ApplicationLifecycleShutdown attempt)
    {
        try
        {
            await attempt.StopAndJoinAsync();
            if (!attempt.IsCurrent) { throw new InvalidOperationException("Original source authority changed during resource joins."); }
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception);
            return false;
        }
    }

    // Restart and debug handoff report these; explicit Exit retries instead of refusing.
    private void ReportApplicationShutdownFailure(Exception exception)
    {
        var detail = exception is ApplicationLifecycleRefusedException refusal
            ? SubmittedWorkRefusalDetail(refusal.Reason)
            : "It couldn't stop its current requests and confirm they ended, so it stayed open. Check the requests in Sessions, then try again. Choosing Exit stops current requests and closes.";
        ApplicationLog.Error(logger, exception, "Joining reviewed submitted work before voluntary shutdown");
        ShowFailure($"{AssistantName} didn't close.", detail);
    }

    private static string SubmittedWorkRefusalDetail(ApplicationLifecycleRefusal reason) => reason switch
    {
        ApplicationLifecycleRefusal.ReviewActive =>
            "Another review of running requests is still open, so it stayed open. Finish or cancel that review, then try again.",
        ApplicationLifecycleRefusal.TitleCommitRunning or ApplicationLifecycleRefusal.ClearHeld
            or ApplicationLifecycleRefusal.SubmissionNotSettled =>
            "A request was still starting, finishing or being marked done, so it stayed open. Wait for it to finish, then try again.",
        ApplicationLifecycleRefusal.PrivateReviewRequired =>
            "Requests are still running and can't be reviewed while your conversations are hidden, so it stayed open. Show your conversations, then try again.",
        ApplicationLifecycleRefusal.UnconfirmedEarlierWork =>
            "An earlier request's outcome is still unconfirmed, so it stayed open. Check that request in Sessions, or choose Exit, which stops current requests and closes.",
        _ => "Your conversations changed while it was closing, so it stayed open. Try again.",
    };

    public void BindConversationShutdown(Func<Task<bool>>? shutdown, Func<bool>? current = null,
        Func<Func<bool>>? retired = null, Action? released = null)
    {
        conversationShutdown = shutdown;
        conversationShutdownCurrent = current;
        retiredConversationShutdown = retired;
        conversationShutdownReleased = released;
    }

    // Lets the conversation owner resume work it held for shutdown once the application keeps running.
    private void EndVoluntaryShutdown()
    {
        voluntaryShutdownRunning = false;
        if (!hostExitRequested && !lifecycleAdmissionClosed)
        { resumeProviderCatalogue(); conversationShutdownReleased?.Invoke(); }
    }

    private async Task<Func<bool>?> PrepareConversationShutdown(ExitAttemptEvidence? evidence = null)
    {
        try
        {
            if (evidence is not null) { evidence.Phase = ExitPhase.SettingsFeedback; }
            await JoinNativeSettingsFeedbackOperationsAsync();
            if (evidence is not null) { evidence.Phase = ExitPhase.KnowledgeSources; }
            await JoinKnowledgeSourcesAsync();
            if (evidence is not null) { evidence.Phase = ExitPhase.ClaudePreparation; }
            if (!await claudeShutdown())
            {
                const string detail = "Claude hasn't finished its sign-in or request. Wait for its outcome before closing the app again.";
                evidence?.Reject(ExitReason.OwnerNotConfirmed, detail);
                ShowFailure($"{AssistantName} didn't close.", detail);
                return null;
            }
            if (evidence is not null) { evidence.Phase = ExitPhase.ConversationAdmission; }
            var shutdown = conversationShutdown;
            if (shutdown is null) { return static () => true; }
            var validation = conversationShutdownCurrent;
            var retired = retiredConversationShutdown;
            var heldExit = evidence is not null && CanReviewApplicationExit;
            var presentation = Interlocked.Read(ref privatePresentationRevision);
            var call = CallPolicyRevision;
            var privacy = privacyObservation.Current.TopologyRevision;
            var binding = Interlocked.Read(ref settingsOwnershipBindingRevision);
            var owner = settingsOwnershipRevision();
            ExitReason CurrentReason()
            {
                if (disposed) { return ExitReason.Disposed; }
                if (auditEvidenceUnavailable) { return ExitReason.AuditUnavailable; }
                if (!callOwnershipEligible()) { return ExitReason.OwnershipUnavailable; }
                if (IsPrivacyPresentationHeld)
                {
                    if (!heldExit) { return ExitReason.PrivatePresentationUnavailable; }
                    if (presentation != Interlocked.Read(ref privatePresentationRevision))
                    { return ExitReason.PresentationRevisionChanged; }
                }
                if (!sessionController.IsCurrentSessionUnlocked()) { return ExitReason.SessionLocked; }
                if (privacyObservation.Current.SessionState != WindowsSessionState.Unlocked)
                { return ExitReason.ObservedSessionLocked; }
                if (CallPolicyRevision != call) { return ExitReason.CallRevisionChanged; }
                if (privacyObservation.Current.TopologyRevision != privacy) { return ExitReason.PrivacyTopologyChanged; }
                if (Interlocked.Read(ref settingsOwnershipBindingRevision) != binding)
                { return ExitReason.OwnershipBindingChanged; }
                if (settingsOwnershipRevision() != owner) { return ExitReason.OwnershipRevisionChanged; }
                if (!ReferenceEquals(conversationShutdown, shutdown)) { return ExitReason.ConversationBindingChanged; }
                if (!ReferenceEquals(conversationShutdownCurrent, validation)) { return ExitReason.ValidatorBindingChanged; }
                if (heldExit)
                {
                    if (!ReferenceEquals(retiredConversationShutdown, retired)) { return ExitReason.RetiredProofBindingChanged; }
                }
                else if (validation?.Invoke() == false) { return ExitReason.ConversationOwnerNotCurrent; }
                return ExitReason.None;
            }
            bool Current() => CurrentReason() == ExitReason.None;
            if (heldExit)
            {
                var exitEvidence = evidence!;
                exitEvidence.Phase = ExitPhase.RetiredInputProof;
                if (retired is null)
                {
                    const string detail = "It couldn't check unsent messages while your conversations are hidden. Show your conversations before closing again.";
                    exitEvidence.Reject(ExitReason.RetiredProofUnavailable, detail);
                    ShowInformation($"{AssistantName} didn't close.", detail);
                    return null;
                }
                var empty = retired();
                ExitReason RetiredReason()
                {
                    var reason = CurrentReason();
                    if (reason != ExitReason.None) { return reason; }
                    return empty() ? ExitReason.None : ExitReason.RetiredProofNotCurrent;
                }
                bool RetiredCurrent() => RetiredReason() == ExitReason.None;
                exitEvidence.ConversationCurrent = RetiredReason;
                return RequireConversationShutdownCurrent(RetiredReason, exitEvidence) ? RetiredCurrent : null;
            }
            if (!IsCallMutationHostEligible)
            {
                const string detail = "Closing stopped because access to this app is unavailable. Use the unlocked window that owns it.";
                evidence?.Reject(ExitReason.HostNotEligible, detail);
                ShowInformation($"{AssistantName} didn't close.",
                    evidence is null ? "It stayed open so a message you haven't sent isn't lost." : detail);
                return null;
            }
            if (evidence is not null) { evidence.Phase = ExitPhase.ConversationPreparation; }
            if (!await shutdown())
            {
                const string detail = "Closing stopped while checking your conversations. Review the current closing notice.";
                evidence?.Reject(ExitReason.OwnerNotConfirmed, detail);
                ShowInformation($"{AssistantName} didn't close.",
                    evidence is null ? "It stayed open so a message you haven't sent isn't lost." : detail);
                return null;
            }
            if (evidence is not null) { evidence.Phase = ExitPhase.ConversationValidation; }
            if (evidence is not null) { evidence.ConversationCurrent = CurrentReason; }
            return RequireConversationShutdownCurrent(CurrentReason, evidence) ? Current : null;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            const string detail = "It couldn't check your conversations for unsent messages. Check the conversations in Sessions before closing again.";
            evidence?.Fail(exception, detail);
            ApplicationLog.Error(logger, exception, "Reviewing unsent input before voluntary shutdown");
            ShowFailure($"{AssistantName} didn't close.", detail);
            return null;
        }
    }

    private bool RequireConversationShutdownCurrent(Func<bool> current) =>
        RequireConversationShutdownCurrent(() => current() ? ExitReason.None : ExitReason.SourceNotCurrent, null);

    private bool RequireConversationShutdownCurrent(Func<ExitReason> current, ExitAttemptEvidence? evidence)
    {
        const string detail = "Closing stopped because the conversation or app access checks could not be confirmed. Review the current closing notice.";
        try
        {
            var reason = current();
            if (reason == ExitReason.None) { return true; }
            evidence?.Reject(reason, detail);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            evidence?.Fail(exception, detail, ExitReason.ValidationFailed);
            ApplicationLog.Error(logger, exception, "Revalidating unsent input before voluntary shutdown");
        }
        ShowFailure($"{AssistantName} didn't close.", evidence is null
            ? "A conversation changed while the app was closing. Check it in Sessions before closing again." : detail);
        return false;
    }

    private async Task CloseVoluntaryOperationsAsync(ExitAttemptEvidence? evidence = null)
    {
        if (evidence is not null) { evidence.Phase = ExitPhase.SettingsFeedback; }
        await JoinNativeSettingsFeedbackOperationsAsync();
        if (evidence is not null) { evidence.Phase = ExitPhase.ResponseRead; }
        await CloseResponseReadProposal();
        if (evidence is not null) { evidence.Phase = ExitPhase.PromptPreparation; }
        await ClosePromptPreparation();
        if (evidence is not null) { evidence.Phase = ExitPhase.AgentRun; }
        await CloseAgentRun();
        if (evidence is not null) { evidence.Phase = ExitPhase.NamedSkill; }
        await CloseNamedSkillUse();
        if (evidence is not null) { evidence.Phase = ExitPhase.SharedSkill; }
        await CloseSharedSkillUse();
        if (evidence is not null) { evidence.Phase = ExitPhase.InstructionUse; }
        await CloseInstructionUse();
    }

    private async Task JoinVoluntaryPreparationAsync(ExitAttemptEvidence? evidence = null)
    {
        if (evidence is not null) { evidence.Phase = ExitPhase.CompletionNotices; }
        if (completionNotices is not null) { await completionNotices.RetireAndJoinAsync(); }
        if (evidence is not null) { evidence.Phase = ExitPhase.SpeechPreparation; }
        speechPreparation?.Request(null);
        if (speechPreparation is not null) { await speechPreparation.WaitForQuiescenceAsync(); }
#pragma warning disable VSTHRD003 // Joins existing owned persistence and output preparation, never starting replacement work.
        if (evidence is not null) { evidence.Phase = ExitPhase.AppearancePersistence; }
        await AppearanceUpdate;
        if (evidence is not null) { evidence.Phase = ExitPhase.PreferenceUpdate; }
        await PreferenceUpdate;
        if (evidence is not null) { evidence.Phase = ExitPhase.PreferencePersistence; }
        await preferencePersistence;
        if (evidence is not null) { evidence.Phase = ExitPhase.ApprovalPreparation; }
        await ApprovalPreparation;
        if (evidence is not null) { evidence.Phase = ExitPhase.AuditPersistence; }
        await AuditPersistence;
        if (evidence is not null) { evidence.Phase = ExitPhase.ConsentPersistence; }
        await consentPersistence;
        if (evidence is not null) { evidence.Phase = ExitPhase.OutputCatalogue; }
        await outputCatalog.WaitForQuiescenceAsync();
#pragma warning restore VSTHRD003
    }

    private async Task JoinVolatileContextAsync(ExitAttemptEvidence? evidence = null)
    {
        if (evidence is not null) { evidence.Phase = ExitPhase.ClipboardJoin; }
        await clipboardPreview.WaitForQuiescenceAsync();
        if (evidence is not null) { evidence.Phase = ExitPhase.ClipboardExplanationJoin; }
        if (clipboardExplanation is not null) { await clipboardExplanation.WaitForQuiescenceAsync(); }
        if (evidence is not null) { evidence.Phase = ExitPhase.FileJoin; }
        if (filePreview is not null) { await filePreview.WaitForQuiescenceAsync(); }
        if (evidence is not null) { evidence.Phase = ExitPhase.SessionFilesJoin; }
        if (sessionFiles is not null) { await sessionFiles.WaitForQuiescence(); }
    }
}