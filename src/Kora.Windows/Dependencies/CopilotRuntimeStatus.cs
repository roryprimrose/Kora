namespace Kora.Windows.Dependencies;

/// <summary>
/// Content-free runtime discovery outcome and a short user-facing explanation. <paramref name="UpdatablePath"/> is set only
/// for an older 1.x runtime at a fixed install location that was verified as signed by GitHub, Inc.
/// </summary>
public sealed record CopilotRuntimeStatus(CopilotRuntimeState State, string Message, string? UpdatablePath = null);
