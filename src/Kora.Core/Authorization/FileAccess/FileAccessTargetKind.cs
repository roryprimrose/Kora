namespace Kora.Core.Authorization.FileAccess;

/// <summary>Required on every request because a write target may not exist yet.</summary>
public enum FileAccessTargetKind { File, Folder }
