using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ISessionRoutingControlStore
{
    public ValueTask<WorkSessionAuthorization> CreateRoutingControlSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken token) =>
        RunHostMutationAsync(request, "session.create.routing-control", (connection, transaction, intent, audit) =>
        {
            if (request.Origin is not (RequestOrigin.LocalUi or RequestOrigin.ActivatedVoice)
                || ReadSession(connection, request.SessionId) is not null || !admitted())
            { throw new InvalidOperationException("Original routing control admission changed or its identity already exists."); }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Session routing");
        }, token, admitted, requireIdle: false);

    public ValueTask<T> WithRoutingControlSessionAsync<T>(
        HostRequest request, HostRevision generation, Func<T> operation, CancellationToken token) =>
        WithCurrentControlSessionAsync(request, generation, operation, token);
}
