using System.Collections.Immutable;

using Kora.Application.ViewModels;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

// Kora commands typed in a chat: "/" or the assistant name runs a command and keeps Kora's reply in that chat.
// Spoken command replies are kept in the current (last selected) chat.
internal sealed partial class SessionsViewModel : IChatReplyRecorder
{
    private Func<string, bool>? isChatCommand;
    private Func<string, Task<ChatCommandResult>>? runChatCommand;
    private Func<string, IReadOnlyList<ArtifactCommandOption>>? findChatCommandOptions;
    private ImmutableArray<KoraConversationEntry> koraEntries = [];
    private HostId<SessionIdentity>? koraEntriesSession;

    internal void BindChatCommands(Func<string, bool> detect, Func<string, Task<ChatCommandResult>> run,
        Func<string, IReadOnlyList<ArtifactCommandOption>>? options = null)
    {
        isChatCommand = detect;
        runChatCommand = run;
        findChatCommandOptions = options;
    }

    /// <summary>Artifact slash-command suggestions for the message being typed.</summary>
    public IReadOnlyList<ArtifactCommandOption> ComposerCommandOptions =>
        CanCompose && findChatCommandOptions is { } find ? find(composerBody) : [];

    public bool HasComposerCommandOptions => ComposerCommandOptions.Count > 0;

    public void ApplyComposerCommandOption(ArtifactCommandOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (ComposerCommandOptions.Contains(option)) { ComposerBody = option.Command + " "; }
    }

    /// <summary>The selected chat's retained Kora replies, shown in place in its conversation.</summary>
    public IReadOnlyList<KoraConversationEntry> KoraEntries =>
        ConversationReadingAvailable && koraEntriesSession is { } session && session == selected?.Authority.SessionId
            ? koraEntries : [];

    /// <summary>Replies sent before the first loaded message, shown only when no older messages remain unread.</summary>
    public IReadOnlyList<KoraConversationEntry> LeadingKoraEntries
    {
        get
        {
            var messages = ConversationMessages;
            var first = messages.Count == 0 ? (long?)null : messages.Min(message => message.Sequence);
            return first is null or 1 ? [.. KoraEntries.Where(entry => entry.AfterMessageSequence < (first ?? long.MaxValue))] : [];
        }
    }

    private bool IsComposerChatCommand => runChatCommand is not null && isChatCommand?.Invoke(composerBody) == true;

    private async Task ReadKoraEntriesAsync(Kora.Core.Storage.SessionWorkspaceEntry target)
    {
        koraEntries = await service.ReadKoraEntriesAsync(target.Authority.SessionId, lifetime.Token);
        koraEntriesSession = target.Authority.SessionId;
    }

    private async Task SubmitChatCommandAsync(PromptSubmissionMode mode)
    {
        if (!CanSubmitConversation || runChatCommand is not { } run) { return; }
        var target = RequireSelected();
        var body = composerBody;
        var buffer = composerBufferRevision;
        var control = access.ControlRevision;
        bool Live() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control;
        var message = false;
        conversationBusy = true;
        Notify();
        try
        {
            KoraEntryAdmission admission;
            using (HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()),
                RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            { admission = await service.AdmitKoraEntryAsync(target, body, lifetime.Token); }
            var result = await run(body);
            message = !result.IsCommand;
            if (!message)
            {
                // The reply belongs to the chat the command was sent from, even if another chat is open now.
                var entry = await service.RetainKoraEntryAsync(admission, result.Retention, result.Outcome,
                    result.Title, result.Body, Live, lifetime.Token);
                if (koraEntriesSession == target.Authority.SessionId) { koraEntries = koraEntries.Add(entry); }
                if (selected == target && composerBufferRevision == buffer && string.Equals(composerBody, body, StringComparison.Ordinal))
                {
                    composerBody = string.Empty;
                    RememberUnsent();
                }
                conversationStatus = string.Empty;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationStatus = "Kora couldn't do that: " + exception.Message;
        }
        finally
        {
            conversationBusy = false;
            Notify();
        }
        if (message) { await SubmitOrdinaryConversationAsync(localAnswer: false, mode); }
    }

    async Task<KoraEntryAdmission?> IChatReplyRecorder.AdmitSpokenCommandAsync(string command)
    {
        if (closed || conversation is null || !access.CanControl || selected is not { Authority.IsActive: true } target)
        { return null; }
        try
        {
            using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()),
                RequestOrigin.ActivatedVoice), HostActivityLayer.Desktop, HostOperation.Request);
            return await service.AdmitKoraEntryAsync(target, command, lifetime.Token, RequestOrigin.ActivatedVoice);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationStatus = "Kora's reply to that spoken command can't be kept in this session: " + exception.Message;
            NotifyConversation();
            return null;
        }
    }

    async Task IChatReplyRecorder.RetainAsync(KoraEntryAdmission admission, ChatCommandResult reply)
    {
        var control = access.ControlRevision;
        try
        {
            var entry = await service.RetainKoraEntryAsync(admission, reply.Retention, reply.Outcome, reply.Title, reply.Body,
                () => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control, lifetime.Token);
            if (koraEntriesSession == admission.Request.SessionId) { koraEntries = koraEntries.Add(entry); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationStatus = "Kora's reply could not be kept in its session: " + exception.Message;
        }
        NotifyConversation();
    }

    private void NotifyKoraEntries()
    {
        OnPropertyChanged(nameof(KoraEntries));
        OnPropertyChanged(nameof(LeadingKoraEntries));
        OnPropertyChanged(nameof(ComposerCommandOptions));
        OnPropertyChanged(nameof(HasComposerCommandOptions));
    }
}
