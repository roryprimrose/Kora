namespace Kora.Core.Commands;

/// <summary>Existing passive native surfaces; not session or execution authority.</summary>
public enum WorkspaceSurfaceTarget
{
    /// <summary>Reserved navigation input that is not an exact command.</summary>
    Invalid,
    /// <summary>Compatibility navigation to the existing Sessions management surface.</summary>
    AllWork,
    /// <summary>The existing selected-session compact projection.</summary>
    CompactConversation,
    /// <summary>The expanded primary interaction window and its bounded session list.</summary>
    Sessions,
    /// <summary>Select an exact row from the already presented session list.</summary>
    SelectSession,
    Details,
    HideDetails,
    SessionLogs,
    SessionAudit,
    OpenNamedConversation,
    /// <summary>Choose or cancel the exact presented named-conversation page.</summary>
    NamedConversationChoice,
    /// <summary>Retired overview input; show Sessions with truthful current-request guidance.</summary>
    WaitingQuestions,
    /// <summary>Deliberately open the exact captured current-host question or permission request in another session.</summary>
    NextPendingRequest,
    /// <summary>Open an exact named observation from the foreground host-presented conversation page.</summary>
    ObservedResult,
    /// <summary>Read a bounded page from the exact selected session conversation.</summary>
    ConversationHistory,
    /// <summary>Show and focus the existing Presence settings without changing them.</summary>
    PresenceSettings,
    /// <summary>Show registered MCP metadata without inspecting endpoints or connecting.</summary>
    McpServers,
    /// <summary>Look up WorkIQ only in the registered MCP metadata.</summary>
    WorkIqMcp,
    /// <summary>Read an explicitly application-wide bounded page of committed authority audit.</summary>
    AuditHistory,
    /// <summary>Show the read-only contents of the most recent current item review; viewing is not approval.</summary>
    ReviewContents,
    /// <summary>Inspect the context submitted for the latest genuine answer on the selected conversation page.</summary>
    AnswerContext,
    /// <summary>Open Activity history without reading records.</summary>
    ActivityHistory,
    /// <summary>Read today's committed denials across the application.</summary>
    TodaysDeniedActions,
    /// <summary>Read the last hour of ordinary logs for the selected conversation.</summary>
    RecentDiagnostics,
    /// <summary>Read the Logs workbench with explicit manual defaults; voice defaults to the selected session.</summary>
    LogsHistory,
}
