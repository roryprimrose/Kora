namespace Kora.Core.KnowledgeSources;

/// <summary>One local operation; callers retain source ownership until all work and disposal join.</summary>
public interface ILocalMarkdownEmbeddingSession : IAsyncDisposable
{
    Task<ReadOnlyMemory<float>> GenerateAsync(string text, CancellationToken token);
}
