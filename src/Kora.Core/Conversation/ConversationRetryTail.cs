using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace Kora.Core.Conversation;

/// <summary>Frozen revisions and ordered identities, bounded independently of the waiting messages' bodies.</summary>
public sealed record ConversationRetryTail(string Revisions, string Digest)
{
    public static ConversationRetryTail Capture(ImmutableArray<ConversationMessageReference> tail)
    {
        if (tail.IsDefaultOrEmpty || tail.Length >= ConversationText.MaximumSessionMessages)
        { throw new InvalidDataException("A queue-preserving retry requires a bounded waiting or expired tail."); }
        var revisions = new char[tail.Length];
        for (var i = 0; i < tail.Length; i++)
        {
            revisions[i] = tail[i]?.Revision switch
            {
                1 => '1',
                2 => '2',
                _ => throw new InvalidDataException("The reviewed tail contains an unsupported message revision."),
            };
        }
        return new(new string(revisions), Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(tail))));
    }

    // A waiting intent may later expire, be cancelled, or run. Its original position and
    // identity must still match the review. A row already expired at review is immutable.
    internal long RevisionAdvance(List<ConversationMessageReference> active, int first)
    {
        if (string.IsNullOrEmpty(Revisions) || Revisions.Length != active.Count - first)
        { throw new InvalidDataException("The exact preserved queue is missing or has changed length."); }
        var frozen = ImmutableArray.CreateBuilder<ConversationMessageReference>(Revisions.Length);
        long advance = 0;
        for (var i = 0; i < Revisions.Length; i++)
        {
            var current = active[first + i];
            var revision = Revisions[i] switch
            {
                '1' => 1,
                '2' when current.Revision == 2 => 2,
                _ => throw new InvalidDataException("An expired or unrecognized queue entry changed."),
            };
            frozen.Add(current with { Revision = revision });
            advance += current.Revision - revision;
        }
        if (Capture(frozen.MoveToImmutable()) != this)
        { throw new InvalidDataException("A preserved queue entry no longer matches its original identity or order."); }
        return advance;
    }
}
