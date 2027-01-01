namespace Kora.Core.Diagnostics;

public enum ModelDispatchStage
{
    OllamaProcessProof,
    OllamaMetadataRead,
    CopilotSdkStartupInclusive,
    CopilotStartupCheckInclusive,
    CopilotHostPolicy,
    CopilotSource,
    CopilotPermissionRead,
    CopilotAuditWrite,
    CopilotSdkSendToHandlerEntry,
    CopilotHandlerEntryToReview,
}
