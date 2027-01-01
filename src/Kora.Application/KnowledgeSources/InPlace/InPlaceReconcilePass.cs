using System.Security.Cryptography;
using Kora.Core.Context;
using Kora.Core.KnowledgeSources.InPlace;

namespace Kora.Application.KnowledgeSources.InPlace;

/// <summary>
/// Stages one reconciliation of a registered folder. Unchanged files keep their existing entries; new, changed or
/// verified files are read once and indexed. Anything not staged stops being searchable when the pass commits.
/// A replaced registered folder is never reported as a per-file issue; it fails the whole pass.
/// </summary>
internal sealed class InPlaceReconcilePass(IInPlaceKnowledgeFileSystem fileSystem, InPlaceKnowledgeLimits limits,
    InPlaceRoot root, InPlaceReconcileMode mode, Func<string, InPlaceIndexedFile?> find, Action<CancellationToken> check)
{
    private readonly List<InPlaceIndexedFile> next = [];
    private readonly List<InPlaceKnowledgeIssue> issues = [];
    private long postings;
    private int directories;
    private bool limited;
    private bool rootUnavailable;

    public IReadOnlyList<InPlaceIndexedFile> Next => next;
    public int Added { get; private set; }
    public int Updated { get; private set; }
    public int Unchanged { get; private set; }
    public int SkippedEntries { get; private set; }
    public int TotalIssues { get; private set; }
    public IReadOnlyList<InPlaceKnowledgeIssue> Issues => issues;
    public InPlaceCoverage Coverage => rootUnavailable ? InPlaceCoverage.Unavailable
        : TotalIssues == 0 ? InPlaceCoverage.Complete : InPlaceCoverage.Partial;

    public async Task RunAsync(CancellationToken token)
    {
        var pending = new Queue<(string Path, int Depth)>();
        pending.Enqueue((root.CanonicalPath, 0));
        while (!limited && pending.TryDequeue(out var directory))
        {
            check(token);
            if (++directories > limits.MaximumDirectories)
            {
                Limit(directory.Path);
                break;
            }
            var listing = await ListAsync(directory.Path, directory.Depth, token).ConfigureAwait(false);
            if (listing is null) { continue; }
            SkippedEntries += listing.SkippedEntries;
            // An entry that lost access is reported, and it drops out of the index at commit because it is not staged.
            foreach (var entry in listing.UnavailableEntries) { Issue(entry, InPlaceKnowledgeIssueKind.Unreadable); }
            if (listing.Truncated) { Issue(directory.Path, InPlaceKnowledgeIssueKind.LimitReached); }
            foreach (var child in listing.Directories)
            {
                if (directory.Depth + 1 > limits.MaximumDirectoryDepth) { Issue(child, InPlaceKnowledgeIssueKind.TooDeep); }
                else { pending.Enqueue((child, directory.Depth + 1)); }
            }
            foreach (var file in listing.Files)
            {
                check(token);
                await IndexAsync(file, token).ConfigureAwait(false);
                if (limited) { break; }
            }
        }
    }

    /// <summary>Drops staged entries that a concurrent read found changed or unavailable, so commit cannot restore them.</summary>
    public void DropSuperseded(IReadOnlySet<InPlaceIndexedFile> evicted)
    {
        for (var index = next.Count - 1; index >= 0; index--)
        {
            if (!evicted.Contains(next[index])) { continue; }
            // Only existing entries can have been evicted, and existing entries are always counted as unchanged.
            Unchanged--;
            postings -= next[index].PostingCount;
            Issue(next[index].Metadata.CanonicalPath, InPlaceKnowledgeIssueKind.ChangedDuringIndexing);
            next.RemoveAt(index);
        }
    }

    private async Task<InPlaceDirectoryListing?> ListAsync(string path, int depth, CancellationToken token)
    {
        InPlaceDirectoryListing listing;
        try { listing = await fileSystem.ListDirectoryAsync(root, path, limits.MaximumEntriesPerDirectory, token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            rootUnavailable |= depth == 0;
            Issue(path, depth == 0 ? InPlaceKnowledgeIssueKind.RootUnavailable : InPlaceKnowledgeIssueKind.DirectoryUnavailable);
            return null;
        }
        if (!string.Equals(listing.CanonicalPath, path, StringComparison.Ordinal))
        { throw new InvalidDataException("The directory listing does not describe the requested folder."); }
        if (depth == 0 && !string.Equals(listing.DirectoryIdentity, root.DirectoryIdentity, StringComparison.Ordinal))
        { throw new InPlaceRootChangedException(); }
        return listing;
    }

    private async Task IndexAsync(LocalFileMetadata file, CancellationToken token)
    {
        if (next.Count >= limits.MaximumFiles)
        {
            Limit(file.CanonicalPath);
            return;
        }
        if (file.ByteLength > InPlaceKnowledgeLimits.MaximumFileBytes)
        {
            Issue(file.CanonicalPath, InPlaceKnowledgeIssueKind.TooLarge);
            return;
        }
        var existing = find(file.CanonicalPath);
        var same = existing is not null && existing.Metadata == file;
        if (same && mode == InPlaceReconcileMode.Incremental)
        {
            Keep(existing!, () => Unchanged++);
            return;
        }
        byte[] bytes;
        try { bytes = await fileSystem.ReadFileAsync(root, file, token).ConfigureAwait(false); }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Issue(file.CanonicalPath, InPlaceKnowledgeIssueKind.Unreadable);
            return;
        }
        try
        {
            var built = InPlaceIndexedFile.Build(file, bytes, token);
            if (same && string.Equals(existing!.Digest, built.Digest, StringComparison.Ordinal)) { Keep(existing, () => Unchanged++); }
            else if (existing is null) { Keep(built, () => Added++); }
            else { Keep(built, () => Updated++); }
        }
        catch (Exception exception) when (exception is InvalidDataException or System.Text.DecoderFallbackException)
        { Issue(file.CanonicalPath, InPlaceKnowledgeIssueKind.NotText); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void Keep(InPlaceIndexedFile file, Action count)
    {
        if (postings + file.PostingCount > limits.MaximumPostings)
        {
            Limit(file.Metadata.CanonicalPath);
            return;
        }
        postings += file.PostingCount;
        next.Add(file);
        count();
    }

    private void Limit(string path)
    {
        limited = true;
        Issue(path, InPlaceKnowledgeIssueKind.LimitReached);
    }

    private void Issue(string path, InPlaceKnowledgeIssueKind kind)
    {
        TotalIssues++;
        if (issues.Count < InPlaceKnowledgeLimits.MaximumReportedIssues) { issues.Add(new(root.Relative(path), kind)); }
    }
}
