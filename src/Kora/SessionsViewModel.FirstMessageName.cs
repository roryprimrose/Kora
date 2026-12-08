using Kora.Core.Conversation;
using Kora.Core.Hosting;

namespace Kora;

// A placeholder-named chat takes its title from its first message through the ordinary audited rename,
// before submission, so the running turn never observes a metadata change.
internal sealed partial class SessionsViewModel
{
    /// <summary>Whether the selected chat shows any retained message or Kora reply.</summary>
    public bool HasConversationContent => selected is not null && (ConversationMessages.Count != 0 || KoraEntries.Count != 0);

    private async Task NameChatFromFirstMessageAsync()
    {
        if (closed || listSearchMode || !CanSubmitConversation || conversationHeld || conversationSourceHeld
            || selected is not { Authority.IsActive: true } target || !SessionName.IsPlaceholder(target.Metadata?.Name)
            // A rename would silently retire session instructions applied to this chat before its first message.
            || conversation!.AppliesSessionInstructions(target.Authority.SessionId)
            || conversationPage is not { Next: null } page || page.Session != target.Authority || ConversationMessages.Count != 0
            || sessions is not { } list || !list.Records.Contains(target)
            || DeriveFirstMessageName(composerBody) is not { } name) { return; }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var named = false;
        busy = true;
        Notify();
        try
        {
            var renamed = await service.RenameAsync(target.Authority.SessionId, target.Authority.Generation,
                target.Metadata?.Revision.Value ?? 0, name, RequestOrigin.LocalUi, lifetime.Token);
            if (closed || !access.CanInspect || access.ControlRevision != control || selectionEpoch != epoch
                || selected != target || !ReferenceEquals(sessions, list)) { return; }
            sessions = new([.. list.Records.Select(row => row == target ? renamed : row)], list.Next);
            selected = renamed;
            nameDraft = name.Value;
            named = true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Naming never blocks sending; submission still revalidates the exact current target.
            Failure(logger, exception.GetType().Name);
        }
        finally
        {
            busy = false;
            Notify();
        }
        // A metadata change holds the composer's source; only a fresh exact read of the renamed chat releases it.
        if (named) { await ReadConversationAsync(); }
    }

    private static SessionName? DeriveFirstMessageName(string body)
    {
        // Only text that submission would admit, including credential screening, may become a durable name.
        try { ConversationText.Validate(body, submission: true); }
        catch (Exception exception) when (exception is InvalidDataException or ConversationCredentialException) { return null; }
        return SessionName.Derive(body);
    }
}
