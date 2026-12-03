namespace Kora.Windows.Dependencies;

/// <summary>Content-free runtime discovery outcome and a short user-facing explanation.</summary>
public sealed record CopilotRuntimeStatus(CopilotRuntimeState State, string Message);
