using Kora.Application.Hosting;
using Kora.Core.Conversation;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Dependencies;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost
{
    internal async Task<LocalRequestProfileReview> ReviewLocalRequestProfileAsync(SessionWorkspaceEntry target,
        string body, RequestOrigin origin, ProviderProfileTuple profile, Func<bool> admitted, CancellationToken token)
    {
        SessionConversationService.RequireOriginalSource(origin);
        ConversationText.Validate(body, submission: true);
        ProviderProfileRules.ValidateTuple(profile);
        if (profile.Service is not (ProviderService.Local or ProviderService.Copilot or ProviderService.Claude)
            || providerProfileConfiguration is null || sessionProfiles is null)
        { throw new InvalidOperationException("A composed request-profile consumer for this service is required; no fallback."); }
        var control = access.ControlRevision;
        var expires = time.GetUtcNow().AddSeconds(60);
        bool Live() => Eligible(control) && access.CanInspect && admitted() && time.GetUtcNow() < expires;
        var session = await sessionProfiles.ReadProviderProfile(target.Authority.SessionId, token).ConfigureAwait(false);
        if (!Live() || session.Held || !target.Authority.IsActive || session.Session != target.Authority
            || await workspace.ReadMetadataAsync(target.Authority.SessionId, token).ConfigureAwait(false) != target)
        { throw new InvalidOperationException("Select the exact current Active conversation and private original request."); }
        var resolved = await providerProfileConfiguration.ResolveTurnAsync(Live, session, token,
            localRequest: profile).ConfigureAwait(false);
        if (resolved.Tuple != profile || resolved.Selection is null || !resolved.Current())
        { throw new InvalidOperationException("The complete tuple is not currently advertised. No substitution, authentication or model acquisition."); }
        async Task<bool> Validate(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!resolved.Current()) { return false; }
            var actual = await sessionProfiles.ReadProviderProfile(target.Authority.SessionId, cancellation).ConfigureAwait(false);
            var metadata = await workspace.ReadMetadataAsync(target.Authority.SessionId, cancellation).ConfigureAwait(false);
            if (!resolved.Current()) { return false; }
            var fresh = await providerProfileConfiguration.ResolveTurnAsync(Live, actual, cancellation,
                localRequest: profile).ConfigureAwait(false);
            return actual.Session == session.Session && actual.Revision == session.Revision && !actual.Held
                && string.Equals(actual.Desired.Serialize(), session.Desired.Serialize(), StringComparison.Ordinal)
                && metadata == target && fresh.Tuple == profile && fresh.Selection == resolved.Selection
                && resolved.Current() && fresh.Current();
        }
        if (!await Validate(token).ConfigureAwait(false))
        { throw new InvalidOperationException("The exact session, source or catalogue changed; nothing may be submitted."); }
        return new(owner, target, body, origin, profile, resolved.Current, Validate);
    }

    internal async Task<ModelTurnAdmission> AdmitLocalRequestProfileAsync(LocalRequestProfileReview review,
        ModelContextEnvelope context, CancellationToken token)
    {
        if (review.Owner != owner || !review.TryConsume(context.Request) || !review.IsCurrent
            || context.Request.SessionId != review.Target.Authority.SessionId || context.Request.Origin != review.Origin
            || !string.Equals(context.UserRequest, review.Body, StringComparison.Ordinal))
        { return new(new(ModelTurnOutcome.Denied, ModelTurnReason.HostAdmissionClosed)); }
        await review.ValidateAsync(token).ConfigureAwait(false);
        var admission = await AdmitExactProfileAsync(review.Profile, context, null, token).ConfigureAwait(false);
        if (admission.Turn is { } turn && review.Profile.Service != ProviderService.Local)
        { turn.RequestProfileReview = review; }
        return admission;
    }

    internal async Task<ModelTurnAdmission> AdmitExactProfileAsync(ProviderProfileTuple profile, ModelContextEnvelope context,
        Func<CancellationToken, ValueTask<bool>>? sourceCurrent, CancellationToken token)
    {
        if (profile.Service == ProviderService.Local)
        {
            return await AdmitConfiguredProfileAsync(ModelTurnChoice.Local, context, null, token,
                localRequest: profile).ConfigureAwait(false);
        }
        if (hostedReviews is null || context.ToolMode != ModelToolMode.None)
        { return new(new(ModelTurnOutcome.Unavailable, ModelTurnReason.GenerationNotEnabled)); }
        HostedTurnAuthorization authorization = profile.Service == ProviderService.Claude
            ? hostedReviews.PrepareClaudeTurn(context, profile, sourceCurrent: sourceCurrent)
            : hostedReviews.PrepareTurn(context, profile, sourceCurrent: sourceCurrent);
        Volatile.Write(ref authorization.Used, 1);
        var admission = await AdmitConfiguredProfileAsync(ModelTurnChoice.Hosted, context, null, token,
            authorization, localRequest: profile).ConfigureAwait(false);
        if (admission.Turn is { } turn) { BindHostedAnswerCommit(turn, sourceCurrent); }
        return admission;
    }
}
