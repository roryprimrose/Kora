namespace Kora.Core.Authorization.FileAccess;

/// <summary>One answer to one card. Deny ignores the scope choice: it suppresses only the identical request.</summary>
public sealed record FileAccessAnswer(FileAccessDecision Decision, FileAccessScopeChoice Choice, FileAccessLocation? OtherFolder = null);
