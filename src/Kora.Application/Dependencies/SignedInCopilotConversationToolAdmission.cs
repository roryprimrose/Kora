using Kora.Core.Authorization;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.Dependencies;

/// <summary>Resolves conversation tools against an already signed-in exact Copilot profile.</summary>
public sealed class SignedInCopilotConversationToolAdmission(
    ISessionProviderProfileStore sessions, IProviderProfilePreferences preferences,
    ICopilotSignedInCatalogueSource catalogues, TimeProvider time) : ICopilotConversationToolAdmission
{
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
        var app = preferences.Load();
        var desired = saved.Desired.ResolveDesired(app ?? new(ProviderService.Unset, []));
        var tuple = ProviderProfileRules.Capture(desired, catalogue, time.GetUtcNow());
        if (tuple is null) { return null; }
        var current = await sessions.ReadProviderProfile(session.SessionId, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return !current.Held && current.Session == session && current.Revision == saved.Revision
            && string.Equals(current.Desired.Serialize(), saved.Desired.Serialize(), StringComparison.Ordinal)
            && string.Equals(preferences.Load()?.Serialize(), app?.Serialize(), StringComparison.Ordinal)
            && ReferenceEquals(catalogues.ReadCurrent(), catalogue) && catalogue.IsCurrent(time.GetUtcNow())
                ? tuple : null;
    }
}
