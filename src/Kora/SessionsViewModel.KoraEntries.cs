using System.Collections.Immutable;

using Kora.Application.ViewModels;
using Kora.Application.Presentation;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

// Exact built-in phrases, "/" and the assistant name run commands and keep Kora's reply in that chat.
// Spoken command replies are kept in the current (last selected) chat.
internal sealed partial class SessionsViewModel : IChatReplyRecorder
{
    private Func<string, bool>? isChatCommand;
    private Func<string, Task<ChatCommandResult>>? runChatCommand;
    private Func<string, Func<bool>, bool, Func<Task<ChatCommandResult>>>? captureChatCommand;
    private Func<string, IReadOnlyList<ArtifactCommandOption>>? findChatCommandOptions;
    private ImmutableArray<KoraConversationEntry> koraEntries = [];
    private HostId<SessionIdentity>? koraEntriesSession;
    private KoraConversationEntry? locatedCommand;
    public MainViewModel? SettingsFeedbackModel { get; private set; }

    internal void BindChatCommands(Func<string, bool> detect, Func<string, Task<ChatCommandResult>> run,
        Func<string, IReadOnlyList<ArtifactCommandOption>>? options = null, MainViewModel? feedbackModel = null,
        Func<string, Func<bool>, bool, Func<Task<ChatCommandResult>>>? capture = null)
    {
        isChatCommand = detect;
        runChatCommand = run;
        captureChatCommand = capture;
        findChatCommandOptions = options;
        SettingsFeedbackModel = feedbackModel;
        OnPropertyChanged(nameof(SettingsFeedbackModel));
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
            ? locatedCommand is { } command ? [command]
                : activeConversationPath is not { Links.Length: > 0 } ? koraEntries
                : koraEntries.Where(entry => entry.AfterMessageSequence == 0
                || activeConversationPath is null || activeConversationPath.Active.Any(message => message.Sequence == entry.AfterMessageSequence)).ToArray() : [];

    public Func<KoraConversationEntry, SettingsFeedbackActions?> KoraEntryFeedbackFactory => CreateKoraEntryFeedback;

    private SettingsFeedbackActions? CreateKoraEntryFeedback(KoraConversationEntry entry)
    {
        if (entry.SettingsLinks.Count == 0 || !KoraEntries.Any(current => ReferenceEquals(current, entry)))
        { return null; }
        var target = selected;
        var control = access.ControlRevision;
        var entries = koraEntries;
        return new(entry.SettingsLinks.Select(link =>
            new ResponseAction(ResponseActionKind.OpenSettings, link.Label, link.Path)).ToArray(),
            () => !closed && ConversationReadingAvailable && access.CanInspect && access.CanControl
                && access.ControlRevision == control && ReferenceEquals(selected, target)
                && koraEntries == entries && koraEntriesSession == entry.Request.SessionId);
    }

    /// <summary>Replies sent before the first loaded message, shown only when no older messages remain unread.</summary>
    public IReadOnlyList<KoraConversationEntry> LeadingKoraEntries
    {
        get
        {
            var messages = DisplayedConversationMessages;
            var first = messages.Count == 0 ? (long?)null : messages.Min(message => message.Sequence);
            return first is null or 1 ? [.. KoraEntries.Where(entry => entry.AfterMessageSequence < (first ?? long.MaxValue))] : [];
        }
    }

    private bool IsComposerChatCommand => runChatCommand is not null && isChatCommand?.Invoke(composerBody) == true;

    private async Task ReadKoraEntriesAsync(Kora.Core.Storage.SessionWorkspaceEntry target)
    {
        locatedCommand = null;
        koraEntries = await service.ReadKoraEntriesAsync(target.Authority.SessionId, lifetime.Token);
        koraEntriesSession = target.Authority.SessionId;
    }

    private void PublishLocatedCommand(SessionWorkspaceEntry target, KoraConversationEntry entry)
    {
        locatedCommand = entry;
        koraEntries = [entry];
        koraEntriesSession = target.Authority.SessionId;
        NotifyKoraEntries();
    }

    private void ClearLocatedCommand(bool keepVisible = false)
    {
        if (locatedCommand is null) { return; }
        locatedCommand = null;
        if (keepVisible) { NotifyKoraEntries(); return; }
        koraEntries = [];
        NotifyKoraEntries();
    }

    private async Task SubmitChatCommandAsync(PromptSubmissionMode mode, bool dictated)
    {
        if (!CanSubmitConversation || runChatCommand is not { } run) { return; }
        if (SettingsFeedbackModel?.IsRetiredNewRequestCommand(composerBody) == true)
        {
            conversationStatus = MainViewModel.RetiredNewRequestGuidance;
            NotifyConversation();
            return;
        }
        var target = RequireSelected();
        var body = composerBody;
        var buffer = composerBufferRevision;
        var control = access.ControlRevision;
        var epoch = selectionEpoch;
        bool Live() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control;
        // A passive work refresh rehydrates an equal record without changing the selection.
        bool SourceCurrent() => Live() && selectionEpoch == epoch && selected == target
            && target.Authority.IsActive && composerBufferRevision == buffer
            && string.Equals(composerBody, body, StringComparison.Ordinal) && !conversationSourceHeld;
        var message = false;
        var command = captureChatCommand?.Invoke(body, SourceCurrent, dictated);
        var stage = SessionFailureStage.Admission;
        conversationBusy = true;
        Notify();
        try
        {
            KoraEntryAdmission admission;
            using (var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId, new(Guid.NewGuid()),
                RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request))
            {
                try
                {
                    admission = await service.AdmitKoraEntryAsync(target, body, lifetime.Token);
                    if (!SourceCurrent()) { throw new OperationCanceledException("The original chat command was retired."); }
                    activity.Complete(HostOperationOutcome.Completed);
                }
                catch (OperationCanceledException) { activity.Complete(HostOperationOutcome.Cancelled); throw; }
                catch { activity.Complete(HostOperationOutcome.Failed); throw; }
            }
            stage = SessionFailureStage.Operation;
            var result = await (command?.Invoke() ?? run(body));
            message = !result.IsCommand;
            if (!message)
            {
                // The reply belongs to the chat the command was sent from, even if another chat is open now.
                stage = SessionFailureStage.Retention;
                var entry = await service.RetainKoraEntryAsync(admission, result.Retention, result.Outcome,
                    result.Title, result.Body, Live, lifetime.Token, RetainedSettingsLinks(result));
                stage = SessionFailureStage.Presentation;
                if (koraEntriesSession == target.Authority.SessionId) { koraEntries = koraEntries.Add(entry); }
                if (selected == target && composerBufferRevision == buffer && string.Equals(composerBody, body, StringComparison.Ordinal))
                {
                    composerBody = string.Empty;
                    RememberUnsent();
                }
                conversationStatus = string.Empty;
                await NameRetainedCommandAsync(admission, Live);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            OperationFailure(logger, SessionOperation.ChatCommand, stage, SessionFailureReason.Unknown, exception.GetType().Name);
            if (!Live() || selected?.Authority.SessionId != target.Authority.SessionId) { return; }
            SetConversationFailure(stage switch
            {
                SessionFailureStage.Admission when exception is KoraEntryCapacityException =>
                    "This conversation is full. The command didn't run. Start a new session to use it.",
                SessionFailureStage.Admission =>
                    "I couldn't verify this conversation, so the command didn't run. Reopen the session and check your message before sending it.",
                SessionFailureStage.Operation when exception is MainViewModel.ChatCommandBusyException =>
                    "I'm busy, so the command didn't run. Wait for the current work to finish, then choose Send.",
                SessionFailureStage.Presentation =>
                    "The reply was saved but couldn't be displayed. Reopen this session to see it. Don't repeat the command.",
                _ when SettingsFeedbackModel?.IsBuiltInHelp(body) == true =>
                    "I couldn't confirm the help reply. Reopen this session to check for it. If it's missing, send the help command again. No model is needed.",
                _ => "I couldn't confirm the command's result. Check the original conversation and the affected item before repeating it.",
            });
        }
        finally
        {
            conversationBusy = false;
            Notify();
        }
        if (message && SourceCurrent())
        { await SubmitModelConversationAsync(mode, CaptureConversationFeedbackSource()); }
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
            conversationStatus = "The reply to that spoken command could not be kept in its original session. Check the command's affected item before repeating it; its effect is not confirmed.";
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
                () => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control, lifetime.Token,
                RetainedSettingsLinks(reply));
            if (koraEntriesSession == admission.Request.SessionId) { koraEntries = koraEntries.Add(entry); }
            await NameRetainedCommandAsync(admission,
                () => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationStatus = "The command reply could not be kept in its original session. Check the command's affected item before repeating it; its effect is not confirmed.";
        }
        NotifyConversation();
    }

