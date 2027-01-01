using System.Globalization;
using System.Text;

using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;

using SessionReviewDecision = Kora.Application.Hosting.ISessionDispositionReviewPresenter.SessionReviewDecision;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionStopAndDeleteReview? stopAndDeleteReview;
    private Func<bool> stopAndDeleteAdmission = static () => false;
    private bool stopAndDeleteBusy;
    private bool stopAndDeleteAwaitingReceipt;
    private int stopAndDeleteSurfaceOpen;
    private long stopAndDeleteSurfaceEpoch;
    private long stopAndDeletePresentationEpoch;
    private string stopAndDeleteStatus = string.Empty;

    public string StopAndDeleteStatus => !closed && access.CanInspect ? stopAndDeleteStatus : string.Empty;
    public bool CanReviewStopAndDelete => !closed && access.CanInspect && access.CanControl
        && Volatile.Read(ref stopAndDeleteSurfaceOpen) == 1 && selected is { Authority.IsActive: true }
        && conversation is not null && !stopAndDeleteBusy && !protectingComposer && (!busy || conversationBusy);
    public bool CanConfirmStopAndDelete => CanReviewStopAndDelete && stopAndDeleteReview is not null && stopAndDeleteAdmission();
    public bool CanCancelStopAndDelete => !closed && access.CanInspect && (stopAndDeleteReview is not null || stopAndDeleteBusy);

    internal void SetStopAndDeleteSurfaceOpen(bool open)
    {
        Volatile.Write(ref stopAndDeleteSurfaceOpen, open ? 1 : 0);
        if (!open) { CancelStopAndDeleteReview(); Interlocked.Increment(ref stopAndDeleteSurfaceEpoch); }
        NotifyStopAndDelete();
    }

    public void CancelStopAndDeleteReview()
    {
        Interlocked.Increment(ref stopAndDeletePresentationEpoch);
        if (stopAndDeleteReview is { } review) { conversation?.DiscardStopAndDeleteReview(review); }
        stopAndDeleteReview = null;
        stopAndDeleteAdmission = static () => false;
        stopAndDeleteStatus = stopAndDeleteAwaitingReceipt
            ? $"Deletion cancelled. {AssistantNameDisplay.Current.Name} is still stopping the running work, but won't delete the conversation."
            : string.Empty;
        NotifyStopAndDelete();
    }

    public Task ReviewStopAndDeleteAsync() => PrepareStopAndDeleteAsync(RequestOrigin.LocalUi, static () => true, lifetime.Token);

    internal Func<Task> CaptureStopAndDeleteDecision()
    {
        var review = stopAndDeleteReview;
        return () => review is not null && ReferenceEquals(review, stopAndDeleteReview) && CanConfirmStopAndDelete
            ? ConfirmStopAndDeleteAsync() : Task.CompletedTask;
    }

    private async Task PrepareStopAndDeleteAsync(RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        if (!CanReviewStopAndDelete) { return; }
        CancelStopAndDeleteReview();
        var target = RequireSelected();
        var selection = selectionEpoch;
        var surface = Interlocked.Read(ref stopAndDeleteSurfaceEpoch);
        var presentation = Interlocked.Read(ref stopAndDeletePresentationEpoch);
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var control = access.ControlRevision;
        bool Live() => !closed && access.CanInspect && access.CanControl && access.ControlRevision == control
            && Volatile.Read(ref stopAndDeleteSurfaceOpen) == 1
            && Interlocked.Read(ref stopAndDeleteSurfaceEpoch) == surface
            && Interlocked.Read(ref stopAndDeletePresentationEpoch) == presentation
            && selectionEpoch == selection && selected == target
            && Interlocked.Read(ref composerBufferRevision) == buffer && admitted();
        stopAndDeleteBusy = true;
        NotifyStopAndDelete();
        try
        {
            if (conversationHeld || conversationSourceHeld || Encoding.UTF8.GetByteCount(composerBody) > 32768)
            { throw new InvalidOperationException("Unconfirmed or oversized input requires exact source recovery before deletion review."); }
            var input = composerBody;
            var review = await conversation!.ReviewStopAndDeleteAsync(target, origin, Live, token);
            if (!Live() || token.IsCancellationRequested)
            {
                conversation.DiscardStopAndDeleteReview(review);
                throw new OperationCanceledException("The exact native review source changed.");
            }
            var impact = review.Disposition;
            stopAndDeleteStatus = "Conversation: " + (target.Metadata?.Name.Value ?? SessionName.Default)
                + (review.Phase == SessionStopAndDeletePhase.Running
                    ? "\nStop this conversation's one reviewed running request, wait for its provider/tool resources to finish stopping, then delete this conversation."
                    : "\nThe previously reviewed work has physically stopped. This fresh review permits only logical deletion; it will not stop another request.")
                + "\nThe exact unsent/pending input below is discarded only after deletion is confirmed. Other conversations' input stays unchanged."
                + "\n--- input ---\n" + (input.Length == 0 ? "(empty)" : input) + "\n--- end input ---"
                + "\nRetained messages: " + impact.ConversationMessages.ToString(CultureInfo.InvariantCulture)
                + "; legacy saved text: " + impact.SavedConversationDrafts.ToString(CultureInfo.InvariantCulture)
                + "; attachments: " + impact.Attachments.ToString(CultureInfo.InvariantCulture)
                + "; screenshots: " + impact.Screenshots.ToString(CultureInfo.InvariantCulture)
                + "; session grants: " + impact.ScopedGrants.ToString(CultureInfo.InvariantCulture)
                + ".\n" + Kora.Core.Storage.SessionDispositionPreview.Scope
                + "\nIf stopping succeeds but deletion does not finish, work stays stopped and deletion is not confirmed. No undo, automatic repeat, secure physical erasure or remote deletion is promised."
                + "\nThis is review only. Cancel is the default. Separately choose Confirm stop and delete to proceed.";
            stopAndDeleteReview = review;
            stopAndDeleteAdmission = Live;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (!closed && access.CanInspect)
            { stopAndDeleteStatus = "The stop-and-delete review could not be prepared. The cause is unknown. Nothing was stopped or deleted. Refresh the conversation before starting a new review."; }
        }
        finally { stopAndDeleteBusy = false; NotifyStopAndDelete(); }
    }

    internal async Task<bool> ReviewStopAndDeleteCommandAsync(SessionDispositionReviewCommand command,
        RequestOrigin origin, Func<bool> admitted, Func<bool> nativeAdmission, CancellationToken token)
    {
        if (origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice))
        { throw new InvalidOperationException("Stop and delete requires original user input. No stop requested."); }
        var target = selected;
        if (target is null || target.Authority.SessionId.Value != command.SessionId
            || target.Authority.Generation.Value != command.Generation
            || (target.Metadata?.Revision.Value ?? 0) != command.MetadataRevision)
        { throw new InvalidOperationException("Select and inspect the exact named conversation first. This operation never replaces the selected target."); }
        await PrepareStopAndDeleteAsync(origin, () => admitted() && nativeAdmission(), token);
        return CanConfirmStopAndDelete;
    }

    internal SessionReviewDecision? CaptureStopAndDeleteConfirmation(SessionDispositionReviewCommand command)
    {
        var review = stopAndDeleteReview;
        if (!command.Confirm || command.Error is not null || !CanConfirmStopAndDelete || review is null
            || !MatchesDispositionCommand(command, review.Disposition))
        { return null; }
        bool Current() => ReferenceEquals(stopAndDeleteReview, review) && stopAndDeleteAdmission()
            && !closed && access.CanInspect && access.CanControl;
        var readback = "Stop only this conversation's reviewed work, wait for its actual owned resources, then "
            + DescribeDispositionReadback(review.Disposition)
            + "\nDiscard this exact unsent input only after confirmed deletion: " + (composerBody.Length == 0 ? "(empty)" : composerBody)
            + "\nIf stopping succeeds but deletion fails, work stays stopped. No automatic retry.";
        return new(readback, Current, async (origin, admitted, token) =>
        {
            if (!Current() || !admitted()) { throw new OperationCanceledException("The exact stop-and-delete review changed."); }
            return await ConfirmStopAndDeleteCoreAsync(origin, admitted, token);
        });
    }

    public Task ConfirmStopAndDeleteAsync() =>
        ConfirmStopAndDeleteCoreAsync(null, static () => true, lifetime.Token);

    private async Task<bool> ConfirmStopAndDeleteCoreAsync(RequestOrigin? confirmationOrigin,
        Func<bool> originalAdmission, CancellationToken token)
    {
        if (!CanConfirmStopAndDelete || stopAndDeleteReview is not { } review || !originalAdmission()) { return false; }
        var reviewAdmission = stopAndDeleteAdmission;
        bool Admitted() => reviewAdmission() && originalAdmission();
        var origin = confirmationOrigin ?? review.Origin;
        var target = selected;
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        bool PresentLive() => !closed && access.CanInspect && access.ControlRevision == control
            && selected == target && selectionEpoch == selection;
        stopAndDeleteReview = null;
        stopAndDeleteBusy = true;
        stopAndDeleteAwaitingReceipt = true;
        stopAndDeleteStatus = "Stopping the running work. The conversation isn't deleted yet.";
        NotifyStopAndDelete();
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), review.Disposition.Session.Authority.SessionId,
            new(Guid.NewGuid()), origin), HostActivityLayer.Desktop, HostOperation.Request);
        try
        {
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, token);
            automaticChatCreationSuppressed = true;
            var result = await conversation!.ConfirmStopAndDeleteAsync(review, Admitted, cancellation.Token, origin);
            stopAndDeleteAwaitingReceipt = false;
            var present = PresentLive();
            if (result.Outcome == SessionStopAndDeleteOutcome.Deleted)
            {
                var deleted = review.Disposition.Session.Authority;
                RetireUnsent(deleted.SessionId);
                if (present)
                {
                    sessions = null;
                    ClearSelection();
                }
                // Retirement itself can clear the selected row before the receipt reaches this presenter.
                if (present || selected is null && selectionEpoch == selection + 1)
                {
                    stopAndDeleteStatus = string.Empty;
                    await ReplaceDeletedActiveChatAsync(deleted, control, origin, cancellation.Token);
                    RequestListReload();
                }
                activity.Complete(HostOperationOutcome.Completed);
                return true;
            }
            if (!present) { return false; }
            stopAndDeleteStatus = result.Outcome switch
            {
                SessionStopAndDeleteOutcome.WorkStoppedNotDeleted => "The work stopped, but the conversation was not deleted. Refresh to inspect it, then start a fresh deletion review if needed.",
                SessionStopAndDeleteOutcome.StopUnconfirmed => $"{AssistantNameDisplay.Current.Name} asked the work to stop but isn't sure it has. The conversation wasn't deleted. Check it before trying again.",
                SessionStopAndDeleteOutcome.DeletionUnconfirmed => $"The work stopped, but {AssistantNameDisplay.Current.Name} isn't sure the conversation was deleted. Refresh the list to check before trying again.",
                _ => "Nothing was stopped or deleted. Refresh and review again if you still want to.",
            };
            if (result.Recovery is { } recovery) { stopAndDeleteStatus += "\nRecovery: " + recovery; }
            activity.Complete(HostOperationOutcome.Unknown);
            return false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            if (PresentLive())
            { stopAndDeleteStatus = $"{AssistantNameDisplay.Current.Name} isn't sure whether the work stopped or the conversation was deleted. Refresh the list to check before trying again."; }
            activity.Complete(exception is OperationCanceledException ? HostOperationOutcome.Cancelled : HostOperationOutcome.Failed);
            return false;
        }
        finally
        {
            stopAndDeleteAwaitingReceipt = false;
            stopAndDeleteBusy = false;
            Notify();
        }
    }

    private void NotifyStopAndDelete()
    {
        OnPropertyChanged(nameof(StopAndDeleteStatus));
        OnPropertyChanged(nameof(CanReviewStopAndDelete));
        OnPropertyChanged(nameof(CanConfirmStopAndDelete));
        OnPropertyChanged(nameof(CanCancelStopAndDelete));
    }
}
