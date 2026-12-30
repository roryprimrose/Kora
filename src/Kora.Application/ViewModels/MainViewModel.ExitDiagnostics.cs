namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    internal enum ExitPhase
    {
        Entry,
        BundledActions,
        SkillAuthoring,
        SettingsFeedback,
        KnowledgeSources,
        ClaudePreparation,
        ConversationAdmission,
        RetiredInputProof,
        ConversationPreparation,
        ConversationValidation,
        SubmittedWorkPreparation,
        EditorPreparation,
        BeforeWorkJoinValidation,
        SubmittedWorkJoin,
        AfterWorkJoinValidation,
        ResponseRead,
        PromptPreparation,
        AgentRun,
        NamedSkill,
        SharedSkill,
        InstructionUse,
        AfterOperationsValidation,
        CompletionNotices,
        SpeechPreparation,
        AppearancePersistence,
        PreferenceUpdate,
        PreferencePersistence,
        ApprovalPreparation,
        AuditPersistence,
        ConsentPersistence,
        OutputCatalogue,
        WebDetails,
        WebRetrieval,
        WebSummary,
        ClipboardRetirement,
        FileRetirement,
        VoiceRetirement,
        AudioJoin,
        ClipboardJoin,
        ClipboardExplanationJoin,
        FileJoin,
        SessionFilesJoin,
        FinalValidation,
        CloseDispatch,
    }

    internal enum ExitReason
    {
        None,
        NotConfirmed,
        AlreadyClosing,
        AlreadyDispatched,
        OwnerNotConfirmed,
        HostNotEligible,
        RetiredProofUnavailable,
        RetiredProofNotCurrent,
        SourceNotCurrent,
        SubmittedWorkNotCurrent,
        Disposed,
        AuditUnavailable,
        OwnershipUnavailable,
        PrivatePresentationUnavailable,
        PresentationRevisionChanged,
        SessionLocked,
        ObservedSessionLocked,
        CallRevisionChanged,
        PrivacyTopologyChanged,
        OwnershipBindingChanged,
        OwnershipRevisionChanged,
        ConversationBindingChanged,
        ValidatorBindingChanged,
        RetiredProofBindingChanged,
        ConversationOwnerNotCurrent,
        OperationCancelled,
        OperationFailed,
        ValidationFailed,
        SubmittedWorkSourceNotCurrent,
        SubmittedWorkReviewActive,
        SubmittedWorkClosed,
        SubmittedWorkUnconfirmed,
        SubmittedWorkTitleCommit,
        SubmittedWorkClearHeld,
        SubmittedWorkNotSettled,
        SubmittedWorkPrivateReview,
    }

    internal enum ExitOutcome { NotConfirmed, Cancelled, Failed, CloseDispatched }

    // Indexed by ApplicationLifecycleRefusal; each closed refusal keeps its own content-free exit reason.
    private static readonly ExitReason[] SubmittedWorkRefusals =
    [
        ExitReason.SubmittedWorkSourceNotCurrent,
        ExitReason.SubmittedWorkReviewActive,
        ExitReason.SubmittedWorkClosed,
        ExitReason.SubmittedWorkUnconfirmed,
        ExitReason.SubmittedWorkTitleCommit,
        ExitReason.SubmittedWorkClearHeld,
        ExitReason.SubmittedWorkNotSettled,
        ExitReason.SubmittedWorkPrivateReview,
    ];

    // Each exit attempt keeps its first terminal outcome, even if presenting that outcome then fails.
    private sealed class ExitAttemptEvidence
    {
        internal ExitPhase Phase { get; set; }
        internal ExitReason Reason { get; private set; } = ExitReason.NotConfirmed;
        internal ExitOutcome Outcome { get; private set; }
        internal string? ExceptionType { get; private set; }
        internal string? Status { get; private set; }
        internal Func<ExitReason> ConversationCurrent { get; set; } = static () => ExitReason.None;
        private bool terminal;

        internal void Reject(ExitReason reason, string status) =>
            Record(reason, ExitOutcome.NotConfirmed, null, status);

        internal void Fail(Exception exception, string? status = null, ExitReason reason = ExitReason.OperationFailed)
        {
            var cancelled = exception is OperationCanceledException;
            Record(cancelled ? ExitReason.OperationCancelled : reason,
                cancelled ? ExitOutcome.Cancelled : ExitOutcome.Failed, exception.GetType().Name, status);
        }

        private void Record(ExitReason reason, ExitOutcome outcome, string? exceptionType, string? status)
        {
            if (terminal) { return; }
            terminal = true;
            Reason = reason;
            Outcome = outcome;
            ExceptionType = exceptionType;
            Status = status;
        }
    }

    private void CompleteExitEvidence(ExitAttemptEvidence attempt, bool closeDispatched)
    {
        if (closeDispatched)
        {
            ExitCloseDispatched(logger, ExitPhase.CloseDispatch, ExitOutcome.CloseDispatched);
            return;
        }
        SetApplicationExitStatus(attempt.Status
            ?? "Closing stopped before the app could close. Review the current closing notice.");
        ExitNotDispatched(logger, attempt.Phase, attempt.Reason, attempt.Outcome, attempt.ExceptionType);
    }
}
