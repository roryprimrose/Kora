using System.Collections.Immutable;

using Kora.Core.Hosting;

namespace Kora.Core.Conversation;

public static class ConversationPath
{
    public static ImmutableArray<ConversationMessageReference> Resolve(ConversationPathSnapshot snapshot) =>
        Fold(snapshot).Active;

    public static ImmutableHashSet<HostRequest> Retired(ConversationPathSnapshot snapshot) =>
        Fold(snapshot).Retired;

    private static (ImmutableArray<ConversationMessageReference> Active, ImmutableHashSet<HostRequest> Retired)
        Fold(ConversationPathSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var head = snapshot.Head;
        head.Session.Validate();
        if (head.Generation.Value <= 0 || snapshot.Messages.IsDefault || snapshot.Links.IsDefault
            || snapshot.Messages.Any(item => item is null)
            || head.Ceiling is < 0 or > ConversationText.MaximumSessionMessages || head.Ceiling != snapshot.Messages.Length
            || head.MessageRevision != snapshot.Messages.Sum(item => item.Revision)
            || head.RetryRevision < 0 || head.KoraCeiling is < 0 or > KoraConversationEntry.MaximumSessionEntries
            || snapshot.Links.Length > snapshot.Messages.Length)
        { throw new InvalidDataException("The complete conversation path snapshot is invalid."); }
        if (snapshot.Links.Any(item => item is null)
            || snapshot.Links.Select(item => item.Sequence).Distinct().Count() != snapshot.Links.Length)
        { throw new InvalidDataException("Retry links are missing or duplicated."); }
        var links = snapshot.Links.ToDictionary(item => item.Sequence);
        var requests = new HashSet<HostRequest>();
        var identities = new HashSet<HostId<RequestIdentity>>();
        var active = new List<ConversationMessageReference>();
        var retired = ImmutableHashSet.CreateBuilder<HostRequest>();
        foreach (var message in snapshot.Messages)
        {
            message.Validate();
            if (message.Sequence != requests.Count + 1 || message.Request.SessionId != head.Session
                || message.Generation.Value > head.Generation.Value || !requests.Add(message.Request)
                || !identities.Add(message.Request.RequestId))
            { throw new InvalidDataException("Conversation path identities are missing, duplicated or cross-session."); }
            if (links.TryGetValue(message.Sequence, out var link))
            {
                link.Source.Validate();
                link.PrefixTail?.Validate();
                var index = active.IndexOf(link.Source);
                if (link.Attempt != message.Request || link.Generation != message.Generation
                    || link.Before.Session != head.Session || link.Before.Generation != link.Generation
                    || link.Before.Ceiling != message.Sequence - 1 || link.Before.MessageRevision <= 0
                    || link.Source.Sequence >= message.Sequence || index < 0
                    || link.PrefixTail != (index == 0 ? null : active[index - 1]))
                { throw new InvalidDataException("A retry must replace an exact earlier active prompt and suffix."); }
                var originalRevision = snapshot.Messages.Take(checked((int)message.Sequence - 1)).Sum(item => item.Revision);
                if (link.PreservedTail is { } preserved)
                {
                    if (link.Source.Revision != 3 || link.Source.Generation != link.Generation
                        || link.Source.Request.Origin != RequestOrigin.LocalUi || link.Attempt.Origin != RequestOrigin.LocalUi)
                    { throw new InvalidDataException("A preserved queue requires the exact native original and retry generation."); }
                    originalRevision -= preserved.RevisionAdvance(active, index + 1);
                }
                if (link.Before.MessageRevision != originalRevision)
                { throw new InvalidDataException("The retry does not match the original reviewed message revisions."); }
                var count = link.PreservesTail ? 1 : active.Count - index;
                foreach (var previous in active.GetRange(index, count)) { retired.Add(previous.Request); }
                active.RemoveRange(index, count);
            }
            active.Add(message);
        }
        if (links.Keys.Any(sequence => sequence <= 0 || sequence > head.Ceiling))
        { throw new InvalidDataException("A retry link has no retained attempt."); }
        return ([.. active], retired.ToImmutable());
    }
}
