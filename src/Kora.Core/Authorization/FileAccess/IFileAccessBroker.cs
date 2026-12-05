namespace Kora.Core.Authorization.FileAccess;

/// <summary>
/// The platform seam that resolves final paths and opens handles with exactly the requested access.
/// It never decides authority; the host evaluates rules before and after every open.
/// </summary>
public interface IFileAccessBroker
{
    /// <summary>Resolves links and short names through the final path of an opened handle; Write may name a missing target.</summary>
    ValueTask<FileAccessResolution> ResolveAsync(string path, FileAccessTargetKind kind, FileAccessKind access,
        CancellationToken cancellationToken);

    /// <summary>The nearest existing folder at or above <paramref name="location"/>, for the picker start folder.</summary>
    ValueTask<FileAccessLocation?> NearestExistingFolderAsync(FileAccessLocation location, CancellationToken cancellationToken);

    ValueTask<IFileAccessHandle> OpenAsync(FileAccessLocation target, FileAccessTargetKind kind, FileAccessKind access,
        CancellationToken cancellationToken);

    /// <summary>Protected and broad locations; fails if Kora's protected locations cannot be established.</summary>
    FileAccessLocations ReadLocations();
}
