using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.KnowledgeSources.InPlace;
using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.Context;

public sealed partial class WindowsLocalFileInspector : IInPlaceKnowledgeFileSystem
{
    public Task<string> IdentifyRootAsync(string canonicalPath, CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            var handles = OpenVerifiedHandles(canonicalPath, file: false, cancellationToken);
            try { return DirectoryIdentity(handles[^1], canonicalPath); }
            finally { Dispose(handles); }
        }, cancellationToken);

    public Task<InPlaceDirectoryListing> ListDirectoryAsync(InPlaceRoot root, string canonicalPath, int maximumEntries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumEntries);
        root.Relative(canonicalPath);
        return Task.Run(() => ListDirectory(root, canonicalPath, maximumEntries, cancellationToken), cancellationToken);
    }

    public async Task<byte[]> ReadFileAsync(InPlaceRoot root, LocalFileMetadata expected, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(expected);
        if (root.Relative(expected.CanonicalPath).Length == 0)
        { throw new InvalidDataException("A registered folder is not a file."); }
        using var selection = await Task.Run(() => InspectBelow(root, expected.CanonicalPath, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (selection.Metadata != expected)
        { throw new InvalidDataException("The original file changed since it was listed."); }
        // The selection holds the verified chain, including the registered folder's handle, for the whole read.
        return await selection.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    private Selection InspectBelow(InPlaceRoot root, string path, CancellationToken token)
    {
        var handles = OpenVerifiedHandles(path, file: true, token);
        try
        {
            RequireRoot(handles, root);
            var selected = new Selection(handles, path, 0);
            handles = [];
            if (selected.Metadata.ByteLength > LocalFilePolicy.MaximumBytes)
            {
                selected.Dispose();
                throw new InvalidDataException("The original file exceeds 256 KiB.");
            }
            return selected;
        }
        finally { Dispose(handles); }
    }

    private InPlaceDirectoryListing ListDirectory(InPlaceRoot root, string path, int maximumEntries, CancellationToken token)
    {
        using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
        activity.Complete(HostOperationOutcome.Failed);
        var handles = OpenVerifiedHandles(path, file: false, token);
        try
        {
            RequireRoot(handles, root);
            var identity = DirectoryIdentity(handles[^1], path);
            var directories = new List<string>();
            var files = new List<LocalFileMetadata>();
            var unavailable = new List<string>();
            var skipped = 0;
            var truncated = false;
            var seen = 0;
            foreach (var entry in Directory.EnumerateFileSystemEntries(path, "*", SearchOption.TopDirectoryOnly))
            {
                token.ThrowIfCancellationRequested();
                if (++seen > maximumEntries)
                {
                    truncated = true;
                    break;
                }
                switch (TryAdmit(entry, token))
                {
                    case null: skipped++; break;
                    case { Unavailable: true }: unavailable.Add(entry); break;
                    case { File: { } file }: files.Add(file); break;
                    default: directories.Add(entry); break;
                }
            }
            // Revalidate after enumeration so a replaced folder is never described by its old identity.
            ValidateDirectories(handles, handles.Count);
            RequireRoot(handles, root);
            if (!string.Equals(DirectoryIdentity(handles[^1], path), identity, StringComparison.Ordinal))
            { throw new InvalidDataException("The folder was replaced while it was listed."); }
            var listing = new InPlaceDirectoryListing(path, identity, directories, files, unavailable, skipped, truncated);
            activity.Complete(HostOperationOutcome.Completed);
            return listing;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            activity.Complete(HostOperationOutcome.Cancelled);
            throw;
        }
        finally { Dispose(handles); }
    }

    // The verified chain opens every component from the drive root, so the registered folder's handle sits at the
    // index equal to its number of path components.
    private static void RequireRoot(List<SafeFileHandle> handles, InPlaceRoot root)
    {
        var index = root.CanonicalPath[3..].Split('\\').Length;
        if (index >= handles.Count
            || !string.Equals(DirectoryIdentity(handles[index], root.CanonicalPath), root.DirectoryIdentity, StringComparison.Ordinal))
        { throw new InPlaceRootChangedException(); }
    }

    // Returns null for an entry that admission policy deliberately excludes.
    private Admitted? TryAdmit(string entry, CancellationToken token)
    {
        bool? directory = null;
        try
        {
            var attributes = File.GetAttributes(entry);
            directory = attributes.HasFlag(FileAttributes.Directory);
            if ((attributes & ForbiddenAttributes(driveRoot: false)) != (FileAttributes)0) { return null; }
            var handles = OpenVerifiedHandles(entry, file: !directory.Value, token);
            try
            {
                return directory.Value
                    ? new Admitted(null, DirectoryIdentity(handles[^1], entry), false)
                    : new Admitted(Observe(handles[^1], entry), null, false);
            }
            finally { Dispose(handles); }
        }
        // Path, extension, protected, hidden/system, reparse, link and canonical-identity rules throw this type.
        catch (InvalidDataException) { return null; }
        // A failure to open or inspect an entry that policy would admit is reported, never treated as policy.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { return InPlaceDirectoryListing.IsAdmissible(entry, directory) ? new Admitted(null, null, true) : null; }
    }

    private static void Dispose(List<SafeFileHandle> handles)
    {
        for (var index = handles.Count - 1; index >= 0; index--) { handles[index].Dispose(); }
    }

    private sealed record Admitted(LocalFileMetadata? File, string? DirectoryIdentity, bool Unavailable);
}
