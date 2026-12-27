using Kora.Core.Authorization;
using Kora.Core.Storage;

namespace Kora.Core.Conversation;

public sealed record ConversationDraftSnapshot(WorkSessionAuthorization Session, SavedConversationDraft Draft)
{
    /// <summary>Optional exact native target bound to a legacy compatibility read or write.</summary>
    public SessionWorkspaceEntry? ExpectedTarget { get; init; }

    // In-memory only. Reading a Done draft (or copying it to another generation) grants no write access.
    private (WorkSessionAuthorization Session, SavedConversationDraft Draft, string? Body)? CloseSave { get; init; }

    internal ConversationDraftSnapshot ForArchivedClose(WorkSessionAuthorization previous, string? body)
    {
        if (!previous.IsActive || Session.IsActive || previous.SessionId != Session.SessionId
            || previous.Generation.Value != Session.Generation.Value - 1)
        { throw new ConversationDraftConflictException(); }
        return this with { CloseSave = (Session, Draft, body) };
    }

    public bool AllowsArchivedClose(string? body) => CloseSave is { } save && save.Session == Session
        && save.Draft == Draft && string.Equals(save.Body, body, StringComparison.Ordinal);
}
