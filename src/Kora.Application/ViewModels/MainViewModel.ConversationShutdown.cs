using Kora.Application.Diagnostics;
using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Platform;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private const string RecoveryExitInputUnavailable =
        "Closing stopped because recovery input ownership could not be verified. No hidden input was discarded.";
    private Func<Task<bool>>? conversationShutdown;
    private Func<bool>? conversationShutdownCurrent;
    private Func<Func<bool>>? retiredConversationShutdown;
    private Action? conversationShutdownReleased;
    private HostRequest? quarantinedExitRequest;
    private string? applicationExitStatus;
    private Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? submittedWorkShutdown;
    private bool voluntaryShutdownRunning;
    private ApplicationLifecycleShutdown? handoffSubmittedWork;

    public bool CanReviewApplicationExit => (IsPrivacyPresentationHeld || IsStartupRecoveryHeld) && !disposed && !auditEvidenceUnavailable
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
        Func<ApplicationLifecycleOperation, RequestOrigin, Func<bool>, Task<ApplicationLifecycleShutdown?>>? prepare) =>
        submittedWorkShutdown = prepare;

    private async Task<ApplicationLifecycleShutdown?> PrepareSubmittedWorkShutdown(ApplicationLifecycleOperation operation, Func<bool> current,
        ExitAttemptEvidence? evidence = null)
    {
        if (evidence is not null) { evidence.Phase = ExitPhase.SubmittedWorkPreparation; }
        var prepare = submittedWorkShutdown;
        if (prepare is null) { return new(current, () => Task.CompletedTask, () => { }); }
        var origin = HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi;
        try
        {
            var attempt = await prepare(operation, origin, () => ReferenceEquals(submittedWorkShutdown, prepare) && current());
            if (attempt is null)
            {
                var detail = evidence is null ? "You chose to keep your requests running, so nothing was closed."
                    : "The requests review did not confirm that closing can continue. Review the current closing notice.";
                RejectConversationShutdownOwner(evidence, detail);
            }
            return attempt;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception, evidence);
            return null;
        }
    }

    private async Task<bool> JoinSubmittedWorkShutdown(ApplicationLifecycleShutdown attempt, ExitAttemptEvidence? evidence = null)
    {
        if (evidence is not null) { evidence.Phase = ExitPhase.SubmittedWorkJoin; }
        try
        {
            await attempt.StopAndJoinAsync();
            if (evidence is not null) { evidence.Phase = ExitPhase.AfterWorkJoinValidation; }
            if (!attempt.IsCurrent)
            {
                evidence?.Reject(ExitReason.SubmittedWorkNotCurrent,
                    "Closing stopped because the submitted-work checks are no longer current. Review the current closing notice.");
                throw new InvalidOperationException("Original source authority changed during resource joins.");
            }
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportApplicationShutdownFailure(exception, evidence);
            return false;
        }
    }

    private void ReportApplicationShutdownFailure(Exception exception, ExitAttemptEvidence? evidence = null)
    {
        const string detail = "It couldn't confirm that all requests have stopped, so the app stayed open. Check request outcomes in Sessions before closing again.";
        evidence?.Fail(exception, detail);
        ApplicationLog.Error(logger, exception, "Joining reviewed submitted work before voluntary shutdown");
        ShowFailure($"{AssistantName} didn't close.", detail);
    }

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

    private void RejectConversationShutdownOwner(ExitAttemptEvidence? evidence, string detail)
    {
        evidence?.Reject(ExitReason.OwnerNotConfirmed, detail);
        ShowInformation($"{AssistantName} didn't close.", detail);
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
            if (shutdown is null)
            {
                if (!IsStartupRecoveryHeld) { return static () => true; }
                RejectConversationShutdownOwner(evidence, RecoveryExitInputUnavailable);
                return null;
            }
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
                    var detail = IsStartupRecoveryHeld ? RecoveryExitInputUnavailable
                        : "It couldn't check unsent messages while your conversations are hidden. Show your conversations before closing again.";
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