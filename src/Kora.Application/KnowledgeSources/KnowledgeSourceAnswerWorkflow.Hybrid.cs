using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.Application.KnowledgeSources;

public sealed partial class KnowledgeSourceAnswerWorkflow
{
    private async Task<LocalFileSearchResult> FindHybridAsync(KnowledgeSourceAnswerUse selected,
        string question, LocalMarkdownEmbeddingModel embeddingModel, CancellationToken token)
    {
        if (embeddings is null || HostActivity.RequireCurrent().Request.Origin != RequestOrigin.LocalUi)
        { throw new InvalidOperationException("Confirm local semantic processing in the knowledge sources view."); }
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2), time);
        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        token = bounded.Token;
        var candidates = new List<LocalFileCitation>();
        foreach (var source in selected.Sources)
        {
            foreach (var file in source.Revision.Files)
            {
                var label = KnowledgeSourcePolicy.RelativePath(source.Revision.Review.Metadata.CanonicalPath,
                    file.Review.Metadata.CanonicalPath);
                if (LocalSourceRiskPolicy.Evaluate([file.Text, question, label, embeddingModel.Name], token)
                    != LocalSourceRiskOutcome.AdmittedPrivateLocalOnly)
                { throw new InvalidDataException("The selected Markdown source did not pass local source-use checks."); }
                candidates.AddRange(LocalFileLexicalRetrieval.MarkdownCandidates(file, label, question, token));
                if (candidates.Count > MarkdownHybridRetrieval.MaximumCandidates)
                { throw new InvalidDataException("Select smaller Markdown sources for semantic search."); }
            }
        }
        if (candidates.Count == 0)
        { return LocalFileSearchResult.Empty(LocalFileSearchOutcome.NoMatch, time.GetUtcNow(), LocalFileRetrievalMode.MarkdownStructure); }
        await selected.ValidateAsync(token).ConfigureAwait(false);
        await using var session = await embeddings.OpenAsync(embeddingModel, selected.ValidateAsync, token).ConfigureAwait(false);
        var vectors = new List<ReadOnlyMemory<float>>();
        try
        {
            var query = await session.GenerateAsync(question, token).ConfigureAwait(false);
            foreach (var citation in candidates)
            {
                vectors.Add(await session.GenerateAsync(citation.Excerpt, token).ConfigureAwait(false));
            }
            await selected.ValidateAsync(token).ConfigureAwait(false);
            return MarkdownHybridRetrieval.Rank(candidates, vectors, query, time.GetUtcNow(), token);
        }
        finally { vectors.Clear(); }
    }
}
