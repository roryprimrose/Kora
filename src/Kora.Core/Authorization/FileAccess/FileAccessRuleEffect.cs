namespace Kora.Core.Authorization.FileAccess;

/// <summary>Allow grants access; Never persists a deny rule; Deny suppresses one identical request for the session.</summary>
public enum FileAccessRuleEffect { Allow, Never, Deny }
