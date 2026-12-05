namespace Kora.Core.Authorization.FileAccess;

/// <summary>Each kind is requested and granted separately; Write covers create, modify and rename into the target.</summary>
public enum FileAccessKind { Read, Write, Delete }
