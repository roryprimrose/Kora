using Kora.Core.Providers;
using Microsoft.Copilot;

namespace Kora.Windows.Dependencies;

public sealed partial class CopilotSdkTurnRuntime
{
    /// <summary>
    /// Admits the exact saved model, effort and context against the runtime's current model. The chosen context must
    /// still be advertised with the same meaning; another tier or effort is never substituted.
    /// </summary>
    internal static ProviderProfileOption? AdmitModel(Microsoft.Copilot.Rpc.Model? model, ProviderProfileTuple profile) =>
        model?.Policy?.State != Microsoft.Copilot.Rpc.ModelPolicyState.Enabled
        || model.Capabilities?.Limits?.MaxContextWindowTokens is not > 0
        || !string.Equals(profile.Reasoning.Value, "default", StringComparison.Ordinal)
            && model.SupportedReasoningEfforts?.Contains(profile.Reasoning.Value, StringComparer.Ordinal) != true
            ? null : CopilotCatalogueModels.AdvertisedContext(model, profile.Context);

    internal static ContextTier? RequestedTier(ProviderProfileOption context) =>
        context.ProviderManaged ? null : new ContextTier(context.Id.Value);

    // A tier's whole window is its prompt budget plus the output ceiling; the provider-managed option keeps the reported window.
    private static long ContextCapacity(Microsoft.Copilot.Rpc.ModelCapabilitiesLimits limits, ProviderProfileOption context) =>
        context.InputTokenLimit is { } prompt
            ? Math.Max(limits.MaxContextWindowTokens!.Value, prompt + (limits.MaxOutputTokens is > 0 and <= int.MaxValue ? limits.MaxOutputTokens.Value : 0))
            : limits.MaxContextWindowTokens!.Value;

    /// <summary>
    /// The runtime must report the requested model and tier before anything is sent. A provider-managed option requests no
    /// tier; for the default tier, no active tier is the same standard window. Any other report fails closed.
    /// </summary>
    private static async Task<bool> ContextConfirmedAsync(ICopilotSdkSession session, ProviderProfileTuple profile,
        ProviderProfileOption context, CancellationToken token)
    {
        if (RequestedTier(context) is not { } requested) { return true; }
        var current = await session.CurrentModelAsync(token).ConfigureAwait(false);
        return string.Equals(current.ModelId, profile.Model.Value, StringComparison.Ordinal)
            && (string.Equals(current.ContextTier, requested.Value, StringComparison.Ordinal)
                || current.ContextTier is null && requested == ContextTier.Default);
    }
}
