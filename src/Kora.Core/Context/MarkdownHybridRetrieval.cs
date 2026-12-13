using System.Text;

namespace Kora.Core.Context;

/// <summary>Operation-only reciprocal-rank fusion over exact, host-built Markdown spans.</summary>
public static class MarkdownHybridRetrieval
{
    public const int MaximumCandidates = 256;
    public const int MaximumDimensions = 4096;
    public const string Version = "markdown-hybrid-rrf-v1";

    public static LocalFileSearchResult Rank(IReadOnlyList<LocalFileCitation> candidates,
        IReadOnlyList<ReadOnlyMemory<float>> vectors, ReadOnlyMemory<float> query,
        DateTimeOffset observedAt, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(vectors);
        if (candidates.Count is < 1 or > MaximumCandidates || vectors.Count != candidates.Count)
        { throw new InvalidDataException("Every bounded candidate must have exactly one embedding."); }
        ValidateVector(query.Span, query.Length);
        var scores = new double[candidates.Count];
        var semantic = new List<(int Index, double Score)>();
        for (var index = 0; index < candidates.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            ValidateVector(vectors[index].Span, query.Length);
            var similarity = Cosine(query.Span, vectors[index].Span);
            if (similarity > 0) { semantic.Add((index, similarity)); }
        }
        var lexical = Enumerable.Range(0, candidates.Count).Where(index => candidates[index].MatchedTerms > 0)
            .OrderByDescending(index => candidates[index].MatchedTerms)
            .ThenByDescending(index => candidates[index].BoundedFrequency).ThenBy(index => index).ToArray();
        for (var rank = 0; rank < lexical.Length; rank++) { scores[lexical[rank]] += 1d / (61 + rank); }
        var meaning = semantic.OrderByDescending(item => item.Score).ThenBy(item => item.Index).ToArray();
        for (var rank = 0; rank < meaning.Length; rank++) { scores[meaning[rank].Index] += 1d / (61 + rank); }
        var ranked = Enumerable.Range(0, candidates.Count).Where(index => scores[index] > 0)
            .OrderByDescending(index => scores[index]).ThenByDescending(index => candidates[index].MatchedTerms > 0)
            .ThenBy(index => index).ToArray();
        var selected = new List<LocalFileCitation>();
        var bytes = 0;
        foreach (var index in ranked.Take(LocalFileRetrievalPolicy.MaximumCitations))
        {
            token.ThrowIfCancellationRequested();
            var citation = candidates[index];
            var size = Encoding.UTF8.GetByteCount(citation.Excerpt);
            if (bytes + size > LocalFileRetrievalPolicy.MaximumExcerptUtf8Bytes) { break; }
            selected.Add(citation);
            bytes += size;
        }
        return new(ranked.Length == 0 ? LocalFileSearchOutcome.NoMatch : LocalFileSearchOutcome.Matched,
            observedAt, selected.AsReadOnly(), ranked.Length, ranked.Length > selected.Count)
        { Mode = LocalFileRetrievalMode.MarkdownStructure, PolicyVersion = LocalFileRetrievalPolicy.MarkdownVersion };
    }

    private static void ValidateVector(ReadOnlySpan<float> vector, int dimensions)
    {
        if (dimensions is < 1 or > MaximumDimensions || vector.Length != dimensions)
        { throw new InvalidDataException("Embedding dimensions changed or exceed the supported bound."); }
        double magnitude = 0;
        foreach (var value in vector)
        {
            if (!float.IsFinite(value)) { throw new InvalidDataException("An embedding contains a nonfinite value."); }
            magnitude += (double)value * value;
        }
        if (magnitude == 0) { throw new InvalidDataException("A zero embedding cannot be searched."); }
    }

    private static double Cosine(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        double dot = 0, a = 0, b = 0;
        for (var index = 0; index < left.Length; index++)
        {
            dot += (double)left[index] * right[index];
            a += (double)left[index] * left[index];
            b += (double)right[index] * right[index];
        }
        return dot / (Math.Sqrt(a) * Math.Sqrt(b));
    }
}
