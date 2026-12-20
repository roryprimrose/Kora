using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Dependencies;

/// <summary>Resolves conversation tools against an already signed-in exact Copilot profile.</summary>
public sealed class SignedInCopilotConversationToolAdmission(
    ISessionProviderProfileStore sessions, IProviderProfilePreferences preferences,
    ICopilotSignedInCatalogueSource catalogues, TimeProvider time) : ICopilotConversationToolAdmission
{
    public async Task<bool> ValidateCapturedAsync(WorkSessionAuthorization session, ModelToolContext context, CancellationToken token)
    {
        var issuer = HostActivity.Current;
        if (issuer is null || issuer.Activity!.IsStopped || issuer.Outcome != HostOperationOutcome.Unknown
            || !ReferenceEquals(issuer.Request, context.Provenance.Request)
            || issuer.Request.SessionId != session.SessionId || !session.IsActive
            || context.AdmittedProfile is not { Service: ProviderService.Copilot } profile
            || context.AdmittedModelBinding is not { } binding
            || context.CapturedAdmissionCurrent is not { } admitted
            || !await admitted(token).ConfigureAwait(false))
        { return false; }
        var current = await sessions.ReadProviderProfile(session.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var catalogue = catalogues.ReadCurrent();
        return !current.Held && current.Session == session && catalogue is not null
            && ProviderProfileRules.Resolve(profile with { CatalogueRevision = default, ModelBinding = binding },
                catalogue, time.GetUtcNow()) is not null
            && ReferenceEquals(HostActivity.Current?.Request, issuer.Request) && !issuer.Activity.IsStopped
            && issuer.Outcome == HostOperationOutcome.Unknown && await admitted(token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<ProviderProfileTuple?> ResolveAsync(WorkSessionAuthorization session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!session.IsActive) { return null; }
        var saved = await sessions.ReadProviderProfile(session.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (saved.Held || saved.Session != session) { return null; }
        var catalogue = catalogues.ReadCurrent();
        if (catalogue is null || catalogue.Service != ProviderService.Copilot) { return null; }
        var app = saved.Baseline is null ? preferences.Load() : null;
        var desired = saved.Desired.ResolveDesired(saved.Baseline?.Read() ?? app ?? new(ProviderService.Unset, []));
        var tuple = ProviderProfileRules.Capture(desired, catalogue, time.GetUtcNow());
        if (tuple is null) { return null; }
        var current = await sessions.ReadProviderProfile(session.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return !current.Held && current.Session == session && current.Revision == saved.Revision
            && current.Baseline == saved.Baseline
            && string.Equals(current.Desired.Serialize(), saved.Desired.Serialize(), StringComparison.Ordinal)
            && (saved.Baseline is not null || string.Equals(preferences.Load()?.Serialize(), app?.Serialize(), StringComparison.Ordinal))
            && ReferenceEquals(catalogues.ReadCurrent(), catalogue) && catalogue.IsCurrent(time.GetUtcNow())
                ? tuple : null;
    }
}
