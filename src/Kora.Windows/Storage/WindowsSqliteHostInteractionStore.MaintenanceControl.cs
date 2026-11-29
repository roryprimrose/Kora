using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : IMaintenanceControlSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateMaintenanceControlSessionAsync(
        HostRequest request, Func<bool> admitted, CancellationToken cancellationToken) =>
        RunHostMutationAsync(request, "session.create.maintenance-control", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null || !admitted())
            {
                throw new InvalidOperationException("Maintenance session admission changed or identity already exists.");
            }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Maintenance");
        }, cancellationToken, admitted, requireIdle: false);

    public ValueTask<T> WithMaintenanceControlSessionAsync<T>(HostRequest request, HostRevision generation,
        Func<T> operation, CancellationToken cancellationToken)
    {
        RequireLive(request);
        return new(Task.Run(() => tasks.WithCommittedIntent(request, (connection, _) =>
        {
            using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
            var session = RequireSession(connection, request.SessionId).Authority;
            if (!session.IsActive || session.Generation != generation)
            {
                throw new InvalidOperationException("Maintenance session ended or its generation changed.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            var result = operation();
            database.VerifyFiles();
            activity.Complete(HostOperationOutcome.Completed);
            return result;
        }, cancellationToken), cancellationToken));
    }
}
