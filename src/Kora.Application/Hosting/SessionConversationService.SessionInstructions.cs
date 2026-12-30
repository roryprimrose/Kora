using System.Diagnostics;

using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;
using Kora.Application.Dependencies;

namespace Kora.Application.Hosting;

public sealed partial class SessionConversationService
{
    /// <summary>Previews the Settings-selected provider route; it never admits a turn.</summary>
    public Task<ConversationProviderRoute> ResolveRouteAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        turns is ModelTurnHost host ? host.ResolveConversationRouteAsync(session, token)
            : Task.FromResult(ConversationProviderRoute.Local);

    /// <summary>Explicit local tool-free answer through the ordinary conversation and instruction owner.</summary>
    public Task<ConversationSubmissionReceipt> SubmitLocalAnswerAsync(SessionWorkspaceEntry target, string body,
        Func<bool> admitted, CancellationToken token) =>
        SubmitOrdinaryQueuedAndJoinAsync(target, body, admitted, null, null, RequestOrigin.LocalUi, token, localAnswer: true);

    private async Task<ConversationSubmissionReceipt> SubmitOrdinaryWithScopeAsync(
        SessionWorkspaceEntry target, string body, Func<bool> admitted,
        Func<CancellationToken, Task>? beforeRetain, IEnumerable<ActivityLink>? links, RequestOrigin origin,
        bool localAnswer, PendingConversation? pending, CancellationToken token, LocalRequestProfileReview? localRequestProfile = null)
    {
        RequireOriginalSource(origin);
        if (pending?.NativeRetry is { } native)
        {
            return native.Provider.Selection.Provider == ModelProviderIdentity.Ollama
                ? await SubmitActivePathAsync(target, body, admitted, beforeRetain, links, origin, pending, native.Path, token,
                    native.SameModel ? ModelToolMode.None : ModelToolMode.InteractiveConversation).ConfigureAwait(false)
                : await SubmitHostedHistoryAsync(target, body, admitted, beforeRetain, links, origin,
                    native.Provider.Selection.Provider == ModelProviderIdentity.Copilot ? ConversationProviderRoute.Copilot
                        : ConversationProviderRoute.Claude, pending, token).ConfigureAwait(false);
        }
        var retry = pending?.Retry;
        localRequestProfile ??= retry?.LocalProfile;
        if (SupportsNativeRetry)
        {
            var path = await ReadActivePathAsync(target, admitted, token).ConfigureAwait(false);
            if (path is not null && (path.Links.Length > 0
                    || path.Active.Length > 0 && pending?.Fresh is null && pending?.Retry is null
                        && !Kora.Core.Tools.ProviderSettingsTools.IsExplicitRequest(body)
                        && !Kora.Core.Tools.MaintenanceTools.IsExplicitRequest(body))
                && (localAnswer
                    || await ResolveRouteAsync(target.Authority.SessionId, token).ConfigureAwait(false) == ConversationProviderRoute.Local))
            {
                return await SubmitActivePathAsync(target, body, admitted, beforeRetain, links, origin, pending, path,
                    token, localAnswer ? ModelToolMode.None : ModelToolMode.InteractiveConversation, localRequestProfile).ConfigureAwait(false);
            }
        }
        if (pending?.Fresh is { } fresh)
        {
            pending.BareOrdinaryText = true;
            ModelContextEnvelope CreateFresh(HostRequest request, DateTimeOffset _) =>
                new(request, Policy, body, [], fresh.ConfirmedAt, fresh.ConfirmedAt.AddSeconds(15), ModelToolMode.None);
            return await SubmitCoreAsync(target, body, admitted, beforeRetain, links, origin,
                CreateFresh, ModelTurnChoice.Local, token, pending: pending, requestSessionTitle: true).ConfigureAwait(false);
        }
        if (retry is not null && localRequestProfile is null && retry.Source.Provider.Provider != ModelProviderIdentity.Ollama)
        {
            var provider = retry.Source.Provider.Provider;
            if (provider is not (ModelProviderIdentity.Copilot or ModelProviderIdentity.Claude))
            { throw new InvalidOperationException("The recorded provider has no admitted retry route. No fallback."); }
            if (provider == ModelProviderIdentity.Copilot)
            {
                return await SubmitHostedHistoryAsync(target, body, admitted, beforeRetain, links, origin,
                    ConversationProviderRoute.Copilot, pending, token, includeHistory: false).ConfigureAwait(false);
            }
            return await SubmitCoreAsync(target, body, admitted, beforeRetain, links, origin,
                (request, now) => new(request, Policy, body, [], now, now.Add(HostedTurnAuthorization.MaximumDuration),
                    provider == ModelProviderIdentity.Claude ? ModelToolMode.InteractiveConversation : ModelToolMode.None),
                ModelTurnChoice.Hosted, token, copilot: provider == ModelProviderIdentity.Copilot,
                claude: provider == ModelProviderIdentity.Claude, pending: pending, requestSessionTitle: true).ConfigureAwait(false);
        }
        var review = sessionInstructionScopes is null ? null
            : await sessionInstructionScopes.PrepareRequestAsync(target, body, origin, token).ConfigureAwait(false);
        if (review is null)
        {
            var hosted = localAnswer || localRequestProfile is not null ? ConversationProviderRoute.Local
                : await ResolveRouteAsync(target.Authority.SessionId, token).ConfigureAwait(false);
            if (hosted is ConversationProviderRoute.Copilot or ConversationProviderRoute.Claude)
            {
                return await SubmitHostedHistoryAsync(target, body, admitted, beforeRetain, links, origin,
                    hosted, pending, token).ConfigureAwait(false);
            }
            if (pending is not null)
            { pending.BareOrdinaryText = localAnswer && beforeRetain is null; }
            ModelContextEnvelope Create(HostRequest request, DateTimeOffset now) =>
                new(request, Policy, body, [], now, now.AddSeconds(15), ModelToolMode.None);
            return await SubmitCoreAsync(target, body, admitted, beforeRetain, links, origin,
                localAnswer ? Create : null, localAnswer ? ModelTurnChoice.Local : ModelTurnChoice.Default, token,
                pending: pending, joinCancelledResources: localRequestProfile is not null,
                localRequestProfile: localRequestProfile, requestSessionTitle: true).ConfigureAwait(false);
        }
        List<ActivityLink> causes = links?.ToList() ?? [];
        if (HostActivity.Current?.Activity is { } parent) { causes.Add(new(parent.Context)); }
        using var activity = HostActivity.BeginRoot(new(new(Guid.NewGuid()), target.Authority.SessionId,
            new(Guid.NewGuid()), origin), HostActivityLayer.Application, HostOperation.Request, causes);
        try
        {
            if (beforeRetain is not null) { await beforeRetain(token).ConfigureAwait(false); }
            var receipt = await SubmitInstructionAsync(review,
                () => admitted() && sessionInstructionScopes!.IsRequestAdmitted(review), pending, token,
                localRequestProfile, localRequestProfile is null ? null : beforeRetain, requestSessionTitle: true).ConfigureAwait(false);
            activity.Complete(receipt.Message.Outcome switch
            {
                ModelTurnOutcome.Succeeded => HostOperationOutcome.Completed,
                ModelTurnOutcome.Cancelled => HostOperationOutcome.Cancelled,
                ModelTurnOutcome.Unknown => HostOperationOutcome.Unknown,
                _ => HostOperationOutcome.Failed,
            });
            return receipt;
        }
        catch { activity.Complete(HostOperationOutcome.Failed); throw; }
        finally { review.Retire(); }
    }
}
