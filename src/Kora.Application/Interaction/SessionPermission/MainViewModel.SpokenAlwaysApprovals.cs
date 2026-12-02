using Kora.Application.Infrastructure;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private (long CallRevision, long PrivacyRevision, long OwnershipRevision, long NativeRevision,
        long ReviewRevision, bool Desired)? spokenAlwaysApprovalReview;
    private Func<bool> spokenAlwaysApprovalsNativeLifetime = static () => false;
    private long spokenAlwaysApprovalsNativeRevision;
    private long spokenAlwaysApprovalsReviewRevision;
    private AsyncCommand? reviewSpokenAlwaysApprovals;
    private AsyncCommand? confirmSpokenAlwaysApprovals;
    private AsyncCommand? cancelSpokenAlwaysApprovals;

    public string SpokenAlwaysApprovalsStatus => spokenAlwaysApprovalReview is { } review
        ? review.Desired
            ? "Review: enable spoken Always approvals during protected calls on this device. This permits perpetual exact-operation grants. Spoken approvals must also be enabled. Confirm this separate downgrade; authentication and privacy remain."
            : "Review: disable spoken Always approvals during protected calls. Existing grants and session levels will not change."
        : communicationPolicy.Current.Settings.AllowSpokenAlwaysApprovalsDuringCalls
            ? "Spoken Always approvals during calls: On. The separate spoken-approvals setting, exact readback and mandatory authentication still apply."
            : "Spoken Always approvals during calls: Off. Use the native Always button during a protected call.";

    public AsyncCommand ReviewSpokenAlwaysApprovalsCommand => reviewSpokenAlwaysApprovals ??= new(() =>
    {
        RequireNativeSpokenApprovalControl();
        RequireSpokenAlwaysNativeLifetime();
        spokenAlwaysApprovalReview = (CallPolicyRevision, privacyObservation.Current.TopologyRevision,
            settingsOwnershipRevision(), Interlocked.Read(ref spokenAlwaysApprovalsNativeRevision),
            Interlocked.Increment(ref spokenAlwaysApprovalsReviewRevision),
            !communicationPolicy.Current.Settings.AllowSpokenAlwaysApprovalsDuringCalls);
        OnPropertyChanged(nameof(SpokenAlwaysApprovalsStatus));
        return Task.CompletedTask;
    }, HandleCommandException);

    public AsyncCommand ConfirmSpokenAlwaysApprovalsCommand => confirmSpokenAlwaysApprovals ??= new(async () =>
    {
        RequireNativeSpokenApprovalControl();
        RequireSpokenAlwaysNativeLifetime();
        var review = spokenAlwaysApprovalReview
            ?? throw new InvalidOperationException("Review the exact device-local spoken Always change first.");
        spokenAlwaysApprovalReview = null;
        OnPropertyChanged(nameof(SpokenAlwaysApprovalsStatus));
        bool Eligible() => review.CallRevision == CallPolicyRevision
            && review.PrivacyRevision == privacyObservation.Current.TopologyRevision
            && review.OwnershipRevision == settingsOwnershipRevision()
            && review.NativeRevision == Interlocked.Read(ref spokenAlwaysApprovalsNativeRevision)
            && review.ReviewRevision == Interlocked.Read(ref spokenAlwaysApprovalsReviewRevision)
            && spokenAlwaysApprovalsNativeLifetime();
        if (!Eligible())
        { throw new InvalidOperationException("Call, privacy or ownership changed; start a fresh native spoken Always review."); }
        await SetCallSettingsAsync(communicationPolicy.Current.Settings with
        {
            AllowSpokenAlwaysApprovalsDuringCalls = review.Desired,
        }, spokenApprovalDowngradeConfirmed: true, reviewedAdmission: Eligible);
        OnPropertyChanged(nameof(SpokenAlwaysApprovalsStatus));
    }, HandleCommandException);

    public AsyncCommand CancelSpokenAlwaysApprovalsCommand => cancelSpokenAlwaysApprovals ??= new(() =>
    {
        CancelSpokenAlwaysApprovalReview();
        return Task.CompletedTask;
    }, HandleCommandException);

    public void BindSpokenAlwaysApprovalsNativeLifetime(Func<bool> eligible)
    {
        spokenAlwaysApprovalsNativeLifetime = eligible;
        Interlocked.Increment(ref spokenAlwaysApprovalsNativeRevision);
        CancelSpokenAlwaysApprovalReview();
    }

    private void CancelSpokenAlwaysApprovalReview()
    {
        Interlocked.Increment(ref spokenAlwaysApprovalsReviewRevision);
        spokenAlwaysApprovalReview = null;
        OnPropertyChanged(nameof(SpokenAlwaysApprovalsStatus));
    }

    private void RequireSpokenAlwaysNativeLifetime()
    {
        if (!spokenAlwaysApprovalsNativeLifetime())
        { throw new InvalidOperationException("Open the current native Settings view for a fresh spoken Always review."); }
    }
}
