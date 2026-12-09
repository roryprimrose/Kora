using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.Dependencies;

/// <summary>A volatile original-user consumer of exact host-issued offers, never an adapter or egress authority.</summary>
public sealed class ModelHandoffPresentation(ModelProviderHandoffWorkflow workflow)
{
    public const string GateDisclosure = "Exact context review only. This offer has no admitted execution continuation. Approval is not runtime, account or final-request egress authority. This review sends and executes no hosted request.";
    public const string VerifiedDisclosure = "The exact local runtime returned Unavailable and its resources finished releasing. Context approval creates one new original-session request, not permission to send. Separate final-byte, destination and account review is required; the original expiry is not renewed.";

    public static string Readback(ModelHandoffOffer offer)
    {
        var profile = offer.HostedProfile
            ?? throw new InvalidOperationException("The exact handoff model and account/profile are unavailable for spoken review.");
        var reason = offer.Reason switch
        {
            ModelHandoffReason.LocalUnavailable => "local processing is unavailable",
            ModelHandoffReason.ContextBudgetExceeded => "the context exceeds the local budget",
            ModelHandoffReason.StructuredOutputRejected => "the local structured answer was rejected",
            ModelHandoffReason.AcceptanceCheckFailed => "the local answer did not pass its acceptance check",
            ModelHandoffReason.HostedCapabilityRequired => "a hosted capability is required",
            ModelHandoffReason.UserRequestedHosted => "you requested hosted processing",
            ModelHandoffReason.UserRequestedSecondOpinion => "you requested a second opinion",
            _ => throw new InvalidOperationException("The handoff reason is unavailable for spoken review."),
        };
        var kinds = offer.Context.Evidence.Select(item => item.HistorySource is not null ? "conversation history"
            : item.MemorySource is not null ? "session memory" : item.ProfileMemorySource is not null ? "profile memory"
            : item.InstructionSource is not null ? "instruction" : "context evidence").Distinct(StringComparer.Ordinal);
        return $"Provider {offer.Destination.Provider}. Model {profile.Model.Value}. Account/profile {profile.Account.Value}. "
            + $"Evidence count {offer.Context.Evidence.Length}; kinds: {string.Join(", ", kinds)}. "
            + $"Reason: {reason}. Evidence content is available only on screen. "
            + "This confirms only this exact context, not permission to send. Separate destination and final-request review still applies.";
    }

    public async Task<IReadOnlyList<ModelHandoffOffer>> ReadPending(RequestOrigin channel, Func<bool> eligible,
        CancellationToken token)
    {
        if (channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || channel == RequestOrigin.ActivatedVoice && HostActivity.Current?.Request.InvocationId is not null
            || !eligible()) { return []; }
        var admitted = new List<ModelHandoffOffer>();
        foreach (var offer in workflow.Pending())
        {
            if (channel == RequestOrigin.ActivatedVoice && offer.Context.Request.InvocationId is not null) { continue; }
            token.ThrowIfCancellationRequested();
            var continuation = workflow.Continuation(offer);
            if (continuation is null) { continue; }
            using var activity = continuation();
            var result = await workflow.Inspect(offer, token).ConfigureAwait(false);
            if (!eligible()) { activity.Complete(HostOperationOutcome.Cancelled); return []; }
            if (result.Outcome == ModelHandoffOutcome.Offered) { admitted.Add(offer); }
            else { workflow.Retire(offer); }
            activity.Complete(result.Outcome == ModelHandoffOutcome.Offered ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
        }
        return admitted;
    }

    public ModelHandoffReviewSession? Open(ModelHandoffOffer offer, RequestOrigin channel, Func<bool> eligible)
    {
        if (channel is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
            || channel == RequestOrigin.ActivatedVoice
                && (HostActivity.Current?.Request.InvocationId is not null || offer.Context.Request.InvocationId is not null)
            || !eligible()) { return null; }
        var continuation = workflow.Continuation(offer);
        return continuation is null ? null : new(workflow, offer, continuation, eligible, channel);
    }

    public void RevokeAll()
    {
        foreach (var offer in workflow.Pending()) { workflow.Revoke(offer); }
    }
}
