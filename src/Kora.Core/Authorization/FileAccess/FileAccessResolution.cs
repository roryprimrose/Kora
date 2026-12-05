namespace Kora.Core.Authorization.FileAccess;

/// <summary>A platform resolution of an untrusted path to its canonical final location.</summary>
public sealed record FileAccessResolution(FileAccessResolutionStatus Status, FileAccessLocation? Location = null, bool Exists = false)
{
    public static FileAccessResolution Failed(FileAccessResolutionStatus status) =>
        status == FileAccessResolutionStatus.Resolved ? throw new ArgumentOutOfRangeException(nameof(status)) : new(status);
}
