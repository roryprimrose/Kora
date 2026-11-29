using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IDiagnosticRetentionSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateDiagnosticRetentionSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        RunHostMutationAsync(request, "session.create.diagnostic-retention-control", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null || !admitted())
            {
                throw new InvalidOperationException("Diagnostic retention admission changed or identity already exists.");
            }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Diagnostic retention");
        }, cancellationToken, admitted, requireIdle: false);

    public ValueTask<T> WithDiagnosticRetentionSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken) =>
        WithCurrentControlSessionAsync(request, generation, operation, cancellationToken);
}
