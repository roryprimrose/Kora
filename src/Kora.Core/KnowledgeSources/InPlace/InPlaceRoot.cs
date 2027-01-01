using Kora.Core.Context;

namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>A registered folder and the native identity it had when the user registered it.</summary>
public sealed record InPlaceRoot
{
    public InPlaceRoot(string canonicalPath, string directoryIdentity)
    {
        LocalFilePolicy.ValidateFolderPath(canonicalPath);
        if (string.IsNullOrWhiteSpace(directoryIdentity))
        { throw new InvalidDataException("A registered folder requires a known identity."); }
        CanonicalPath = canonicalPath;
        DirectoryIdentity = directoryIdentity;
    }

    public string CanonicalPath { get; }
    public string DirectoryIdentity { get; }

    /// <summary>Returns the path relative to this root, or throws when <paramref name="path"/> is outside it.</summary>
    public string Relative(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.Equals(path, CanonicalPath, StringComparison.Ordinal)) { return string.Empty; }
        if (path.Length <= CanonicalPath.Length + 1 || path[CanonicalPath.Length] != '\\'
            || !path.StartsWith(CanonicalPath, StringComparison.Ordinal))
        { throw new InvalidDataException("The path is outside the registered folder."); }
        return path[(CanonicalPath.Length + 1)..];
    }
}
