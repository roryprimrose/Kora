using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    internal delegate Task<string> AttentionPlayback(SessionAttentionItem item, SessionAttentionContent content,
        Func<bool> admitted, Func<CancellationToken, Task> validate, CancellationToken token);

    private AttentionPlayback? playAttention;
    internal event Action<FreshSessionNotice>? NoticeRecorded
    {
        add { if (store is ISessionNoticeSource source) { source.NoticeRecorded += value; } }
        remove { if (store is ISessionNoticeSource source) { source.NoticeRecorded -= value; } }
    }

    internal long? NoticeAdmission => access.CanControl && access.CanInspect ? access.ControlRevision : null;

    internal Task StartNoticeSpeechAsync(FreshSessionNotice notice, Func<bool> admitted, Action start, CancellationToken token) =>
        ReadAsync(async () =>
        {
            var original = NoticeAdmission;
            bool Live() => original is not null && original == NoticeAdmission && admitted();
            if (store is not ISessionNoticeSource source || !Live())
            { throw new OperationCanceledException("Private notification speech was retired.", token); }
            await source.StartNoticeSpeechAsync(notice, Live, start, token).ConfigureAwait(false);
            return true;
        }, token);
    private readonly HashSet<(Guid Session, Guid Item, SessionAttentionKind Kind, long Revision)> highlighted = [];
    internal void BindAttentionPlayback(AttentionPlayback playback) => playAttention = playback;
    public bool SupportsAttention => store is ISessionAttentionStore;
    public bool SupportsOutputVisibility => store is ISessionOutputVisibilityStore;
    private ISessionOutputVisibilityStore OutputVisibility => store as ISessionOutputVisibilityStore
        ?? throw new InvalidOperationException("The session store cannot track displayed output.");

    public Task<IReadOnlyDictionary<HostId<SessionIdentity>, HostId<RequestIdentity>>> ReadUnseenOutputsAsync(
        CancellationToken token) => ReadAsync(() => OutputVisibility.ReadUnseenOutputsAsync(token), token);

    public async Task<bool> MarkOutputVisibleAsync(SessionWorkspaceEntry target, ConversationMessage answer,
        Func<bool> visible, CancellationToken token)
    {
        var control = access.ControlRevision;
        bool Current() => access.CanInspect && access.CanControl && access.ControlRevision == control && visible();
        var audit = await ReadAsync(() => OutputVisibility.MarkOutputVisibleAsync(target, answer, Current, token),
            token, committedAuditSequence: static sequence => sequence).ConfigureAwait(false);
        return audit.HasValue;
    }

    private ISessionAttentionStore Attention => store as ISessionAttentionStore
        ?? throw new InvalidOperationException("Session notifications aren't available from this store.");

    public async Task<IReadOnlyList<SessionAttentionItem>> ReadAttentionAsync(Func<bool> admitted, CancellationToken token)
    {
        if (!admitted()) { throw new InvalidOperationException("Session access changed. Open Sessions again."); }
        var rows = await ReadAsync(() => Attention.ReadAttentionAsync(token), token).ConfigureAwait(false);
        if (!admitted()) { throw new InvalidOperationException("Session access changed. Open Sessions again."); }
        return rows;
    }

    public async Task<bool> IsAttentionCurrentAsync(SessionAttentionItem item, Func<bool> admitted, CancellationToken token) =>
        admitted() && (await ReadAttentionAsync(admitted, token).ConfigureAwait(false)).Contains(item);

    public SessionAttentionDigest? TakeAttentionDigest(IReadOnlyList<SessionAttentionItem> items)
    {
        if (!access.CanInspect || !access.CanControl) { return null; }
        static (Guid, Guid, SessionAttentionKind, long) Key(SessionAttentionItem item) =>
            (item.Target.Authority.SessionId.Value, item.ItemId, item.Kind,
                item.Kind == SessionAttentionKind.Question ? item.Revision : item.PresentationRevision);
        lock (highlighted)
        {
            highlighted.IntersectWith(items.Select(Key));
            return SessionAttentionDigest.Create(items.Where(item => highlighted.Add(Key(item))));
        }
    }

    public async Task<SessionAttentionContent> ReadAttentionContentAsync(SessionAttentionItem item,
        Func<bool> admitted, CancellationToken token)
    {
        if (!admitted() || !item.Supports(SessionAttentionAction.Listen))
        { throw new InvalidOperationException("Select a current reply or notification in Sessions."); }
        var content = await ReadAsync(() => Attention.ReadAttentionContentAsync(item, token), token).ConfigureAwait(false);
        if (!admitted() || content.Request.SessionId != item.Target.Authority.SessionId || content.Request.RequestId.Value != item.ItemId)
        { throw new InvalidOperationException("The selected notification changed. Open Sessions again."); }
        return content.Blocked is { } blocked
            ? new(content.Request, AutomationDispatcher.DescribeIssue(blocked) ?? item.Summary)
            : content;
    }

    public async Task<string> ActOnAttentionAsync(SessionAttentionItem item, SessionAttentionAction action,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        var input = HostActivity.RequireCurrent();
        var revision = access.ControlRevision;
        bool Current() => !input.Activity!.IsStopped && access.CanInspect && access.CanControl
            && revision == access.ControlRevision && admitted();
        if (input.Request.Origin != origin || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || input.Request.InvocationId is not null || !item.Supports(action) || !Current())
        { throw new InvalidOperationException("Choose a current notification using the original private input."); }
        var request = new HostRequest(new(Guid.NewGuid()), item.Target.Authority.SessionId, new(Guid.NewGuid()), origin);
        using var operation = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Presentation,
            [new(input.Activity!.Context)]);
        try
        {
            var content = await ReadAttentionContentAsync(item, Current, token);
            string result;
            if (action == SessionAttentionAction.Listen)
            {
                var playback = playAttention ?? throw new InvalidOperationException("Playback isn't available. Read the item in Sessions.");
                async Task Validate(CancellationToken cancellation)
                {
                    if (await ReadAttentionContentAsync(item, Current, cancellation).ConfigureAwait(false) != content)
                    { throw new InvalidOperationException("The selected reply changed. Choose it again in Sessions."); }
                }
                result = await playback(item, content, Current, Validate, token);
            }
            else if (action == SessionAttentionAction.Review)
            {
                ConversationAnswerReviewCursor? cursor = null;
                do
                {
                    var page = await ReadAsync(() => AnswerReviews.ReadAnswerReviewsAsync(item.Target,
                        ConversationAnswerReviewFilter.NotMarkedReviewed, cursor, 50, token), token).ConfigureAwait(false);
                    if (!Current()) { throw new InvalidOperationException("Private session access changed."); }
                    if (page.Rows.SingleOrDefault(row => row.RequestId.Value == item.ItemId
                        && row.MessageRevision == item.Revision && row.ReviewRevision == item.ReviewRevision) is { } answer)
                    {
                        await SetAnswerReviewedAsync(page, answer, true, Current, token).ConfigureAwait(false);
                        operation.Complete(HostOperationOutcome.Completed);
                        return "Answer marked reviewed.";
                    }
                    cursor = page.Next;
                } while (cursor is not null);
                throw new InvalidOperationException("The answer changed. Select it again in Sessions.");
            }
            else
            {
                if (!await ControlAsync(request.SessionId, origin,
                    (control, eligible) => Attention.ChangeAttentionAsync(control, item, action, eligible, token),
                    token, Current, existingSubject: true, terminalCommitted: true, originalRequest: request,
                    finalizeIncompleteOnFailure: true).ConfigureAwait(false))
                { throw new InvalidOperationException("The change couldn't be confirmed. Check Sessions."); }
                result = action == SessionAttentionAction.Snooze ? "Snoozed for 15 minutes." : "Notification dismissed.";
            }
            operation.Complete(HostOperationOutcome.Completed);
            return result;
        }
        catch (OperationCanceledException) { operation.Complete(HostOperationOutcome.Cancelled); throw; }
        catch { operation.Complete(HostOperationOutcome.Failed); throw; }
    }
}
