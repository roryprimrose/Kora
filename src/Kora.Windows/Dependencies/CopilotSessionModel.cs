namespace Kora.Windows.Dependencies;

/// <summary>The session's model and its active context tier wire value; a null tier means no explicit tier is active.</summary>
internal sealed record CopilotSessionModel(string? ModelId, string? ContextTier);
