using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Configuration;

public sealed class LogonStartupAdmission(ISessionWorkspaceStore workspace,
    ILogonStartupSessionStore sessions, HostTaskCoordinator coordinator) : HostControlAdmission(workspace, coordinator)
{
    protected override ValueTask<WorkSessionAuthorization> CreateSessionAsync(HostRequest request, Func<bool> eligible, CancellationToken token) =>
        sessions.CreateLogonStartupSession(request, eligible, token);

    protected override string ControlSessionAction => "session.create.logon-startup-control";

    public Task<T> RunAsync<T>(RequestOrigin origin, Func<bool> eligible,
        Func<HostRequest, WorkSessionAuthorization, T> operation, CancellationToken token) =>
        RunSynchronousAsync(origin, eligible, operation, sessions.WithLogonStartupSession, token);
}
