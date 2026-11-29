using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISharedSkillSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateSharedSkillSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        RunHostMutationAsync(request, "session.create.shared-skill-control", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null || !admitted())
            { throw new InvalidOperationException("Shared skill admission changed or identity already exists."); }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Shared skills");
        }, cancellationToken, admitted, requireIdle: false);

    public ValueTask<T> WithSharedSkillSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken) =>
        WithCurrentControlSessionAsync(request, generation, operation, cancellationToken);
}
