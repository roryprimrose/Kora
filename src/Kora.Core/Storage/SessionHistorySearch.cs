using System.Security.Cryptography;
using System.Text;

using Kora.Core.Context;

namespace Kora.Core.Storage;

public sealed class SessionHistorySearch
{
    private readonly IReadOnlySet<string> terms;
    private readonly SessionHistoryMetadataFilter metadata;
    private readonly SessionHistoryRangeFilter range;
    private readonly SessionHistoryCorrelationFilter correlation;

    public SessionHistorySearch(string query, SessionHistoryMetadataFilter metadata = default,
        SessionHistoryRangeFilter range = default, SessionHistoryCorrelationFilter correlation = default)
    {
        metadata.Validate();
        range.Validate();
        correlation.Validate();
        this.metadata = metadata;
        this.range = range;
        this.correlation = correlation;
        if (!LocalFileRetrievalPolicy.TryQuery(query, out terms))
        {
            throw new ArgumentException("Use 1-256 characters / 512 UTF-8 bytes containing 1-32 distinct lexical terms of at most 64 characters.", nameof(query));
        }
        var canonical = string.Join('\n', terms.Order(StringComparer.Ordinal));
        // Preserve the shared lexical digest for conversation search and existing Any queries.
        if (metadata != default) { canonical = "receipt-metadata-v1\n" + metadata.CanonicalValues + "\n" + canonical; }
        if (range != default)
        { canonical = "receipt-provenance-v1\n" + range.CanonicalValues + "\n" + canonical; }
        if (correlation != default)
        { canonical = "receipt-correlation-v1\n" + correlation.CanonicalValues + "\n" + canonical; }
        Digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public string Digest { get; }

    public bool Matches(SessionHistoryEvent record, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        record.Validate();
        if (record.Availability is SessionHistoryAvailability.Gap or SessionHistoryAvailability.Redacted or SessionHistoryAvailability.Unavailable)
        {
            return false;
        }
        return correlation.Matches(record) && range.Matches(record) && metadata.Matches(record)
            && Fields(record).Any(field => MatchesText(field, token));
    }

    public bool MatchesText(string text, CancellationToken token) =>
        LocalFileRetrievalPolicy.Tokens(text, token).Any(terms.Contains);

    public IEnumerable<TextMatch> FindTextMatches(string text, CancellationToken token)
    {
        foreach (var word in LocalFileRetrievalPolicy.TokenSpans(text, token))
        {
            if (terms.Contains(word.Value)) { yield return new(word.Start, word.Length); }
        }
    }

    public sealed record TextMatch(int Start, int Length);

    private static IEnumerable<string> Fields(SessionHistoryEvent record)
    {
        yield return record.Kind.ToString();
        if (record.TaskState is { } task) { yield return task.ToString(); }
        if (record.Decision is { } decision) { yield return decision.ToString(); }
        if (record.QuestionStatus is { } status) { yield return status.ToString(); }
        if (record.Question is { } question) { yield return question; }
        foreach (var option in record.Options) { yield return option.Label; }
        if (record.Answer is { } answer) { yield return answer; }
        foreach (var choice in record.Choices) { yield return choice; }
    }
}
