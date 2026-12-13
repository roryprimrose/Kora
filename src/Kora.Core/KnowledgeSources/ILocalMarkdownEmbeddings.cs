namespace Kora.Core.KnowledgeSources;

public interface ILocalMarkdownEmbeddings
{
    Task<IReadOnlyList<LocalMarkdownEmbeddingModel>> ListAsync(CancellationToken token);
    Task<ILocalMarkdownEmbeddingSession> OpenAsync(LocalMarkdownEmbeddingModel model,
        Func<CancellationToken, Task> validateSource, CancellationToken token);
}
