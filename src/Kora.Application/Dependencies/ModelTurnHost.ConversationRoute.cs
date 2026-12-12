using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Application.Configuration;

namespace Kora.Application.Dependencies;

public sealed partial class ModelTurnHost : Kora.Application.Configuration.ISessionProviderModeSource
{
    bool ISessionProviderModeSource.CanAuthorizeHostedProcessing(HostId<SessionIdentity> session)
    {
        lock (policyGate)
        {
            if (policies.TryGetValue(session, out var policy)) { return seededPolicies.Contains(policy); }
        }
        return ((ISessionProviderModeSource)this).Observe(session)
            is ModelProviderMode.LocalOnly or ModelProviderMode.LocalFirst or ModelProviderMode.HostedPreferred;
    }

    /// <summary>
    /// The chat's seeded policy mode, otherwise the confirmed device mode it would be seeded with. A host without a
    /// composed or readable mode reports Unknown, which presentation treats as on-device only.
    /// </summary>
    ModelProviderMode Kora.Application.Configuration.ISessionProviderModeSource.Observe(HostId<SessionIdentity> session)
    {
        lock (policyGate)
        {
            if (policies.TryGetValue(session, out var policy)) { return policy.Mode; }
        }
        if (providerModeConfiguration is null) { return ModelProviderMode.Unknown; }
        try { return providerModeConfiguration.WithInitialMode((mode, _) => mode); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentOutOfRangeException or InvalidOperationException)
        { return ModelProviderMode.Unknown; }
    }

    /// <summary>
    /// Read-only preview of the session policy mode and resolved service. It only selects the request shape;
    /// admission re-resolves the exact profile and policy and fails closed when they no longer agree.
    /// </summary>
    internal async Task<ConversationProviderRoute> ResolveConversationRouteAsync(HostId<SessionIdentity> session,
        CancellationToken token)
    {
        session.Validate();
        if (providerModeConfiguration is null || providerProfileConfiguration is null || sessionProfiles is null)
        { return ConversationProviderRoute.Local; }
        var saved = await sessionProfiles.ReadProviderProfile(session, token).ConfigureAwait(false);
        if (saved.Held || !saved.Session.IsActive || saved.Session.SessionId != session)
        { return ConversationProviderRoute.Local; }
        var mode = ((ISessionProviderModeSource)this).Observe(session, saved.HostedProcessing);
        if (mode is ModelProviderMode.LocalOnly or ModelProviderMode.Unknown) { return ConversationProviderRoute.Local; }
        if (mode == ModelProviderMode.LocalFirst) { return ConversationProviderRoute.LocalFirst; }
        var control = access.ControlRevision;
        var resolved = await providerProfileConfiguration.ResolveTurnAsync(() => Eligible(control), saved.Desired, token)
            .ConfigureAwait(false);
        return resolved.Tuple?.Service switch
        {
            ProviderService.Copilot => ConversationProviderRoute.Copilot,
            ProviderService.Claude => ConversationProviderRoute.Claude,
            _ => ConversationProviderRoute.Local,
        };
    }
}
