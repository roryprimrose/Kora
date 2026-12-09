using System.Diagnostics;

using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    internal ISessionQueueCancellationReviewPresenter.QueueCancellationDecision? CaptureQueueCancellationDecision(RequestOrigin origin)
    {
        if (!CanConfirmPendingCancellation || origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)) { return null; }
        var review = queueCancelReview!;
        var epoch = selectionEpoch;
        var subset = pendingCancellationEpoch;
        bool Current() => ReferenceEquals(queueCancelReview, review) && CancellationEligible(review.Queue, epoch, subset)
            && review.AdmissionRevision == access.ControlRevision && queueSnapshot?.Revision == review.Queue.Revision
            && queueSnapshot.DispatchControl == review.Queue.DispatchControl;
        var name = selected!.Metadata?.Name.Value ?? "Unnamed conversation";
        return new(review.Id, "Conversation: " + name + ". Cancel "
            + review.Entries.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " waiting messages? Nothing has been cancelled yet. Running work is not stopped; dependents stay blocked, not cancelled."
            + " Message text will not be spoken. Separately say session queue cancellation confirm or session queue cancellation discard.",
            Current, async (confirm, decisionOrigin, admitted, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (decisionOrigin != origin || !admitted() || !Current())
                { throw new OperationCanceledException("The native cancellation review changed."); }
                using var input = HostActivity.BeginOperation(HostActivityLayer.Desktop, HostOperation.Presentation, decisionOrigin);
                var answer = DecisionAnswer.Capture(review.Id, review.Queue.SessionId, review.Queue.Revision, review.ReviewOrigin, confirm);
                if (answer.AnswerChannel != decisionOrigin)
                { throw new InvalidOperationException("The answer channel must match the original user input."); }
                return answer.Accepted ? await ConfirmPendingCancellationAsync(answer.AnswerChannel, admitted)
                    : await DiscardPendingCancellationAsync(answer.AnswerChannel, admitted);
            }) { SessionId = review.Queue.SessionId, ReviewOrigin = review.ReviewOrigin, Revision = review.Queue.Revision };
    }

    internal Func<bool> CaptureQueueCancellationInputEligibility(bool requireIdle = true)
    {
        var body = composerBody;
        var queue = queueSnapshot;
        var subset = pendingCancellationEpoch;
        var selection = selectionEpoch;
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var review = queueCancelReview;
        var page = sessions;
        return () => !closed && !protectingComposer && !busy && !refreshingWork && !conversationBusy
            && (!requireIdle || !changingQueueControl) && selectionEpoch == selection
            && pendingCancellationEpoch == subset && ReferenceEquals(queueSnapshot, queue)
            && ReferenceEquals(queueCancelReview, review) && ReferenceEquals(sessions, page)
            && Interlocked.Read(ref composerBufferRevision) == buffer
            && string.Equals(composerBody, body, StringComparison.Ordinal);
    }

    internal async Task<bool> PrepareQueueCancellationAsync(SessionQueueCancellationPreparation preparation,
        Func<bool> admitted, CancellationToken token)
    {
        if (!CanRead || changingQueueControl || refreshingWork || conversationBusy)
        { throw new InvalidOperationException("Finish the original native operation before preparing cancellation."); }
        var prepared = false;
        var originalSelection = selectionEpoch;
        var originalQueue = queueSnapshot;
        var originalSubset = pendingCancellationEpoch;
        bool Original() => admitted() && !closed && access.ControlRevision == preparation.ControlRevision
            && selectionEpoch == originalSelection && ReferenceEquals(queueSnapshot, originalQueue)
            && pendingCancellationEpoch == originalSubset;
        ActivityLink[] links = HostActivity.Current?.Activity is { } cause ? [new(cause.Context)] : [];
        await RunAsync(async () =>
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            if (!Original()) { throw new OperationCanceledException("Original cancellation source changed."); }
            bool protectedComposer;
            try { protectedComposer = await ProtectComposerAsync(Original); }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                ReportComposerCloseFailure(exception);
                status = $"{AssistantNameDisplay.Current.Name} couldn't open the cancel review because the message box changed. Your unsent messages are kept. Check them, then try again.";
                return;
            }
            if (!protectedComposer)
            {
                status = string.Empty;
                return;
            }
            var originalInput = CaptureQueueCancellationInputEligibility(requireIdle: false);
            var session = preparation.Work.Session;
            var current = await service.ReadWorkAsync(session.Authority.SessionId, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (!Original() || !originalInput() || current.Session != session || current.Queue.Revision != preparation.Work.Queue.Revision
                || current.Queue.DispatchControl != preparation.Work.Queue.DispatchControl
                || !current.Queue.Entries.SequenceEqual(preparation.Work.Queue.Entries))
            { throw new OperationCanceledException("The original exact session, queue, run, pause or tasks changed. No partial preparation."); }
            var entries = SessionQueueCancellation.Select(current.Queue, preparation.Selection);
            LeaveListSearch();
            sessionFilter = SessionListFilter.All;
            if (selected != session)
            {
                ClearSelection();
                selected = session;
                sessions = new([session], null);
                RequestListReload();
                historySessionId = session.Authority.SessionId.Value.ToString("D");
                nameDraft = session.Metadata?.Name.Value ?? string.Empty;
            }
            ApplyWork(current, preparation.ControlRevision);
            OnPropertyChanged(nameof(SessionFilter));
            SetPendingCancellationEntries(entries.Select(entry => current.Queue.Entries.Single(
                original => original.Request.TaskId == entry.Request.TaskId)).ToArray());
            var selection = selectionEpoch;
            var body = composerBody;
            var buffer = Interlocked.Read(ref composerBufferRevision);
            queueCancellationAdmission = () => admitted() && !closed && selectionEpoch == selection
                && access.ControlRevision == preparation.ControlRevision
                && Interlocked.Read(ref composerBufferRevision) == buffer
                && string.Equals(composerBody, body, StringComparison.Ordinal);
            await ReviewPendingCancellationCoreAsync(cancellation.Token, preparation.Origin);
            prepared = true;
        }, activitySession: preparation.Work.Session.Authority.SessionId, dispatchControl: true,
            origin: preparation.Origin, activityLinks: links);
        return prepared && CanConfirmPendingCancellation;
    }
}
