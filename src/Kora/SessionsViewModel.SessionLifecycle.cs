using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private sealed record NativeLifecycleReview(SessionWorkspaceEntry Target, bool Active, Func<bool> Current);
    private NativeLifecycleReview? lifecycleReview;
    private SessionDispositionPreview? sidebarDeletePreview;
    private bool sidebarMetadataObserved;
    private long sidebarMetadataRevision;
    internal long SessionLifecycleInputRevision => Interlocked.Read(ref composerBufferRevision);

    internal Func<bool> CaptureSidebarReviewEligibility()
    {
        var lifecycle = lifecycleReview;
        var deletion = sidebarDeletePreview;
        return () => ReferenceEquals(lifecycleReview, lifecycle) && ReferenceEquals(sidebarDeletePreview, deletion);
    }

    public bool IsDoneConversation => selected is { Authority.IsActive: false };
    public bool HasSessionLifecycleReview => lifecycleReview is { } review && review.Current();
    public bool CanConfirmSessionLifecycle => CanRead && HasSessionLifecycleReview;
    public string SessionLifecycleConfirmLabel => lifecycleReview?.Active == true ? "Resume session" : "Mark done";
    public string SessionLifecycleReviewText => HasSessionLifecycleReview && lifecycleReview is { } review
        ? (review.Active ? "Resume \"" : "Mark \"") + (review.Target.Metadata?.Name.Value ?? SessionName.Default)
            + (review.Active ? "\" active again? Old work and permissions will not restart."
                : "\" done? Its history stays available, but session permissions end.")
            + (ComposerDirty ? "\nThis discards the message you haven't sent in this session. Cancel keeps it." : "")
            + "\nRunning work, waiting questions or an uncertain outcome prevent this change. Finish the work or resolve it in Session management first."
        : string.Empty;
    public bool HasSessionDeleteReview => sidebarDeletePreview is { } preview && ReferenceEquals(preview, dispositionPreview)
        && CanConfirmDisposition;
    public string SessionDeleteReviewText => HasSessionDeleteReview && sidebarDeletePreview is { } preview
        ? DescribeDispositionReadback(preview)
            + (ComposerDirty ? "\nThis also discards the message you haven't sent in this session." : "")
            + "\nThis cannot be undone. Cancel keeps the conversation."
        : string.Empty;

    internal void ReviewSessionLifecycle(bool active, Func<bool> admitted)
    {
        if (!(active ? CanResume : CanDone) || !admitted()) { ReportSessionLifecycleStale(); return; }
        CancelSidebarLifecycleReviews();
        if (!sidebarMetadataObserved)
        {
            service.SessionMetadataChanging += OnSidebarMetadataChanging;
            sidebarMetadataObserved = true;
        }
        var target = RequireSelected();
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        var buffer = Interlocked.Read(ref composerBufferRevision);
        var metadata = Interlocked.Read(ref sidebarMetadataRevision);
        bool Current() => !closed && access.CanInspect && access.CanControl && admitted()
            && selected == target && selectionEpoch == selection && access.ControlRevision == control
            && Interlocked.Read(ref composerBufferRevision) == buffer && Interlocked.Read(ref sidebarMetadataRevision) == metadata;
        lifecycleReview = new(target, active, Current);
        NotifySessionLifecycle();
    }

    private void OnSidebarMetadataChanging(HostId<SessionIdentity> session)
    {
        var review = lifecycleReview;
        if (review?.Target.Authority.SessionId != session) { return; }
        Interlocked.Increment(ref sidebarMetadataRevision);
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(lifecycleReview, review)) { CancelSidebarLifecycleReviews(); }
        });
    }

    private void ReleaseSidebarLifecycleSources()
    {
        if (sidebarMetadataObserved) { service.SessionMetadataChanging -= OnSidebarMetadataChanging; }
        sidebarMetadataObserved = false;
    }

    internal async Task ConfirmSessionLifecycleAsync(Func<bool> admitted)
    {
        if (!CanConfirmSessionLifecycle || lifecycleReview is not { } review || !admitted())
        { ReportSessionLifecycleStale(); return; }
        bool Current() => ReferenceEquals(lifecycleReview, review) && review.Current() && admitted();
        await ChangeLifecycleAsync(review.Active, Current);
        lifecycleReview = null;
        NotifySessionLifecycle();
        if (!string.IsNullOrEmpty(status))
        {
            status += " Finish running work or waiting questions first. For an uncertain outcome, inspect Session management before a fresh review.";
            OnPropertyChanged(nameof(Status));
        }
    }

    internal async Task ReviewSidebarDeleteAsync(Func<bool> admitted)
    {
        CancelSidebarLifecycleReviews();
        if (!CanPreviewDisposition || !admitted()) { ReportSessionLifecycleStale(); return; }
        var target = RequireSelected();
        var selection = selectionEpoch;
        var control = access.ControlRevision;
        var buffer = Interlocked.Read(ref composerBufferRevision);
        bool Current() => !closed && admitted() && selected == target && selectionEpoch == selection
            && access.ControlRevision == control && Interlocked.Read(ref composerBufferRevision) == buffer;
        var command = new SessionDispositionReviewCommand(target.Authority.SessionId.Value,
            target.Authority.Generation.Value, target.Metadata?.Revision.Value ?? 0);
        if (await ReviewDispositionAsync(command, RequestOrigin.LocalUi, Current, Current, lifetime.Token))
        { sidebarDeletePreview = dispositionPreview; }
        else if (!string.IsNullOrEmpty(status))
        {
            status += " Delete needs an idle conversation. Finish running work and questions, or inspect uncertain work in Session management; nothing is stopped automatically.";
            OnPropertyChanged(nameof(Status));
        }
        NotifySessionLifecycle();
    }

    internal async Task ConfirmSidebarDeleteAsync(Func<bool> admitted)
    {
        if (!HasSessionDeleteReview || !admitted()) { ReportSessionLifecycleStale(); return; }
        await ConfirmDispositionAsync();
        NotifySessionLifecycle();
    }

    internal void CancelSidebarLifecycleReviews()
    {
        lifecycleReview = null;
        if (sidebarDeletePreview is { } preview && ReferenceEquals(preview, dispositionPreview))
        { RevokeDispositionReview(); }
        sidebarDeletePreview = null;
        NotifySessionLifecycle();
    }

    internal void ReportSessionLifecycleStale()
    {
        if (closed || !access.CanInspect) { return; }
        status = "The session or review changed. Nothing new was requested. Choose the session again and start a fresh review.";
        OnPropertyChanged(nameof(Status));
        NotifySessionLifecycle();
    }

    private void NotifySessionLifecycle()
    {
        OnPropertyChanged(nameof(IsDoneConversation));
        OnPropertyChanged(nameof(HasSessionLifecycleReview));
        OnPropertyChanged(nameof(CanConfirmSessionLifecycle));
        OnPropertyChanged(nameof(SessionLifecycleConfirmLabel));
        OnPropertyChanged(nameof(SessionLifecycleReviewText));
        OnPropertyChanged(nameof(HasSessionDeleteReview));
        OnPropertyChanged(nameof(SessionDeleteReviewText));
    }
}
