using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    private const int MaximumListReads = 8;

    /// <summary>
    /// A page of the Sessions list. Kora's own record-keeping sessions and unnamed sessions are left out until they
    /// hold conversation content; they stay stored for audit and retention. Hidden rows don't shorten a page: more
    /// pages are read, up to a bound, and the next page continues after the last listed session.
    /// </summary>
    public Task<SessionPage<SessionWorkspaceEntry>> ReadListAsync(Guid? after, int limit, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var listed = new List<SessionWorkspaceEntry>();
            SessionPage<SessionWorkspaceEntry> page;
            var reads = 0;
            var hidden = 0;
            do
            {
                page = await store.ReadMetadataPageAsync(after, limit, token).ConfigureAwait(false);
                var shown = (await ListedAsync(page.Records, token).ConfigureAwait(false)).ToArray();
                hidden = page.Records.Length - shown.Length;
                listed.AddRange(shown);
                after = page.Next;
            }
            // Read on only to replace rows this page hid; an ordinary short page is the end of the read.
            while (listed.Count < limit && hidden > 0 && page.Next is not null && ++reads < MaximumListReads);
            return listed.Count > limit
                ? new SessionPage<SessionWorkspaceEntry>([.. listed.Take(limit)], listed[limit - 1].Authority.SessionId.Value)
                : new SessionPage<SessionWorkspaceEntry>([.. listed], page.Next);
        }, token);

    private async ValueTask<IEnumerable<SessionWorkspaceEntry>> ListedAsync(
        IReadOnlyList<SessionWorkspaceEntry> records, CancellationToken token)
    {
        var hidden = await HiddenAsync(records, token).ConfigureAwait(false);
        return records.Where(record => !hidden.Contains(record.Authority.SessionId.Value));
    }

    // Unnamed and record-keeping sessions stay out of the list and search until they hold conversation content.
    private async ValueTask<IReadOnlySet<Guid>> HiddenAsync(IReadOnlyList<SessionWorkspaceEntry> records, CancellationToken token)
    {
        var candidates = records.Where(record => HostSessionNames.IsInternalUnlessItHasContent(record.Metadata))
            .Select(record => record.Authority.SessionId).ToArray();
        if (candidates.Length == 0 || store is not ISessionConversationPresence presence) { return new HashSet<Guid>(); }
        var withContent = await presence.ReadSessionsWithConversationAsync(candidates, token).ConfigureAwait(false);
        return candidates.Select(id => id.Value).Where(id => !withContent.Contains(id)).ToHashSet();
    }
}
