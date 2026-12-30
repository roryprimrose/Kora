namespace Kora.Application.Presentation;

/// <summary>How the surface presenting a message reaches the Activity tab.</summary>
internal enum ConversationActivityRoute
{
    /// <summary>The Activity tab is shown beside the conversation.</summary>
    Shown,

    /// <summary>The small conversation view hides Activity; the user reaches it by opening the workbench.</summary>
    ThroughWorkbench,
}
