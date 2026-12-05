namespace Kora.Core.Authorization.FileAccess;

/// <summary>A request after host resolution of the worker's path to a canonical final location.</summary>
public sealed record FileAccessRequest
{
    public FileAccessRequest(FileAccessScriptIdentity script, FileAccessLocation target,
        FileAccessTargetKind targetKind, FileAccessKind access)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(target);
        if (!Enum.IsDefined(targetKind) || !Enum.IsDefined(access)
            || targetKind == FileAccessTargetKind.File && target.Path.IsDriveRoot)
        { throw new InvalidDataException("The file-access request kind or target is invalid."); }
        Script = script;
        Target = target;
        TargetKind = targetKind;
        Access = access;
    }

    public FileAccessScriptIdentity Script { get; }
    public FileAccessLocation Target { get; }
    public FileAccessTargetKind TargetKind { get; }
    public FileAccessKind Access { get; }

    /// <summary>The exact-target scope: the file itself, or the folder and its contents.</summary>
    public FileAccessScope TargetScope => new(Target,
        TargetKind == FileAccessTargetKind.File ? FileAccessCoverage.Exact : FileAccessCoverage.Subtree);
}
