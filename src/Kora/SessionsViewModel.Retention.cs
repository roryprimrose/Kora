using System.Globalization;

using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private SessionRetentionObservation? retentionObservation;
    private RetentionReview? retentionReview;
    private HostId<SessionIdentity>? retentionSubject;
    private bool listedRetention;
    internal bool HasRetentionTarget => selected is not null || retentionSubject is not null;

    private sealed record RetentionReview(SessionRetentionObservation Observation, bool Keep,
        long SelectionEpoch, long ControlRevision, RequestOrigin? CommandOrigin = null);

    public string RetentionStatus => retentionObservation is { } observed
        ? DescribeRetention(observed)
        : "Refresh the session to see when it will be archived or deleted.";
    public string RetentionHeading => !closed && access.CanInspect && selected is null && retentionSubject is { } subject
        ? $"How long to keep conversation {subject.Value:D}" : "How long to keep this conversation";

    public string RetentionPreview => retentionReview is { } review
        ? (review.Keep ? "Confirm to keep this session: it won't be archived or deleted automatically."
            : "Confirm to use normal retention: this session may be archived or deleted soon, including if it's already due.")
            + "\n" + DescribeRetention(review.Observation)
            + (review.CommandOrigin is { } origin
                ? "\nOpened by a command (" + origin + "). Nothing has changed yet; confirm here to change it."
                : "")
        : $"Keep stops this session being archived or deleted automatically. It doesn't give {AssistantNameDisplay.Current.Name} any extra permissions.";

    public bool CanReadExactRetention => CanRead
        && SessionListSearch.IsValid(SessionListSearchKind.ExactId, SessionListFilter.All, historySessionId);
    public bool CanReadListedRetention => CanRead && listSearchKind == SessionListSearchKind.ExactId
        && SessionListSearch.IsValid(SessionListSearchKind.ExactId, SessionListFilter.All, listQuery);
    public bool CanRefreshRetention => CanRead && HasRetentionTarget;
    public bool CanKeepSession => CanRefreshRetention && access.CanControl
        && retentionObservation is { State.Perpetual: false, State.Purged: false, Removed: false }
        && RetentionSubjectMatches;
    public bool CanUseOrdinaryRetention => CanRefreshRetention && access.CanControl
        && retentionObservation is { State.Perpetual: true, State.Purged: false, Removed: false }
        && RetentionSubjectMatches;
    public bool CanConfirmRetention => CanRefreshRetention && access.CanControl && retentionReview is { } review
        && review.SelectionEpoch == selectionEpoch && review.ControlRevision == access.ControlRevision
        && ReferenceEquals(review.Observation, retentionObservation)
        && RetentionSubjectMatches;

    public Task RefreshRetentionAsync() => RunAsync(ReadSelectedRetentionAsync);
    public Task ReadExactRetentionAsync(bool fromList = false) => RunAsync(async () =>
    {
        var query = new SessionListSearch(SessionListSearchKind.ExactId, SessionListFilter.All, fromList ? listQuery : historySessionId);
        var id = new HostId<SessionIdentity>(query.ExactId!.Value);
        ClearSelection();
        listedRetention = fromList;
        if (fromList) { historySessionId = string.Empty; }
        retentionSubject = id;
        await ReadSelectedRetentionAsync();
        status = string.Empty;
    });

    private bool RetentionSubjectMatches => retentionObservation is { } observed
        && observed.State.SessionId == retentionSubject
        && (selected is null || selected.Authority.SessionId == retentionSubject
            && selected.Authority.Generation == observed.Generation);

    private async Task ReadSelectedRetentionAsync()
    {
        var subject = selected?.Authority.SessionId ?? retentionSubject
            ?? throw new InvalidOperationException("Select a session or enter its exact ID for retention status.");
        retentionSubject = subject;
        ClearRetentionApplication();
        var epoch = selectionEpoch;
        retentionReview = null;
        retentionObservation = null;
        var observed = await service.ReadRetentionAsync(subject, lifetime.Token);
        if (closed || !access.CanInspect || epoch != selectionEpoch
            || retentionSubject != observed.State.SessionId
            || selected is { } target && (target.Authority.SessionId != subject || target.Authority.Generation != observed.Generation))
        {
            throw new OperationCanceledException("Retention selection or generation changed. Refresh before review.");
        }
        retentionObservation = observed;
    }

    public void PreviewRetention(bool keep)
    {
        if (keep ? !CanKeepSession : !CanUseOrdinaryRetention) { return; }
        ClearRetentionApplication();
        retentionReview = new(retentionObservation!, keep, selectionEpoch, access.ControlRevision);
        NotifyRetention();
    }

    internal Func<Task> CaptureRetentionPreview(bool keep)
    {
        var observed = retentionObservation;
        return () =>
        {
            if (ReferenceEquals(observed, retentionObservation)) { PreviewRetention(keep); }
            return Task.CompletedTask;
        };
    }

    internal async Task OpenRetentionReviewAsync(SessionRetentionReview review, Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CanRead || !admitted())
        { throw new InvalidOperationException("Native retention review requires an idle admitted private surface."); }
        await RunAsync(async () =>
        {
            if (selected?.Authority.SessionId != review.Observation.State.SessionId) { ClearSelection(); }
            listedRetention = false;
            retentionSubject = review.Observation.State.SessionId;
            historySessionId = retentionSubject.Value.Value.ToString("D");
            await ReadSelectedRetentionAsync();
            token.ThrowIfCancellationRequested();
            if (!admitted() || !access.CanControl || retentionObservation is not { } actual
                || !actual.MatchesRecordedState(review.Observation) || actual.Removed || actual.State.Purged)
            { throw new InvalidOperationException("The exact command retention review or original admission changed. Review again."); }
            retentionObservation = review.Observation;
            retentionReview = new(review.Observation, review.Keep, selectionEpoch, access.ControlRevision, review.Origin);
            status = "Nothing has changed yet. Check the details, then confirm or cancel.";
        }, activitySession: review.Observation.State.SessionId);
        if (retentionReview?.Observation != review.Observation || !CanConfirmRetention)
        { throw new InvalidOperationException("Native retention review was not confirmed open. No hold change or automatic retry."); }
    }

    public void CancelRetentionReview()
    {
        retentionReview = null;
        NotifyRetention();
    }

    internal Func<Task> CaptureRetentionDecision(bool apply)
    {
        var hold = retentionReview;
        var change = applyRetentionReview;
        return apply
            ? () => ReferenceEquals(change, applyRetentionReview) && CanConfirmRetentionApply
                ? ConfirmRetentionApplyAsync() : Task.CompletedTask
            : () => ReferenceEquals(hold, retentionReview) && CanConfirmRetention
                ? ConfirmRetentionAsync() : Task.CompletedTask;
    }

    internal void RetireRetentionReview()
    {
        retentionReview = null;
        ClearRetentionApplication();
        NotifyRetention();
    }

    public Task ConfirmRetentionAsync() => RunAsync(async () =>
    {
        var review = retentionReview ?? throw new InvalidOperationException("Review the exact retention state first.");
        bool Eligible() => !closed && access.CanControl && selectionEpoch == review.SelectionEpoch
            && access.ControlRevision == review.ControlRevision && ReferenceEquals(retentionReview, review)
            && ReferenceEquals(retentionObservation, review.Observation)
            && RetentionSubjectMatches;
        var observed = await service.SetRetentionHoldAsync(review.Observation, review.Keep,
            RequestOrigin.LocalUi, Eligible, lifetime.Token);
        if (!Eligible()) { throw new OperationCanceledException("Native retention review closed or changed after commit."); }
        retentionReview = null;
        retentionObservation = observed;
        status = string.Empty;
    }, activitySession: retentionSubject);

    private static string DescribeRetention(SessionRetentionObservation observed)
    {
        var state = observed.State;
        var dates = "Checked: " + LocalTimeDisplay.Format(observed.ObservedAt)
            + "\nLast used: " + LocalTimeDisplay.Format(state.LastMeaningfulActivity)
            + "\nArchive after: " + LocalTimeDisplay.Format(state.ArchiveDue)
            + (state.ArchiveDue <= observed.ObservedAt && state.DeleteDue > observed.ObservedAt ? " (archive already due)" : "")
            + "\nDelete after: " + LocalTimeDisplay.Format(state.DeleteDue);
        if (state.Purged) { return dates + "\nThis conversation and its saved content were deleted."; }
        if (observed.Removed) { return dates + "\nThis conversation was removed, but deletion of its saved content is unconfirmed."; }
        return dates + (state.DeleteDue <= observed.ObservedAt ? " (already due)" : "")
            + (state.Perpetual ? "\nThis conversation won't be archived or deleted automatically." : "")
            + (observed.WorkHoldObserved
                ? "\nKora won't archive or delete it while work is running or a question is waiting."
                : "");
    }

    private void ClearRetention()
    {
        ClearRetentionApplication();
        retentionObservation = null;
        retentionReview = null;
        retentionSubject = null;
        listedRetention = false;
    }

    private void NotifyRetention()
    {
        OnPropertyChanged(nameof(RetentionApplyPreview));
        OnPropertyChanged(nameof(CanReviewRetentionApply));
        OnPropertyChanged(nameof(CanConfirmRetentionApply));
        OnPropertyChanged(nameof(RetentionStatus));
        OnPropertyChanged(nameof(RetentionHeading));
        OnPropertyChanged(nameof(RetentionPreview));
        OnPropertyChanged(nameof(CanRefreshRetention));
        OnPropertyChanged(nameof(CanKeepSession));
        OnPropertyChanged(nameof(CanUseOrdinaryRetention));
        OnPropertyChanged(nameof(CanConfirmRetention));
        OnPropertyChanged(nameof(CanReadExactRetention));
        OnPropertyChanged(nameof(CanReadListedRetention));
    }
}
