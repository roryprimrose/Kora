using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Reads the three inputs to one model authority check from the same validated snapshot.</summary>
public interface ISessionTaskProfileReader
{
    ValueTask<(SessionWorkspaceEntry Session, HostTaskObservation? Task, SessionProviderProfile Profile)>
        ReadSessionTaskProfileAsync(HostId<SessionIdentity> session, HostId<TaskIdentity> task, CancellationToken token);
}
