using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Scripts;

namespace Kora.Core.Storage;

public interface ISavedScriptStore
{
    /// <summary>Reads one current, active choice under fresh native admission. No activity or authorization changes.</summary>
    ValueTask<SavedScriptInspection?> ReadSavedScriptAsync(ExactGrantInspection inspected,
        HostId<SessionIdentity>? managementSession, Func<bool> admitted, CancellationToken cancellationToken);
}
