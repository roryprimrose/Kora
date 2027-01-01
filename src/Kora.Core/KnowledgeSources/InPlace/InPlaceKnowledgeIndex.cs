namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>
/// Volatile inverted postings for one registered source. Searches visit only the postings of query terms, never
/// file text. The caller owns synchronization.
/// </summary>
internal sealed class InPlaceKnowledgeIndex
{
    private readonly Dictionary<string, InPlaceIndexedFile> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<InPlaceIndexedFile>> postings = new(StringComparer.Ordinal);

    public int FileCount => files.Count;
    public int PostingCount { get; private set; }

    public InPlaceIndexedFile? Find(string canonicalPath) => files.GetValueOrDefault(canonicalPath);

    /// <summary>
    /// Makes <paramref name="next"/> the exact indexed set; anything else stops being searchable. Returns the number of
    /// previously indexed paths that are no longer present.
    /// </summary>
    public int Commit(IReadOnlyCollection<InPlaceIndexedFile> next)
    {
        var keep = next.ToHashSet();
        var paths = next.Select(file => file.Metadata.CanonicalPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removed = 0;
        foreach (var stale in files.Values.ToList())
        {
            if (keep.Contains(stale)) { continue; }
            if (!paths.Contains(stale.Metadata.CanonicalPath)) { removed++; }
            Remove(stale);
        }
        foreach (var file in next)
        {
            if (!files.ContainsKey(file.Metadata.CanonicalPath)) { Add(file); }
        }
        return removed;
    }

    /// <summary>Removes the exact entry if it is still current.</summary>
    public bool Evict(InPlaceIndexedFile exact)
    {
        if (!files.TryGetValue(exact.Metadata.CanonicalPath, out var current) || !ReferenceEquals(current, exact)) { return false; }
        Remove(exact);
        return true;
    }

    public void Clear()
    {
        files.Clear();
        postings.Clear();
        PostingCount = 0;
    }

    public InPlaceSearchMatches Search(IReadOnlySet<string> terms, int limit, CancellationToken token)
    {
        var scores = new Dictionary<(InPlaceIndexedFile File, int Chunk), (int Terms, int Frequency)>();
        foreach (var term in terms)
        {
            if (!postings.TryGetValue(term, out var holders)) { continue; }
            foreach (var file in holders)
            {
                token.ThrowIfCancellationRequested();
                foreach (var posting in file.Terms[term])
                {
                    var score = scores.GetValueOrDefault((file, posting.Chunk));
                    scores[(file, posting.Chunk)] = (score.Terms + 1, score.Frequency + posting.Frequency);
                }
            }
        }
        var hits = scores
            .OrderByDescending(pair => pair.Value.Terms)
            .ThenByDescending(pair => pair.Value.Frequency)
            .ThenBy(pair => pair.Key.File.Metadata.CanonicalPath, StringComparer.Ordinal)
            .ThenBy(pair => pair.Key.Chunk)
            .Take(limit)
            .Select(pair => new InPlaceSearchHit(pair.Key.File, pair.Key.Chunk))
            .ToArray();
        return new(hits, scores.Count);
    }

    private void Add(InPlaceIndexedFile file)
    {
        files.Add(file.Metadata.CanonicalPath, file);
        foreach (var term in file.Terms.Keys)
        {
            if (!postings.TryGetValue(term, out var holders)) { postings.Add(term, holders = []); }
            holders.Add(file);
        }
        PostingCount += file.PostingCount;
    }

    private void Remove(InPlaceIndexedFile file)
    {
        files.Remove(file.Metadata.CanonicalPath);
        foreach (var term in file.Terms.Keys)
        {
            var holders = postings[term];
            holders.Remove(file);
            if (holders.Count == 0) { postings.Remove(term); }
        }
        PostingCount -= file.PostingCount;
    }
}
