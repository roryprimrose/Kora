namespace Kora.Core.KnowledgeSources;

/// <summary>Inspects only one explicitly selected named root under its declared traversal policy.</summary>
public interface IKnowledgeSourceInspector
{
    /// <summary>Retains the complete metadata inventory without reading file bodies.</summary>
    Task<IKnowledgeSourceSelection> InspectSourceAsync(string selectedPath, KnowledgeSourceScope scope,
        CancellationToken cancellationToken);

    Task<IKnowledgeSourceSelection> InspectSourceAsync(string selectedPath, KnowledgeSourceScope scope,
        KnowledgeSourceCaptureLimits limits, CancellationToken cancellationToken)
    {
        if (limits != KnowledgeSourceCaptureLimits.HardMaximum)
        { throw new InvalidOperationException("This inspector does not support lowered exact-source capture limits."); }
        return InspectSourceAsync(selectedPath, scope, cancellationToken);
    }

    /// <summary>Rechecks one exact physical root under its registered scope and the desired capture limits.</summary>
    async Task<IKnowledgeSourceSelection> InspectRegisteredSourceAsync(KnowledgeSourceMetadata registered,
        KnowledgeSourceCaptureLimits limits, CancellationToken cancellationToken)
    {
        var selection = await InspectSourceAsync(registered.CanonicalPath, registered.Scope, limits, cancellationToken).ConfigureAwait(false);
        if (string.Equals(selection.Metadata.DirectoryIdentity, registered.DirectoryIdentity, StringComparison.Ordinal))
        { return selection; }
        selection.Dispose();
        throw new KnowledgeSourceRootChangedException();
    }
}
