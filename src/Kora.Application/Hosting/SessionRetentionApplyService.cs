using Kora.Application.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

/// <summary>One separate original-user decision for one confirmed-policy retention application.</summary>
public sealed class SessionRetentionApplyService(
    SessionWorkspaceService workspace, SessionConversationService conversation,
    SessionRetentionConfigurationService configuration, ISessionWorkspaceAccess access)
{
    private readonly Lock gate = new();
    private Pending? pending;
    private long epoch;

    private sealed record Pending(SessionRetentionApplyReview Review,
        SessionRetentionConfigurationObservation Policy, long Control, Func<bool> OriginalAdmission,
        RequestOrigin Origin, bool VoiceReadbackCompleted = false);

    public void CompleteVoiceReadback(SessionRetentionApplyReview review)
    {
        var origin = SessionWorkspaceService.RequireRetentionApplyInput(voiceReadbackCompleted: true);
        lock (gate)
        {
            if (origin != RequestOrigin.ActivatedVoice || pending is not { } current
                || !ReferenceEquals(current.Review, review) || !access.CanControl
                || access.ControlRevision != current.Control || !current.OriginalAdmission()
                || !configuration.IsCurrentObservation(current.Policy))
            { throw new InvalidOperationException("The retention preview changed. Refresh its metadata and review it again before confirming."); }
            pending = current with { VoiceReadbackCompleted = true };
        }
    }

    public void Discard(SessionRetentionApplyReview review)
    {
        lock (gate)
        {
            if (pending?.Review != review) { return; }
            pending = null;
            epoch++;
        }
    }

    public bool IsPending(SessionRetentionApplyReview review)
    {
        lock (gate)
        { return ReferenceEquals(pending?.Review, review) && access.CanControl && access.ControlRevision == pending.Control; }
    }

    public async Task<SessionRetentionApplyReview> ReviewAsync(SessionRetentionObservation expected,
        Func<bool> admitted, CancellationToken token)
    {
        var origin = SessionWorkspaceService.RequireRetentionApplyInput(voiceReadbackCompleted: true);
        long attempt;
        lock (gate) { pending = null; attempt = ++epoch; }
        var control = access.ControlRevision;
        var policy = configuration.GetObservation();
        bool Live() => access.CanControl && access.ControlRevision == control && admitted()
            && configuration.IsCurrentObservation(policy);
        if (!Live()) { throw new InvalidOperationException("Apply-now requires confirmed policy and private native ownership."); }
        var review = await conversation.WithIdleRetentionAsync(expected.State.SessionId,
            () => workspace.ReviewRetentionApplyAsync(expected.State.SessionId, token), token).ConfigureAwait(false);
        if (!review.Before.MatchesRecordedState(expected) || review.Settings != policy.Effective
            || review.PolicyRevision != policy.PolicyRevision)
        { throw new InvalidOperationException("The selected conversation or confirmed policy changed. Refresh and review again."); }
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (epoch != attempt || !Live())
            { throw new InvalidOperationException("The original native retention review changed or closed."); }
            pending = new(review, policy, control, admitted, origin);
        }
        return review;
    }

    public async Task<SessionRetentionApplyReceipt> ConfirmAsync(SessionRetentionApplyReview review,
        Func<bool> admitted, CancellationToken token)
    {
        Pending captured;
        long attempt;
        lock (gate)
        {
            captured = pending is { } value && ReferenceEquals(value.Review, review) ? value
                : throw new InvalidOperationException("No matching single-use native apply-now review. Review again.");
            pending = null;
            attempt = ++epoch;
        }
        var origin = SessionWorkspaceService.RequireRetentionApplyInput(captured.VoiceReadbackCompleted);
        if (captured.Origin == RequestOrigin.ActivatedVoice && origin != RequestOrigin.ActivatedVoice)
        { throw new InvalidOperationException("A voice retention review must keep its original voice channel. Open a fresh Sessions review to use the native channel."); }
        bool Live() => Interlocked.Read(ref epoch) == attempt && access.CanControl
            && access.ControlRevision == captured.Control && captured.OriginalAdmission() && admitted()
            && configuration.IsCurrentObservation(captured.Policy);
        token.ThrowIfCancellationRequested();
        if (!Live()) { throw new InvalidOperationException("Original policy, owner, call, privacy or native source changed."); }
        return await conversation.WithIdleRetentionAsync(review.Before.State.SessionId,
            () => workspace.ApplyReviewedRetentionAsync(review, Live, token, captured.VoiceReadbackCompleted), token).ConfigureAwait(false);
    }
}
