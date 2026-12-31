namespace Kora.Core.KnowledgeSources;

public interface IKnowledgeSourceDirectoryWatcher
{
    /// <summary>Watches only the registered folder's scope. Notifications are hints, never read authority.</summary>
    IDisposable Watch(KnowledgeSourceMetadata source, Action<KnowledgeSourceDirectoryChange> changed,
        CancellationToken cancellationToken);
}
