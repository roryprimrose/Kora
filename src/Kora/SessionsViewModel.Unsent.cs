using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private const string DiscardThisPrompt = "Discard the message you haven't sent? Choose Cancel to keep it.";
    private static string UnsavedDiscardPrompt => $"{AssistantNameDisplay.Current.Name} couldn't save a message you haven't sent, so closing will lose it. Choose Discard to close anyway, or Cancel to keep it.";
    private static string UnsentHeldStatus => $"Your unsent message is kept, but {AssistantNameDisplay.Current.Name} isn't sure whether it was already sent. Check the conversation before sending it.";
    private readonly Dictionary<HostId<SessionIdentity>, UnsentMessage> unsent = [];
    private readonly HashSet<HostId<SessionIdentity>> savedUnsentSessions = [];
    private readonly HashSet<HostId<SessionIdentity>> savedUnsentChecked = [];
    private long savedUnsentRevision = -1;
    private long savedComposerRevision = -1;
    private HostId<SessionIdentity>? composerSession;
    private WorkSessionAuthorization? composerAuthority;
    private long composerControl;
    private long unsentRevision;
    private Task closeSaves = Task.CompletedTask;
    internal string DiscardPrompt { get; private set; } = DiscardThisPrompt;
    internal bool HasUnsentMessages => ComposerDirty || unsent.Values.Any(value => value.Body.Length != 0);
    private bool HasArchivedInput => selected is { Authority.IsActive: false } target
        && unsent.TryGetValue(target.Authority.SessionId, out var value) && value.Authority == target.Authority
        && value.Control == access.ControlRevision && value.Body.Length != 0;

    /// <summary>Whether closing needs to save: unsent text, or a saved copy that the cleared composer must now remove.</summary>
    internal bool NeedsUnsentSave => (HasUnsentMessages
            || unsent.Values.Any(value => savedUnsentSessions.Contains(value.Authority.SessionId)))
        && (savedUnsentRevision != unsentRevision || savedComposerRevision != Interlocked.Read(ref composerBufferRevision));

    // A hold protects unsent text from being retargeted or discarded; a held conversation without text has nothing to lose.
    private bool HasHeldUnsentText => ComposerDirty && (conversationHeld || conversationSourceHeld)
        || unsent.Values.Any(value => value.Body.Length != 0 && (value.Held || value.SourceHeld));

    private sealed record UnsentMessage(WorkSessionAuthorization Authority, long Control, string Body, bool Held, bool SourceHeld,
        bool ReplyRequired, WorkSessionAuthorization? ArchivedFrom = null);

    private void RememberUnsent()
    {
        if (closed || !access.CanInspect || selected is not { Authority.IsActive: true } target || composerSession != target.Authority.SessionId
            || composerControl != access.ControlRevision) { return; }
        conversationSourceHeld |= composerAuthority != target.Authority;
        var value = new UnsentMessage(target.Authority, access.ControlRevision, composerBody, conversationHeld, conversationSourceHeld, assistantReply);
        if (!unsent.TryGetValue(target.Authority.SessionId, out var previous) || previous != value)
        {
            unsent[target.Authority.SessionId] = value;
            unsentRevision++;
        }
    }

    private void RestoreUnsent()
    {
        if (closed || !access.CanInspect)
        {
            ClearUnsent();
            composerBody = string.Empty;
            composerSession = null;
            return;
        }
        if (composerControl != 0 && composerControl != access.ControlRevision)
        {
            ClearUnsent();
            composerBody = string.Empty;
            composerSession = null;
        }
        if (selected is not { } target) { return; }
        if (composerSession == target.Authority.SessionId)
        {
            if (!conversationSourceHeld && composerAuthority != target.Authority)
            { conversationStatus = UnsentHeldStatus; }
            conversationSourceHeld |= composerAuthority != target.Authority;
            return;
        }
        composerSession = target.Authority.SessionId;
        composerAuthority = target.Authority;
        composerControl = access.ControlRevision;
        if (!target.Authority.IsActive) { return; }
        if (!unsent.TryGetValue(target.Authority.SessionId, out var value)) { return; }
        if (value.Control != access.ControlRevision)
        {
            if (unsent.Remove(target.Authority.SessionId)) { unsentRevision++; }
            return;
        }
        if (value.ArchivedFrom is not null) { return; }
        composerBody = value.Body;
        assistantReply = value.ReplyRequired;
        conversationHeld = value.Held;
        conversationSourceHeld = value.SourceHeld || value.Authority != target.Authority;
        if (conversationHeld || conversationSourceHeld)
        { conversationStatus = UnsentHeldStatus; }
    }

    internal void RetireUnsent(HostId<SessionIdentity> session)
    {
        if (unsent.Remove(session)) { unsentRevision++; }
        if (composerSession == session) { ClearConversation(preserveUnsent: false); }
    }

    internal Func<bool> CaptureLifecycleInput(WorkSessionAuthorization target)
    {
        var revision = Interlocked.Read(ref unsentRevision);
        var input = SessionLifecycleInputRevision;
        var control = access.ControlRevision;
        if (selected?.Authority.SessionId == target.SessionId
            && (selected.Authority != target || conversationHeld || conversationSourceHeld || assistantReply)
            || unsent.TryGetValue(target.SessionId, out var value)
            && (value.Authority != target || value.Control != control || value.Held || value.SourceHeld || value.ReplyRequired))
        { return static () => false; }
        return () => !closed && access.CanInspect && access.CanControl && control == access.ControlRevision
            && revision == Interlocked.Read(ref unsentRevision) && input == SessionLifecycleInputRevision;
    }

    // Only a committed immediate successor can inherit the text. Never carry the old composer or a reply binding.
    private void AdvanceUnsent(WorkSessionAuthorization successor)
    {
        var session = successor.SessionId;
        if (unsent.TryGetValue(session, out var value))
        {
            if (value.Authority.Generation.Value >= successor.Generation.Value) { return; }
            if (closed || !access.CanInspect || !access.CanControl || value.Control != access.ControlRevision
                || value.Authority.Generation.Value != successor.Generation.Value - 1
                || value.Authority.IsActive == successor.IsActive || value.Held || value.SourceHeld || value.ReplyRequired)
            {
                RetireUnsent(session);
                return;
            }
            unsent[session] = value with { Authority = successor, ArchivedFrom = successor.IsActive ? null : value.Authority };
            unsentRevision++;
        }
        if (composerSession == session) { ClearConversation(preserveUnsent: false); }
    }

    private void ClearUnsent()
    {
        if (unsent.Count == 0) { return; }
        unsent.Clear();
        unsentRevision++;
    }

    internal Func<bool> CaptureUnsentShutdownEligibility(bool exitWithoutDisclosure = false)
    {
        var admitted = CanRead && access.CanControl || exitWithoutDisclosure && access.CanReviewApplicationExit;
        var control = access.ControlRevision;
        var selection = selectionEpoch;
        var target = selected;
        var page = sessions;
        var revision = Interlocked.Read(ref composerBufferRevision);
        var buffers = unsentRevision;
        // Shutdown closes host input before joining resources. The receipt uses the captured private
        // control revision, not CanInspect, which is also closed by that same voluntary operation.
        return () => admitted && !closed && access.ControlRevision == control && selectionEpoch == selection && selected == target
            && ReferenceEquals(sessions, page)
            && !busy && !protectingComposer && !refreshingWork && !conversationBusy
            && (!HasUnsentMessages || savedUnsentRevision == unsentRevision)
            && Interlocked.Read(ref composerBufferRevision) == revision && unsentRevision == buffers;
    }

    internal async Task<bool> ConfirmUnsentDiscardAsync(bool all, Func<bool>? presented = null)
    {
        if (!CanRead || !access.CanControl) { return false; }
        RememberUnsent();
        if (all && HasHeldUnsentText)
        { throw new InvalidOperationException("Unconfirmed conversation source or submission remains held. Inspect exact receipts before voluntary shutdown."); }
        if (all ? !HasUnsentMessages : !ComposerDirty) { return true; }
        var revision = access.ControlRevision;
        var selection = selectionEpoch;
        var target = selected;
        var page = sessions;
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var buffers = unsentRevision;
        bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == revision
            && selectionEpoch == selection && selected == target && Interlocked.Read(ref composerBufferRevision) == buffer
            && ReferenceEquals(sessions, page)
            && unsentRevision == buffers
            && (!all || !HasHeldUnsentText) && presented?.Invoke() != false;
        protectingComposer = true;
        Notify();
        try
        {
            if (!Current()) { throw new OperationCanceledException("Unsent input changed before discard review."); }
            var decision = DecideComposerDraft is null ? ComposerDraftDecision.Cancel : await DecideComposerDraft();
            if (!Current() || decision != ComposerDraftDecision.Discard) { return false; }
            Interlocked.Increment(ref composerBufferRevision);
            RetireComposerRequest();
            if (all) { ClearUnsent(); composerBody = string.Empty; }
            return true;
        }
        finally { FinishProtectingComposer(); }
    }

    /// <summary>Saves every session's unsent text before its conversation closes. Asks to discard only text that couldn't be saved.</summary>
    internal Task<bool> SaveUnsentForCloseAsync()
    {
        var save = SaveUnsentForCloseCoreAsync();
        if (!save.IsCompleted) { closeSaves = closeSaves.IsCompleted ? save : Task.WhenAll(closeSaves, save); }
        return save;
    }

    /// <summary>Waits for store work that can outlive <see cref="Close"/>: list reloads, automatic selection and close saves.</summary>
    internal async Task JoinStoreWorkAsync()
    {
#pragma warning disable VSTHRD003 // Joins only store work this model started, so the owner can release the store.
        await ListReloadOperation;
        await OutputVisibilityOperation;
        await automaticChatSelectionOperation;
        await ContinuationInspection;
        await JoinContentSearchAsync();
        // The close save's caller already observed and reported its outcome; this join only waits for the store release.
        await closeSaves.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
#pragma warning restore VSTHRD003
    }

    private async Task<bool> SaveUnsentForCloseCoreAsync()
    {
        if (!CanRead || !access.CanControl) { return false; }
        RememberUnsent();
        var control = access.ControlRevision;
        var pending = unsent.Values.Where(value => value.Control == control
            && (value.Body.Length != 0 || savedUnsentSessions.Contains(value.Authority.SessionId))).ToArray();
        var selection = selectionEpoch;
        var target = selected;
        var page = sessions;
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var buffers = unsentRevision;
        bool Current() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && selectionEpoch == selection && selected == target && Interlocked.Read(ref composerBufferRevision) == buffer
            && ReferenceEquals(sessions, page) && unsentRevision == buffers;
        protectingComposer = true;
        Notify();
        try
        {
            var unsaved = false;
            foreach (var value in pending)
            {
                if (await SaveUnsentAsync(value, Current)) { continue; }
                if (value.Body.Length == 0)
                {
                    ReportNavigationStatus("The earlier saved message couldn't be cleared. Check the conversation before closing.");
                    return false;
                }
                unsaved = true;
            }
            if (!Current()) { return false; }
            if (unsaved || HasUnsentMessages && unsent.Values.Any(value => value.Body.Length != 0 && value.Control != control))
            {
                DiscardPrompt = UnsavedDiscardPrompt;
                var decision = DecideComposerDraft is null ? ComposerDraftDecision.Cancel : await DecideComposerDraft();
                if (!Current() || decision != ComposerDraftDecision.Discard) { return false; }
            }
            savedUnsentRevision = unsentRevision;
            savedComposerRevision = Interlocked.Read(ref composerBufferRevision);
            return true;
        }
        finally { DiscardPrompt = DiscardThisPrompt; FinishProtectingComposer(); }
    }

    private void FinishProtectingComposer()
    {
        protectingComposer = false;
        Notify();
        if (listReloadPending && !closed) { Avalonia.Threading.Dispatcher.UIThread.Post(StartListReload); }
    }

    private async Task<bool> SaveUnsentAsync(UnsentMessage value, Func<bool> admitted)
    {
        var session = value.Authority.SessionId;
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            if (value.ArchivedFrom is { } previous)
            { await service.SaveUnsentAsync(value.Authority, value.Body, admitted, lifetime.Token, previous); }
            else
            {
                await (conversation ?? throw new InvalidOperationException("Conversations are unavailable."))
                    .SaveUnsentAsync(value.Authority, value.Body, admitted, lifetime.Token);
            }
            if (value.Body.Length == 0) { savedUnsentSessions.Remove(session); }
            else { savedUnsentSessions.Add(session); }
            activity.Complete(HostOperationOutcome.Completed);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            return false;
        }
    }

    // Brings back text saved when Kora last closed; false when it couldn't be read. Once checked, this session's text in memory is authoritative.
    private async Task<bool> RestoreSavedUnsentAsync(SessionWorkspaceEntry target, Func<bool> live)
    {
        var session = target.Authority.SessionId;
        if (!access.CanControl || ComposerDirty || conversationHeld || !target.Authority.IsActive || composerSession != session
            || unsent.TryGetValue(session, out var existing) && existing.Body.Length != 0
            || !savedUnsentChecked.Add(session)) { return true; }
        try
        {
            var body = await conversation!.ReadSavedUnsentAsync(target, live, lifetime.Token);
            if (body is null || !live() || ComposerDirty) { return true; }
            composerBody = body;
            savedUnsentSessions.Add(session);
            Interlocked.Increment(ref composerBufferRevision);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            Failure(logger, exception.GetType().Name);
            return false;
        }
    }
}
