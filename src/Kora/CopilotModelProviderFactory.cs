using Kora.Application.Dependencies;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed class CopilotModelProviderFactory(OllamaModelProviderFactory local, CopilotAccountBroker accounts,
    CopilotSdkTurnRuntime runtime, HostedTransmissionReviewService reviews, TimeProvider time,
    ILogger<BoundedModelTurnAdapter> logger) : IModelProviderRegistrationSource
{
    public async Task<ModelProviderRegistration?> ResolveAsync(ModelProviderSelection selection, ProviderProfileTuple profile,
        CancellationToken cancellationToken)
    {
        if (selection.Provider == ModelProviderIdentity.Ollama)
        { return await local.ResolveAsync(selection, profile, cancellationToken).ConfigureAwait(false); }
        if (selection.Provider != ModelProviderIdentity.Copilot) { return null; }
        var catalogue = await accounts.ObserveAsync(cancellationToken).ConfigureAwait(false);
        var model = ProviderProfileRules.Resolve(profile, catalogue, time.GetUtcNow());
        if (model?.Selection != selection) { return null; }
        var account = await accounts.ResolveAsync(profile, cancellationToken).ConfigureAwait(false);
        return account is null ? null : new(selection,
            ModelQualificationGate.DotNetFinalRequest | (account.IsEvaluation
                ? ModelQualificationGate.UserReviewedCopilotEvaluation : ModelQualificationGate.AllPathLifecycle)
                | ModelQualificationGate.ExecutionAccount | ModelQualificationGate.IntegratedHost,
            // The live account lease governs; a running turn's audited renewal extends it in place.
            DateTimeOffset.MaxValue, new CopilotModelTurnAdapter(runtime, reviews, time, logger), () => account.ExpiresAt > time.GetUtcNow());
    }
}
