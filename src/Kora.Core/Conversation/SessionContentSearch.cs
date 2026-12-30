using System.Globalization;

using Kora.Core.Context;
using Kora.Core.Storage;

namespace Kora.Core.Conversation;

/// <summary>The live Sessions field keeps the lexical input bounds but matches the entire literal.</summary>
public sealed class SessionContentSearch
{
    public SessionContentSearch(string query)
    {
        if (!LocalFileRetrievalPolicy.TryQuery(query, out _))
        { throw new ArgumentException("Invalid session content query.", nameof(query)); }
        Literal = query.Normalize().ToUpperInvariant();
    }

    internal string Literal { get; }

    public bool MatchesText(string text, CancellationToken token) => FindTextMatches(text, token).Any();

    public IEnumerable<SessionHistorySearch.TextMatch> FindTextMatches(string text, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var normalized = text.Normalize();
        var unchanged = string.Equals(text, normalized, StringComparison.Ordinal);
        var searchable = normalized.ToUpperInvariant();
        var original = 0;
        var canonical = 0;

        // NFC can change the length both before and inside a match. Walk the original
        // text elements once, only when normalization actually changed the source.
        int OriginalOffset(int offset)
        {
            if (unchanged) { return offset; }
            while (canonical < offset)
            {
                token.ThrowIfCancellationRequested();
                var element = StringInfo.GetNextTextElement(text, original);
                var length = element.Normalize().Length;
                if (canonical + length > offset) { return original + offset - canonical; }
                original += element.Length;
                canonical += length;
            }
            return original;
        }

        var after = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var start = searchable.IndexOf(Literal, after, StringComparison.Ordinal);
            if (start < 0) { yield break; }
            after = start + Literal.Length;
            var position = OriginalOffset(start);
            yield return new(position, OriginalOffset(after) - position);
        }
    }
}
