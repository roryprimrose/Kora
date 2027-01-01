using Kora.Core.KnowledgeSources;
using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.Context;

public sealed partial class WindowsLocalFileInspector : IKnowledgeSourceDirectoryWatcher
{
    public IDisposable Watch(KnowledgeSourceMetadata source, Action<KnowledgeSourceDirectoryChange> changed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(changed);
        var watches = new SourceWatches();
        try
        {
            var root = source.CanonicalPath;
            var parent = Path.GetDirectoryName(root)!;
            if (GetDriveType(root[..3]) != 3)
            { throw new InvalidDataException("Knowledge source change notifications require the registered fixed drive."); }
            Observe(() =>
            {
                var handles = parent.Length == 3 ? [] : OpenVerifiedHandles(parent, file: false, cancellationToken);
                using var parentHandles = new SourceWatchHandles(handles);
                watches.Add(CreateWatch(parent, Path.GetFileName(root),
                    NotifyFilters.DirectoryName | NotifyFilters.Attributes | NotifyFilters.Security, changed));
            });
            var remaining = KnowledgeSourcePolicy.MaximumDirectories;
            Observe(() => Visit(root, 0));
            cancellationToken.ThrowIfCancellationRequested();
            return watches;

            void Visit(string path, int depth)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (remaining <= 0) { return; }
                remaining--;
                using var handles = new SourceWatchHandles(OpenVerifiedHandles(path, file: false, cancellationToken));
                if (depth == 0 && !string.Equals(DirectoryIdentity(handles.Last, path), source.DirectoryIdentity,
                    StringComparison.Ordinal))
                { throw new InvalidDataException("The registered physical root changed."); }
                watches.Add(CreateWatch(path, "*",
                    NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                    | NotifyFilters.Size | NotifyFilters.Attributes | NotifyFilters.Security, changed));
                if (source.Scope != KnowledgeSourceScope.BoundedDescendants
                    || depth == KnowledgeSourcePolicy.MaximumDirectoryDepth) { return; }
                foreach (var child in Directory.EnumerateDirectories(path).Take(remaining))
                { Observe(() => Visit(child, depth + 1)); }
            }

            void Observe(Action action)
            {
                try { action(); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                    or InvalidDataException or ArgumentException or System.ComponentModel.Win32Exception)
                {
                    // Usable ancestor watches remain armed. The normal refresh reports the exact admission failure.
                    changed(KnowledgeSourceDirectoryChange.Contents);
                }
            }
        }
        catch
        {
            watches.Dispose();
            throw;
        }
    }

    private static FileSystemWatcher CreateWatch(string directory, string filter, NotifyFilters notifications,
        Action<KnowledgeSourceDirectoryChange> changed)
    {
        var watch = new FileSystemWatcher(directory, filter)
        {
            NotifyFilter = notifications,
            IncludeSubdirectories = false,
        };
        try
        {
            watch.Changed += (_, _) => changed(KnowledgeSourceDirectoryChange.Contents);
            watch.Created += (_, _) => changed(KnowledgeSourceDirectoryChange.Membership);
            watch.Deleted += (_, _) => changed(KnowledgeSourceDirectoryChange.Membership);
            watch.Renamed += (_, _) => changed(KnowledgeSourceDirectoryChange.Membership);
            watch.Error += (_, _) => changed(KnowledgeSourceDirectoryChange.Membership);
            watch.EnableRaisingEvents = true;
            return watch;
        }
        catch { watch.Dispose(); throw; }
    }

    private sealed class SourceWatches : IDisposable
    {
        private readonly List<FileSystemWatcher> items = [];
        internal void Add(FileSystemWatcher item) => items.Add(item);
        public void Dispose()
        {
            foreach (var item in items) { item.Dispose(); }
        }
    }

    private sealed class SourceWatchHandles(List<SafeFileHandle> handles) : IDisposable
    {
        internal SafeFileHandle Last => handles[^1];
        public void Dispose()
        {
            foreach (var handle in handles) { handle.Dispose(); }
        }
    }
}
