using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Hosting;

public sealed partial class SessionWorkspaceService
{
    public Task<SessionWorkspaceEntry> ReadExactMetadataAsync(HostId<SessionIdentity> session, CancellationToken token) =>
        ReadAsync(() => store.ReadMetadataAsync(session, token), token);

    public Task<HostTaskObservation?> ReadExactTaskAsync(HostRequest request, CancellationToken token) =>
        ReadAsync(() => store.ReadTaskAsync(request.SessionId, request.TaskId, token), token);
}
