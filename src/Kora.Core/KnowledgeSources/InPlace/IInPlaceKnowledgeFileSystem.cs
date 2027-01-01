using Kora.Core.Context;

namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>Reads user-registered folders where they live, under the host's native source admission rules.</summary>
public interface IInPlaceKnowledgeFileSystem
{
    /// <summary>Returns the native identity of an admitted folder so it can be registered.</summary>
    Task<string> IdentifyRootAsync(string canonicalPath, CancellationToken cancellationToken);

    /// <summary>
    /// Lists at most <paramref name="maximumEntries"/> immediate members of one admitted directory at or below
    /// <paramref name="root"/> without reading file bodies, marking the listing truncated when more exist. Members that
    /// policy deliberately excludes are counted as skipped; members policy would admit but that cannot be opened or
    /// inspected are listed as unavailable, never skipped. The root must
    /// still have its registered identity in the verified handle chain. Throws <see cref="InPlaceRootChangedException"/>
    /// when it does not, <see cref="InvalidDataException"/> when the directory is not admitted and
    /// <see cref="IOException"/> when it is unavailable.
    /// </summary>
    Task<InPlaceDirectoryListing> ListDirectoryAsync(InPlaceRoot root, string canonicalPath, int maximumEntries,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads one file below <paramref name="root"/> only while the root keeps its registered identity in the verified
    /// handle chain and the file's native identity, length and last write still equal <paramref name="expected"/>.
    /// Throws <see cref="InPlaceRootChangedException"/> when the root changed, <see cref="InvalidDataException"/> when the
    /// file changed and <see cref="IOException"/> when it is unavailable. The caller owns and clears the returned bytes.
    /// </summary>
    Task<byte[]> ReadFileAsync(InPlaceRoot root, LocalFileMetadata expected, CancellationToken cancellationToken);
}