    private async Task NameRetainedCommandAsync(KoraEntryAdmission admission, Func<bool> admitted)
    {
        if (!admitted()) { return; }
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), admission.Request.SessionId,
            new(Guid.NewGuid()), admission.Request.Origin), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            var target = await service.ReadExactMetadataAsync(admission.Request.SessionId, lifetime.Token);
            if (target.Authority.Generation == admission.Generation && admitted())
            { await conversation!.NameFromPromptAsync(target, admission.Command, admission.Request.Origin, admitted, lifetime.Token); }
            activity.Complete(HostOperationOutcome.Completed);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            Failure(logger, exception.GetType().Name);
        }
    }

    private static SettingsLink[] RetainedSettingsLinks(ChatCommandResult reply) =>
        reply.Retention != KoraEntryRetention.Content ? [] : reply.Actions.Select(action =>
            action.Kind == ResponseActionKind.OpenSettings && action.SettingsPath is { } path
                ? new SettingsLink(action.Label, path)
                : throw new InvalidDataException("Only inert Settings navigation links can be retained with a command reply."))
            .ToArray();

    private void NotifyKoraEntries()
    {
        OnPropertyChanged(nameof(KoraEntries));
        OnPropertyChanged(nameof(LeadingKoraEntries));
        OnPropertyChanged(nameof(HasConversationContent));
        OnPropertyChanged(nameof(ComposerCommandOptions));
        OnPropertyChanged(nameof(HasComposerCommandOptions));
    }
}
