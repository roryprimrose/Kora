namespace Kora.Windows.Dependencies;

/// <summary>Result of discovering the installed Copilot runtime; nothing is executed during discovery.</summary>
public enum CopilotRuntimeState
{
    Ready,
    NotInstalled,
    Untrusted,
    Unsupported,
}
