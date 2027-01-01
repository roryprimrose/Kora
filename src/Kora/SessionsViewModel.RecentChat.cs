using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    /// <summary>
    /// The presented ordinary list, so the workbench attempts automatic selection once per list change.
    /// Null during name search, where matches are never chosen for the user.
    /// </summary>
    internal object? AutomaticSelectionSource => contentSearchUsed || listSearchMode || sessions is null ? null : (sessions, EffectiveSessionFilter);

    private Func<ListReloadTrigger, Task>? automaticChatSelection;
    private Task automaticChatSelectionOperation = Task.CompletedTask;
    private bool automaticChatCreationSuppressed;

    /// <summary>Binds the presenting chat workbench, which keeps a chat selected while its list has one.</summary>
    internal void BindAutomaticChatSelection(Func<ListReloadTrigger, Task> select) => automaticChatSelection = select;

    /// <summary>Unbinds only the workbench that is leaving; a newer binding is kept.</summary>
    internal void ReleaseAutomaticChatSelection(Func<ListReloadTrigger, Task> select)
    {
        if (automaticChatSelection == select) { automaticChatSelection = null; }
    }

    private Task SelectChatWhenClearedAsync(ListReloadTrigger? trigger = null)
    {
        if (closed || stopAndDeleteBusy || contentSearchUsed || listSearchMode || selected is not null || retentionSubject is not null
            || automaticChatSelection is not { } select) { return Task.CompletedTask; }
        var selection = select(trigger ?? ListReloadTrigger.Native);
        TrackAutomaticChatSelection(selection);
        return selection;
    }

    private void TrackAutomaticChatSelection(Task selection)
    {
        if (!selection.IsCompleted)
        {
            automaticChatSelectionOperation = automaticChatSelectionOperation.IsCompleted
                ? selection : Task.WhenAll(automaticChatSelectionOperation, selection);
        }
    }

    /// <summary>
    /// Opens the most recently active presented chat when none is selected, so the chat can accept a message.
    /// With no Active chat on the loaded ordinary page, starts a New chat through the audited create path.
    /// <paramref name="anyLifecycle"/> lets an expanded Done-filtered list open its most recent Done row instead.
    /// </summary>
    public Task OpenMostRecentChatAsync(bool anyLifecycle = false) =>
        OpenMostRecentChatAsync(ListReloadTrigger.Native, anyLifecycle);

    internal Task OpenMostRecentChatAsync(ListReloadTrigger trigger, bool anyLifecycle = false)
    {
        var selection = OpenMostRecentChatCoreAsync(trigger, anyLifecycle);
        TrackAutomaticChatSelection(selection);
        return selection;
    }

    private async Task OpenMostRecentChatCoreAsync(ListReloadTrigger trigger, bool anyLifecycle)
    {
        if (closed || selected is not null || listSearchMode || retentionSubject is not null || conversation is null || !CanRead) { return; }
        if (!HasSessionListPage) { await RefreshAsync(); }
        if (closed || selected is not null || !HasSessionListPage) { return; }
        // Creation is bounded: once the loaded page holds an Active chat, no further chat is created.
        var browsingDone = anyLifecycle && EffectiveSessionFilter == SessionListFilter.Done;
        if (!automaticChatCreationSuppressed && !browsingDone && !listSearchMode && access.CanControl && sessions is { } page
            && !page.Records.Any(entry => entry.Authority.IsActive))
        {
            SessionWorkspaceEntry? created = null;
            await RunAsync(async () =>
            {
                if (!await ProtectComposerAsync()) { return; }
                if (!automaticChatCreationSuppressed && selected is null
                    && !await service.HasListedActiveChatAsync(lifetime.Token)
                    && !automaticChatCreationSuppressed && selected is null)
                { created = await CreateNewChatAsync(trigger, () => !automaticChatCreationSuppressed, lifetime.Token, onlyIfNoActive: true); }
            }, origin: trigger.Origin, activityLinks: trigger.Links, creatingChat: true);
            if (created is not null || status.Length != 0) { return; }
        }
        SessionWorkspaceEntry? recent = null;
        await RunAsync(async () =>
        {
            var rows = Sessions.Where(entry => entry.Authority.IsActive).ToArray();
            if (rows.Length == 0 && anyLifecycle) { rows = [.. Sessions]; }
            var latest = DateTimeOffset.MinValue;
            foreach (var entry in rows)
            {
                // Passive retention observation: reading it never renews the session's activity.
                var activity = (await service.ReadRetentionAsync(entry.Authority.SessionId, lifetime.Token)).State.LastMeaningfulActivity;
                if (recent is null || activity > latest) { (recent, latest) = (entry, activity); }
            }
        }, origin: trigger.Origin, activityLinks: trigger.Links);
        if (recent is not null && selected is null && Sessions.Contains(recent))
        {
            await OpenAsync(recent, trigger);
            if (selected == recent && CanCompose && trigger.Origin == RequestOrigin.ActivatedVoice)
            {
                status = recent.Authority.IsActive
                    ? $"{AssistantNameDisplay.Current.Name} opened the most recent active conversation."
                    : $"{AssistantNameDisplay.Current.Name} opened the most recent done conversation.";
                OnPropertyChanged(nameof(Status));
            }
        }
    }
}
