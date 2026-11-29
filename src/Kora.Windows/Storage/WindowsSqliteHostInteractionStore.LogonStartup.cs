using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Windows.Storage;

public sealed partial class WindowsSqliteHostInteractionStore : ILogonStartupSessionStore
{
    public ValueTask<WorkSessionAuthorization> CreateLogonStartupSession(HostRequest request, Func<bool> admitted, CancellationToken token) =>
        RunHostMutationAsync(request, "session.create.logon-startup-control", (connection, transaction, intent, audit) =>
        {
            if (ReadSession(connection, request.SessionId) is not null || !admitted())
            { throw new InvalidOperationException("Startup control session admission changed or identity already exists."); }
            return WriteNamedHostSession(connection, transaction, intent, audit, request.SessionId, "Startup at sign-in");
        }, token, admitted, requireIdle: false);

    public ValueTask<T> WithLogonStartupSession<T>(HostRequest request, HostRevision generation, Func<T> operation, CancellationToken token)
    {
        RequireLive(request);
        return new(Task.Run(() => tasks.WithCommittedIntent(request, (connection, _) =>
        {
            using var activity = HostActivity.BeginChild(HostActivityLayer.Windows, HostOperation.Storage);
            var session = RequireSession(connection, request.SessionId).Authority;
            if (!session.IsActive || session.Generation != generation)
            { throw new InvalidOperationException("Startup control session ended or its generation changed."); }
            token.ThrowIfCancellationRequested();
            var result = operation();
            database.VerifyFiles();
            activity.Complete(HostOperationOutcome.Completed);
            return result;
        }, token), token));
    }
}
