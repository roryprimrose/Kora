using System.Globalization;

using Kora.Application.Presentation;
using Kora.Application.Hosting;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRetentionApplyReview? applyRetentionReview;
    private RequestOrigin applyRetentionOrigin = RequestOrigin.LocalUi;
    private Func<bool> applyRetentionAdmission = static () => true;
    public bool CanReviewRetentionApply => CanRefreshRetention && access.CanControl && retentionApply is not null
        && retentionReview is not { CommandOrigin: Kora.Core.Hosting.RequestOrigin.ActivatedVoice }
        && retentionObservation is { State.Perpetual: false, State.Purged: false, Removed: false, WorkHoldObserved: false }
        && RetentionSubjectMatches;
    public bool CanConfirmRetentionApply => CanReviewRetentionApply && applyRetentionReview is { } review
        && retentionApply!.IsPending(review) && applyRetentionAdmission();
    public string RetentionApplyPreview => applyRetentionReview is { } review
        ? DescribeRetentionApplication(review)
        : "Apply your current retention settings to this conversation now. Preview first, then confirm.";

    public Task ReviewRetentionApplyAsync(Func<bool>? presented = null) => RunAsync(() =>
        PrepareRetentionApplyAsync(RequestOrigin.LocalUi, presented ?? (static () => true), lifetime.Token), activitySession: retentionSubject);

    internal async Task<bool> ReviewRetentionApplyCommandAsync(SessionDispositionReviewCommand command,
        RequestOrigin origin, Func<bool> admitted, CancellationToken token)
    {
        if (!command.ApplyRetention || command.Confirm || command.StopRunningWork || command.Error is not null
            || !CanRefreshRetention || retentionObservation is not { } expected || !RetentionSubjectMatches
            || expected.State.SessionId.Value != command.SessionId || expected.Generation.Value != command.Generation
            || selected is { } target && (target.Metadata?.Revision.Value ?? 0) != command.MetadataRevision)
        { throw new InvalidOperationException("Refresh retention for the exact conversation first. Use its current ID, generation and metadata revision to review apply-now."); }
        await RunAsync(async () =>
        {
            await PrepareRetentionApplyAsync(origin, admitted, token, reviewedCommand: true);
            if (applyRetentionReview is not { } review || !MatchesDispositionCommand(command, review.Inventory))
            {
                ClearRetentionApplication();
                throw new InvalidOperationException("The conversation changed. Refresh its retention metadata and review apply-now again.");
            }
        }, activitySession: expected.State.SessionId, origin: origin);
        return CanConfirmRetentionApply;
    }

    private async Task PrepareRetentionApplyAsync(RequestOrigin origin, Func<bool> admitted,
        CancellationToken token, bool reviewedCommand = false)
    {
        ClearRetentionApplication();
        if (!reviewedCommand && retentionReview is { CommandOrigin: RequestOrigin.ActivatedVoice })
        { throw new InvalidOperationException("Original voice-origin retention cannot become apply-now authority. Start a fresh native metadata review."); }
        retentionReview = null;
        var expected = retentionObservation ?? throw new InvalidOperationException("Refresh the exact retention metadata first.");
        var epoch = selectionEpoch;
        var control = access.ControlRevision;
        var composer = Interlocked.Read(ref composerBufferRevision);
        bool Live() => !closed && access.CanControl && access.ControlRevision == control
            && selectionEpoch == epoch && RetentionSubjectMatches
            && Interlocked.Read(ref composerBufferRevision) == composer && !HasUnsentRetentionInput(expected.State.SessionId)
            && admitted();
        if (!Live()) { throw new InvalidOperationException("Unsent input is held. Explicitly resolve it before a fresh apply-now review."); }
        var review = await (retentionApply ?? throw new InvalidOperationException("Apply-now is unavailable."))
            .ReviewAsync(expected, Live, token);
        if (!Live()) { retentionApply.Discard(review); throw new OperationCanceledException("Original native selection changed."); }
        applyRetentionReview = review;
        applyRetentionOrigin = origin;
        applyRetentionAdmission = Live;
        status = "Nothing has changed yet. Check the preview, then confirm or cancel.";
    }

    internal ISessionDispositionReviewPresenter.SessionReviewDecision? CaptureRetentionApplyConfirmation(
        SessionDispositionReviewCommand command)
    {
        var review = applyRetentionReview;
        if (!command.ApplyRetention || !command.Confirm || command.StopRunningWork || command.Error is not null
            || review is null || !CanConfirmRetentionApply || !MatchesDispositionCommand(command, review.Inventory))
        { return null; }
        bool Current() => ReferenceEquals(applyRetentionReview, review) && !closed && access.CanControl
            && retentionApply!.IsPending(review) && applyRetentionAdmission();
        return new(DescribeRetentionApplication(review), Current, async (origin, admitted, token) =>
        {
            var confirmed = false;
            await RunAsync(async () =>
            {
                if (!Current() || !admitted())
                { throw new OperationCanceledException("The retention preview changed. Refresh and review again before confirming."); }
                await ConfirmRetentionApplyCoreAsync(review, admitted, token);
                confirmed = true;
            }, activitySession: review.Before.State.SessionId, origin: origin);
            return confirmed;
        })
        {
            ReadbackCompleted = () =>
            {
                if (!Current()) { throw new OperationCanceledException("The retention preview changed during readback."); }
                retentionApply!.CompleteVoiceReadback(review);
            },
        };
    }

    public void CancelRetentionApplication()
    {
        ClearRetentionApplication();
        NotifyRetention();
    }

    private void ClearRetentionApplication()
    {
        if (applyRetentionReview is { } review) { retentionApply?.Discard(review); }
        applyRetentionReview = null;
        applyRetentionOrigin = RequestOrigin.LocalUi;
        applyRetentionAdmission = static () => true;
    }

    public Task ConfirmRetentionApplyAsync() => RunAsync(async () =>
    {
        var review = applyRetentionReview ?? throw new InvalidOperationException("Preview one exact retention application first.");
        await ConfirmRetentionApplyCoreAsync(review, applyRetentionAdmission, lifetime.Token);
    }, activitySession: retentionSubject, origin: applyRetentionOrigin);

    private async Task ConfirmRetentionApplyCoreAsync(SessionRetentionApplyReview review,
        Func<bool> admitted, CancellationToken token)
    {
        if (!ReferenceEquals(applyRetentionReview, review))
        { throw new InvalidOperationException("Open a fresh apply-now preview before confirming."); }
        applyRetentionReview = null;
        var control = access.ControlRevision;
        var origin = ListReloadTrigger.Capture().Origin;
        if (review.Effect == SessionRetentionApplyEffect.Delete) { automaticChatCreationSuppressed = true; }
        var receipt = await retentionApply!.ConfirmAsync(review,
            () => !closed && access.CanControl && RetentionSubjectMatches
                && !HasUnsentRetentionInput(review.Before.State.SessionId) && admitted(), token);
        if (receipt.Effect != SessionRetentionApplyEffect.DeadlinesOnly)
        {
            revokeHistoryDetails?.Invoke(receipt.Retention.State.SessionId);
            revokeConversationDetails?.Invoke(receipt.Retention.State.SessionId);
            sessions = null;
            ClearSelection();
            RequestListReload();
        }
        else { retentionObservation = receipt.Retention; }
        status = string.Empty;
        if (receipt.Effect == SessionRetentionApplyEffect.Delete)
        { await ReplaceDeletedActiveChatAsync(review.Inventory.Session.Authority, control, origin, token); }
    }

    private bool HasUnsentRetentionInput(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session) =>
        selected?.Authority.SessionId == session && ComposerDirty
        || unsent.TryGetValue(session, out var buffer) && (buffer.Body.Length != 0 || buffer.Held || buffer.SourceHeld)
        || selected?.Authority.SessionId == session && (conversationHeld || conversationSourceHeld);

    private static string DescribeRetentionApplication(SessionRetentionApplyReview review) =>
        "Exact conversation: " + review.Before.State.SessionId.Value.ToString("D")
        + "\nOriginal meaningful activity: " + LocalTimeDisplay.Format(review.Before.State.LastMeaningfulActivity)
        + "\nArchive due: " + LocalTimeDisplay.Format(review.Before.State.ArchiveDue)
        + " -> " + LocalTimeDisplay.Format(review.After.ArchiveDue)
        + "\nDelete due: " + LocalTimeDisplay.Format(review.Before.State.DeleteDue)
        + " -> " + LocalTimeDisplay.Format(review.After.DeleteDue)
        + "\nFixed cutoff: " + LocalTimeDisplay.Format(review.Cutoff)
        + " | expires: " + LocalTimeDisplay.Format(review.ExpiresAt)
        + "\nSeparate confirmation will execute: " + review.Effect
        + (review.Effect == SessionRetentionApplyEffect.Delete
            ? "\n" + SessionDispositionPreview.Scope
            : review.Effect == SessionRetentionApplyEffect.Archive
                ? "\nArchive to Done; end session-scoped grant eligibility and reviewed session-memory use, clear host observations. Retain conversation bodies, attachment, saved history and independent Perpetual grants."
                : "\nChange only this conversation's snapshotted policy/deadlines. No immediate archival/deletion. Existing guarded future maintenance remains applicable.")
        + "\nInventory: messages " + review.Inventory.ConversationMessages.ToString(CultureInfo.InvariantCulture)
        + ", saved legacy drafts " + review.Inventory.SavedConversationDrafts.ToString(CultureInfo.InvariantCulture)
        + ", attachments " + review.Inventory.Attachments.ToString(CultureInfo.InvariantCulture)
        + ", screenshots " + review.Inventory.Screenshots.ToString(CultureInfo.InvariantCulture)
        + ", questions " + review.Inventory.Questions.ToString(CultureInfo.InvariantCulture)
        + ", scoped grants " + review.Inventory.ScopedGrants.ToString(CultureInfo.InvariantCulture)
        + ", observations " + review.Inventory.Observations.ToString(CultureInfo.InvariantCulture)
        + ", waits " + review.Inventory.Waits.ToString(CultureInfo.InvariantCulture)
        + ", provider overrides " + review.Inventory.ProviderProfiles.ToString(CultureInfo.InvariantCulture)
        + ". No live/queued/question/Unknown work or uncertain copy inventory may be confirmed.";
}
