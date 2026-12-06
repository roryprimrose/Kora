using Kora.Core.Authorization.FileAccess;

namespace Kora.Core.Scripts;

/// <summary>A bounded operation, not authority. The host supplies the run and script identity.</summary>
public sealed record ScriptFileRequest(ScriptFileOperation Operation, string Path,
    FileAccessTargetKind TargetKind = FileAccessTargetKind.File, string? Destination = null,
    string Content = "", bool Recurse = false, bool Force = false, bool DetectKind = false,
    string? Filter = null, bool OnlyFiles = false, bool OnlyFolders = false)
{
    public const int MaximumContentBytes = 65_536;

    public void Validate()
    {
        if (Operation is not (ScriptFileOperation.Read or ScriptFileOperation.Write or ScriptFileOperation.Append
                or ScriptFileOperation.List or ScriptFileOperation.Exists or ScriptFileOperation.Create
                or ScriptFileOperation.Delete or ScriptFileOperation.Copy or ScriptFileOperation.Move)
            || !Enum.IsDefined(TargetKind)
            || Content is null || Filter?.Length > 256
            || !FileAccessPath.TryParse(Path, out _)
            || (Operation is ScriptFileOperation.Copy or ScriptFileOperation.Move
                && !FileAccessPath.TryParse(Destination, out _))
            || (Operation is ScriptFileOperation.Read or ScriptFileOperation.Write or ScriptFileOperation.Append
                && TargetKind != FileAccessTargetKind.File)
            || (Operation == ScriptFileOperation.List && TargetKind != FileAccessTargetKind.Folder)
            || (DetectKind && Operation is not (ScriptFileOperation.Exists or ScriptFileOperation.Delete or ScriptFileOperation.Copy or ScriptFileOperation.Move))
            || (Filter is not null || OnlyFiles || OnlyFolders) && Operation != ScriptFileOperation.List
            || (Operation is not (ScriptFileOperation.Write or ScriptFileOperation.Append or ScriptFileOperation.Create) && Content.Length != 0)
            || (Operation == ScriptFileOperation.Create && TargetKind == FileAccessTargetKind.Folder && Content.Length != 0)
            || (Operation is not (ScriptFileOperation.Copy or ScriptFileOperation.Move) && Destination is not null)
            || (Operation == ScriptFileOperation.Move && (FileAccessPath.Parse(Path).IsDriveRoot || FileAccessPath.Parse(Destination!).IsDriveRoot))
            || System.Text.Encoding.UTF8.GetByteCount(Content) > MaximumContentBytes
            || (Recurse && Operation is not (ScriptFileOperation.List or ScriptFileOperation.Delete)))
        { throw new InvalidDataException("The script file request is invalid or exceeds its limit."); }
    }
}
