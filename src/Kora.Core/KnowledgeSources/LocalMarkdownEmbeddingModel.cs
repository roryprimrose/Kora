namespace Kora.Core.KnowledgeSources;

/// <summary>One observed installed model, not permission to process source content.</summary>
public sealed class LocalMarkdownEmbeddingModel(string name, string digest)
{
    public string Name { get; } = name;
    public string Digest { get; } = digest;
}
