namespace Kora.Core.Dependencies;

public enum ModelTurnReason
{
    None,
    HostContextRequired,
    HostAdmissionClosed,
    SessionNotAdmitted,
    ContextMissing,
    ContextExpired,
    ContextMismatch,
    EnvelopeLimitExceeded,
    UnregisteredModel,
    QualificationPending,
    EgressNotAdmitted,
    TurnAlreadyUsed,
    CallerCancelled,
    DeadlineExceeded,
    ProviderOutcome,
    InvalidProviderResponse,
    ProviderBusy,
    InvalidPolicy,
    PolicyChanged,
    OriginalUserRequired,
    HandoffNotPermitted,
    InvalidHandoffReason,
    HandoffReviewRequired,
    HandoffReviewStale,
    LocalEvidenceNotDisclosable,
    GenerationNotEnabled,
    HostInterrupted,
    ToolLoopBudgetExceeded,
    ToolResultRejected,
    ToolUseNotPermitted,
    /// <summary>The account bound to the saved model is not currently available.</summary>
    SavedAccountUnavailable,
    /// <summary>The selected service requires sign-in before use.</summary>
    ProviderSignInRequired,
    /// <summary>The selected model's catalogue is unavailable.</summary>
    ProviderCatalogueUnavailable,
    /// <summary>The selected model's catalogue observation has expired.</summary>
    ProviderCatalogueExpired,
    /// <summary>The model or catalogue no longer matches the saved binding.</summary>
    SavedModelChanged,
    /// <summary>The selected reasoning or context option is no longer offered.</summary>
    SavedOptionUnavailable,
    /// <summary>Execution for the selected service is disabled.</summary>
    ProviderDisabled,
    /// <summary>The Copilot runtime could not open the session before submitting any prompt.</summary>
    CopilotSessionUnavailable,
}
