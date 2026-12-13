using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    public Task ReadRequestEvidenceAsync(ConversationMessage message, Func<bool> nativeAdmission,
        SessionEvidenceDetail? previous = null, Action<Action>? presentDetails = null) =>
        ReadRequestEvidenceAsync(message, nativeAdmission, RequestOrigin.LocalUi, null, previous, presentDetails: presentDetails);

    internal (ConversationMessage Message, Func<bool> IsCurrent)? CaptureRequestAuditSource(Func<bool> admitted)
    {
        var target = selected;
        var page = conversationPage;
        var completed = completedConversationMessage;
        var tail = conversationTailRevision;
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        ConversationMessage? Latest() => ObservedConversationMessages.MaxBy(message => message.Sequence);
        var message = Latest();
        bool Current() => admitted() && CanPresentDetails && !conversationSourceHeld
            && target is not null && selected == target && epoch == selectionEpoch
            && control == access.ControlRevision && ReferenceEquals(page, conversationPage)
            && ReferenceEquals(completed, completedConversationMessage) && tail == conversationTailRevision
            && ReferenceEquals(message, Latest());
        return CanReadConversation && page is not null && message is not null && Current()
            ? (message, Current) : null;
    }

    internal async Task<SessionEvidenceDetail?> ReadRequestEvidenceAsync(ConversationMessage message, Func<bool> admission,
        RequestOrigin origin, IEnumerable<System.Diagnostics.ActivityLink>? activityLinks,
        SessionEvidenceDetail? previous = null, Func<bool>? sourceAdmission = null, Action<Action>? presentDetails = null)
    {
        SessionEvidenceDetail? result = null;
        await RunConversationAsync(async (target, live) =>
        {
            var epoch = selectionEpoch;
            var control = access.ControlRevision;
            var searchEpoch = conversationSearchEpoch;
            var searchMatch = ConversationSearchMessages.Any(record => ReferenceEquals(record, message));
            var originalAdmission = previous?.RequestAdmission;
            bool Current() => live() && admission() && (sourceAdmission?.Invoke() ?? true) && (originalAdmission?.Invoke() ?? true)
                && (!searchMatch || conversationSearchEpoch == searchEpoch)
                && ObservedConversationMessages.Concat(ConversationSearchMessages).Any(record => ReferenceEquals(record, message));
            if (!Current() || message.Request.SessionId != target.Authority.SessionId)
            { throw new InvalidOperationException("Select an actual current retained message before reading its request audit."); }
            if (previous is not null && (!ReferenceEquals(previous.RequestMessage, message)
                || !EvidenceDetailCurrent(previous, target, epoch, control) || previous.Page.Cursor is null))
            { throw new InvalidOperationException("This exact request-audit snapshot cannot continue. Read its message audit explicitly again."); }

            await conversation!.ReadDetailAsync(target, message, Current, lifetime.Token);
            var page = await evidence.QueryAsync(new()
            {
                Source = EvidenceSource.AuthorityAudit,
                SessionId = message.Request.SessionId,
                RequestId = message.Request.RequestId,
                TaskId = message.Request.TaskId,
            }, previous?.Page.Cursor, lifetime.Token);
            await conversation.ReadDetailAsync(target, message, Current, lifetime.Token);
            if (!Current()) { throw new OperationCanceledException("The original message request-audit selection was retired."); }

            var snapshot = new SessionEvidenceDetail(EvidenceSource.AuthorityAudit, page, message)
            { RequestAdmission = originalAdmission ?? sourceAdmission ?? Current };
            if (evidenceDetails.Count == 8) { evidenceDetails.RemoveAt(0); }
            evidenceDetails.Add(snapshot);
            var presented = false;
            void Present()
            {
                var presentation = PresentEvidencePageResult(snapshot, target, epoch, control);
                conversationStatus = presentation.Status;
                presented = presentation.Presented;
            }
            if (presentDetails is null) { Present(); }
            else { presentDetails(Present); }
            if (presented && Current() && page.Status == EvidencePageStatus.Available
                && page.UnavailableSources.Count == 0)
            { result = snapshot; }
        }, sourceRead: true, searchDetailEpoch:
            ConversationSearchMessages.Any(record => ReferenceEquals(record, message)) ? conversationSearchEpoch : null,
            origin: origin, activityLinks: activityLinks);
        return result;
    }
}
