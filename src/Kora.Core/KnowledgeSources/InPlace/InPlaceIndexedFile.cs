using Kora.Core.Context;

namespace Kora.Core.KnowledgeSources.InPlace;

/// <summary>
/// Derived index entry for one original file: identity, content digest, chunk locations and term postings.
/// Neither the original bytes nor the decoded text are retained.
/// </summary>
internal sealed class InPlaceIndexedFile
{
    private InPlaceIndexedFile(LocalFileMetadata metadata, string digest, IReadOnlyList<InPlaceChunk> chunks,
        IReadOnlyDictionary<string, InPlacePosting[]> terms, int postingCount)
    {
        Metadata = metadata;
        Digest = digest;
        Chunks = chunks;
        Terms = terms;
        PostingCount = postingCount;
    }

    public LocalFileMetadata Metadata { get; }
    public string Digest { get; }
    public IReadOnlyList<InPlaceChunk> Chunks { get; }
    public IReadOnlyDictionary<string, InPlacePosting[]> Terms { get; }
    public int PostingCount { get; }

    public static InPlaceIndexedFile Build(LocalFileMetadata metadata, ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        LocalFilePolicy.ValidatePath(metadata.CanonicalPath);
        if (bytes.Length != metadata.ByteLength)
        { throw new InvalidDataException("The read bytes do not match the file's observed length."); }
        var text = LocalFilePolicy.Decode(bytes);
        var indexed = LocalFileLexicalRetrieval.IndexChunks(text, token);
        var chunks = new InPlaceChunk[indexed.Count];
        var terms = new Dictionary<string, List<InPlacePosting>>(StringComparer.Ordinal);
        var postings = 0;
        for (var index = 0; index < indexed.Count; index++)
        {
            var chunk = indexed[index];
            chunks[index] = new(chunk.Start, chunk.Length);
            foreach (var (term, frequency) in chunk.Frequencies)
            {
                if (!terms.TryGetValue(term, out var list)) { terms.Add(term, list = []); }
                list.Add(new(index, frequency));
                postings++;
            }
        }
        return new(metadata, LocalFilePolicy.Digest(bytes), chunks,
            terms.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal), postings);
    }

    /// <summary>
    /// Returns one chunk, with its heading derived from the same text, only when the current original bytes are exactly
    /// the indexed revision.
    /// </summary>
    public InPlaceExcerpt ReadExcerpt(ReadOnlySpan<byte> currentBytes, int chunkIndex, CancellationToken token)
    {
        if (!string.Equals(LocalFilePolicy.Digest(currentBytes), Digest, StringComparison.Ordinal))
        { throw new InvalidDataException("The original file changed since it was indexed."); }
        var text = LocalFilePolicy.Decode(currentBytes);
        var chunk = Chunks[chunkIndex];
        return new(text.Substring(chunk.Start, chunk.Length), LineAt(text, chunk.Start),
            LineAt(text, chunk.Start + chunk.Length - 1),
            LocalFileLexicalRetrieval.IndexChunks(text, token)
                .First(item => item.Start == chunk.Start && item.Length == chunk.Length).Heading);
    }

    // Offsets are always inside a non-empty chunk, so the character after any counted '\r' exists.
    private static int LineAt(string text, int offset)
    {
        var line = 1;
        for (var index = 0; index < offset; index++)
        {
            if (text[index] == '\n' || (text[index] == '\r' && text[index + 1] != '\n')) { line++; }
        }
        return line;
    }
}
