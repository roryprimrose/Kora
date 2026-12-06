namespace Kora.Core.Dependencies;

/// <summary>The host-owned tool policy captured for one complete turn, never selected by provider output.</summary>
public enum ModelToolMode
{
    /// <summary>Only the existing bounded read-only catalogue may be invoked through host admission.</summary>
    ReadOnly,

    /// <summary>No tool declarations, calls, results or dispatch are admitted.</summary>
    None,

    /// <summary>One explicitly approved public page, returned only to the original local model turn.</summary>
    LocalWebPage,

    /// <summary>Only the exact reviewed dynamic tool; retrieved data stays in the original local model turn.</summary>
    McpReadOnly,

    /// <summary>Only a separately reviewed bounded Active-session metadata page in the original local turn.</summary>
    SessionDiscovery,

    /// <summary>Only the frozen reviewed customization metadata selection in the original local turn.</summary>
    CustomizationDiscovery,

    /// <summary>One explicitly selected hosted question and canonical answer, without observation tools or sources.</summary>
    HostedClarification,

    // 7 was the retired settings-question discovery mode; later values keep their serialized numbers.

    /// <summary>Explicit original local AI-service settings request; observations, refresh and inert proposals only.</summary>
    ProviderSettings = 8,

    /// <summary>Explicit local application maintenance, with native approval before exact installer startup.</summary>
    ApplicationMaintenance = 9,

    SessionMetadata = 10,

    /// <summary>Original interactive conversations may observe and request native settings navigation.</summary>
    InteractiveConversation = 11,
}
