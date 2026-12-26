using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    /// <summary>Whether the selected chat shows any retained message or Kora reply.</summary>
    public bool HasConversationContent => selected is not null && (ConversationMessages.Count != 0 || KoraEntries.Count != 0);

    private async Task NameChatFromFirstMessageAsync()
    {
        if (closed || listSearchMode || !CanSubmitConversation || conversationHeld || conversationSourceHeld
            || selected is not { Authority.IsActive: true, Metadata.NameSource: SessionNameSource.AutomaticPlaceholder } target
            || conversationPage is not { Next: null } page || page.Session != target.Authority || ConversationMessages.Count != 0
            || sessions is not { } list || !list.Records.Contains(target)
            || DeriveFirstMessageName(composerBody) is null) { return; }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var buffer = composerBufferRevision;
        var body = composerBody;
        bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && selectionEpoch == epoch && selected == target && composerBufferRevision == buffer
            && string.Equals(composerBody, body, StringComparison.Ordinal) && ReferenceEquals(sessions, list)
            && !conversationHeld && !conversationSourceHeld;
        var named = false;
        busy = true;
        Notify();
        try
        {
            var renamed = await conversation!.NameFromPromptAsync(target, body, RequestOrigin.LocalUi, Current, lifetime.Token);
            if (closed || !access.CanInspect || access.ControlRevision != control || selectionEpoch != epoch
                || composerBufferRevision != buffer || selected != target && selected != renamed) { return; }
            ApplyAutomaticName(target, renamed);
            named = true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
        }
        finally
        {
            busy = false;
            Notify();
        }
        if (named) { await ReadConversationAsync(); }
    }

    private void ApplyAutomaticName(SessionWorkspaceEntry previous, SessionWorkspaceEntry changed)
    {
        if (changed.Authority != previous.Authority || changed.Metadata?.NameSource is not
            (SessionNameSource.FirstPrompt or SessionNameSource.Model)) { return; }
        var updated = false;
        if (sessions is { } page && page.Records.Contains(previous))
        {
            sessions = new([.. page.Records.Select(row => row == previous ? changed : row)], page.Next);
            updated = true;
        }
        if (selected == previous)
        {
            selected = changed;
            nameDraft = changed.Metadata.Name.Value;
            updated = true;
        }
        if (updated) { Notify(); }
    }

    private void PresentAutomaticName(SessionWorkspaceEntry previous, SessionWorkspaceEntry changed, long control)
    {
        void Present()
        {
            if (!closed && access.CanInspect && access.CanControl && access.ControlRevision == control)
            { ApplyAutomaticName(previous, changed); }
        }
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) { Present(); }
        else { conversationDispatcher.Post(Present); }
    }

    private async Task PromoteObservedTitleAsync(RequestOrigin origin = RequestOrigin.LocalUi, Func<bool>? admitted = null)
    {
        if (closed || !access.CanInspect || !access.CanControl || selected is not
            { Authority.IsActive: true, Metadata.NameSource: SessionNameSource.FirstPrompt } target) { return; }
        var answer = ObservedConversationMessages.FirstOrDefault(message => message.AssistantResponse?.ProposedSessionTitle is not null);
        if (answer is null) { return; }
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && selectionEpoch == epoch && selected == target && admitted?.Invoke() != false;
        try { await conversation!.ApplyRetainedTitleAsync(target, answer, origin, Current, lifetime.Token); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { Failure(logger, exception.GetType().Name); }
    }

    private async Task RepairObservedTitleAsync(RequestOrigin origin, Func<bool>? admitted)
    {
        if (selected is { Authority.IsActive: true, Metadata.NameSource: SessionNameSource.AutomaticPlaceholder } target
            && access.CanControl && admitted?.Invoke() != false)
        {
            var messages = ConversationMessages;
            var entries = KoraEntries;
            var prompt = entries.Count != 0 && entries[0].AfterMessageSequence == 0 ? entries[0].Command
                : messages.Count != 0 ? messages[0].Body : entries.Count != 0 ? entries[0].Command : null;
            if (prompt is not null)
            {
                var epoch = selectionEpoch;
                var control = access.ControlRevision;
                bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
                    && selectionEpoch == epoch && selected == target && admitted?.Invoke() != false;
                try
                {
                    var renamed = await conversation!.NameFromPromptAsync(target, prompt, origin, Current, lifetime.Token);
                    if (Current()) { ApplyAutomaticName(target, renamed); }
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                { Failure(logger, exception.GetType().Name); }
            }
        }
        await PromoteObservedTitleAsync(origin, admitted);
    }

    private static SessionName? DeriveFirstMessageName(string body)
    {
        // Only text that submission would admit, including credential screening, may become a durable name.
        try { ConversationText.Validate(body, submission: true); }
        catch (Exception exception) when (exception is InvalidDataException or ConversationCredentialException) { return null; }
        return SessionName.Derive(body);
    }
}
