using System.Collections.Immutable;

using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    /// <summary>Admits one chat command before it runs, binding Kora's reply to the exact Active session.</summary>
    public Task<KoraEntryAdmission> AdmitKoraEntryAsync(SessionWorkspaceEntry target, string command, CancellationToken token,
        RequestOrigin origin = RequestOrigin.LocalUi)
    {
        ArgumentNullException.ThrowIfNull(target);
        var request = new HostRequest(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()), origin);
        return ReadAsync(() => Conversations.AdmitKoraEntryAsync(request, target, command, token), token);
    }

    public Task<ImmutableArray<KoraConversationEntry>> ReadKoraEntriesAsync(HostId<SessionIdentity> session,
        CancellationToken token) =>
        store is ISessionConversationStore { SupportsKoraEntries: true } conversations
            ? ReadAsync(() => conversations.ReadKoraEntriesAsync(session, token), token)
            : Task.FromResult(ImmutableArray<KoraConversationEntry>.Empty);

    public Task<KoraConversationEntry> ReadExactKoraEntryAsync(SessionWorkspaceEntry target,
        KoraConversationEntry expected, Func<bool> admitted, CancellationToken token) =>
        ReadAsync(async () =>
        {
            expected.Validate();
            var request = HostActivity.RequireCurrent().Request;
            if (request.Origin != RequestOrigin.LocalUi || request.InvocationId is not null
                || request.SessionId != target.Authority.SessionId || expected.Request.SessionId != request.SessionId
                || expected.Generation.Value > target.Authority.Generation.Value)
            { throw new InvalidOperationException("Retained command inspection requires its exact original native session."); }
            var before = await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
            var entries = await Conversations.ReadKoraEntriesAsync(request.SessionId, token).ConfigureAwait(false);
            var actual = entries.SingleOrDefault(entry => entry.Request == expected.Request);
            var after = await store.ReadMetadataAsync(request.SessionId, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!admitted() || before != target || after != target || actual is null || actual != expected)
            { throw new InvalidOperationException("The exact retained command or its private session changed."); }
            return actual;
        }, token);
    /// <summary>
    /// Retains Kora's reply to an admitted chat command in that exact session. Reply content that cannot be
    /// retained (credential-like, malformed or oversized) keeps only the content-free marker.
    /// </summary>
    public Task<KoraConversationEntry> RetainKoraEntryAsync(KoraEntryAdmission admission, KoraEntryRetention retention,
        KoraEntryOutcome outcome, string title, string body, Func<bool> admitted, CancellationToken token,
        IReadOnlyList<SettingsLink>? settingsLinks = null)
    {
        ArgumentNullException.ThrowIfNull(admission);
        ArgumentNullException.ThrowIfNull(admitted);
        var links = settingsLinks?.ToArray();
        if (retention == KoraEntryRetention.Content && !IsRetainableReply(admission, outcome, title, body, links))
        { retention = KoraEntryRetention.Marker; }
        if (retention == KoraEntryRetention.Marker) { links = null; }
        return ControlAsync(admission.Request.SessionId, admission.Request.Origin,
            (_, eligible) => Conversations.RetainKoraEntryAsync(admission, retention, outcome, title, body,
                () => eligible() && admitted(), token, links),
            token, admitted, existingSubject: true, terminalCommitted: true, originalRequest: admission.Request);
    }

    private static bool IsRetainableReply(KoraEntryAdmission admission, KoraEntryOutcome outcome, string title, string body,
        IReadOnlyList<SettingsLink>? settingsLinks)
    {
        try
        {
            _ = KoraConversationEntry.Create(admission, 1, admission.SubmittedAt, KoraEntryRetention.Content, outcome, title, body, settingsLinks);
            return true;
        }
        catch (Exception exception) when (exception is ConversationCredentialException or InvalidDataException)
        { return false; }
    }
}
