using Kora.Core.Context;

namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>
/// One admitted directory's immediate admitted members. Entries that admission policy deliberately excludes are only
/// counted; entries the policy would admit but that could not be opened or inspected are listed as unavailable.
/// </summary>
public sealed class InPlaceDirectoryListing
{
    public InPlaceDirectoryListing(string canonicalPath, string directoryIdentity, IEnumerable<string> directories,
        IEnumerable<LocalFileMetadata> files, IEnumerable<string> unavailableEntries, int skippedEntries, bool truncated)
    {
        LocalFilePolicy.ValidateFolderPath(canonicalPath);
        ArgumentNullException.ThrowIfNull(directories);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(unavailableEntries);
        if (string.IsNullOrWhiteSpace(directoryIdentity) || skippedEntries < 0)
        { throw new InvalidDataException("A directory listing requires a known identity and a nonnegative skipped count."); }
        var children = directories.ToList();
        var items = files.ToList();
        var unavailable = unavailableEntries.ToList();
        foreach (var entry in unavailable)
        {
            if (entry is null || !IsAdmissible(entry, directory: null))
            { throw new InvalidDataException("An unavailable entry must be a path that admission policy would accept."); }
            RequireImmediate(canonicalPath, entry);
        }
        foreach (var child in children)
        {
            LocalFilePolicy.ValidateFolderPath(child);
            RequireImmediate(canonicalPath, child);
        }
        foreach (var item in items)
        {
            if (item is null) { throw new InvalidDataException("Every listed file requires metadata."); }
            LocalFilePolicy.ValidatePath(item.CanonicalPath);
            RequireImmediate(canonicalPath, item.CanonicalPath);
            if (string.IsNullOrWhiteSpace(item.FileIdentity) || item.ByteLength < 0)
            { throw new InvalidDataException("Every listed file requires a known identity and length."); }
        }
        children.Sort(StringComparer.Ordinal);
        items.Sort((left, right) => StringComparer.Ordinal.Compare(left.CanonicalPath, right.CanonicalPath));
        CanonicalPath = canonicalPath;
        DirectoryIdentity = directoryIdentity;
        Directories = children.AsReadOnly();
        Files = items.AsReadOnly();
        unavailable.Sort(StringComparer.Ordinal);
        UnavailableEntries = unavailable.AsReadOnly();
        SkippedEntries = skippedEntries;
        Truncated = truncated;
    }

    public string CanonicalPath { get; }
    public string DirectoryIdentity { get; }
    public IReadOnlyList<string> Directories { get; }
    public IReadOnlyList<LocalFileMetadata> Files { get; }
    public IReadOnlyList<string> UnavailableEntries { get; }
    public int SkippedEntries { get; }
    public bool Truncated { get; }

    /// <summary>
    /// Whether path policy would admit an entry of the given kind. An entry of unknown kind is judged by the folder
    /// rules, because the file rules only add the extension check.
    /// </summary>
    public static bool IsAdmissible(string path, bool? directory)
    {
        try
        {
            if (directory == false) { LocalFilePolicy.ValidatePath(path); }
            else { LocalFilePolicy.ValidateFolderPath(path); }
            return true;
        }
        catch (InvalidDataException) { return false; }
    }

    private static void RequireImmediate(string parent, string path)
    {
        if (!string.Equals(path[..path.LastIndexOf('\\')], parent, StringComparison.Ordinal))
        { throw new InvalidDataException("A listed entry must be an immediate member of its directory."); }
    }
}
