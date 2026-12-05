using Kora.Application.Hosting;
using Kora.Core.Authorization;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

namespace Kora.Application.Interaction.FileAccess;

/// <summary>Fresh original-user native control for exact file-access rule revocation and in-place narrowing.</summary>
public sealed class FileAccessControlAdmission(ISessionWorkspaceStore workspace, IExactGrantStore grants,
    HostTaskCoordinator tasks, ScriptFileAccessService fileAccess) : HostControlAdmission(workspace, tasks)
{
    protected override ValueTask<WorkSessionAuthorization> CreateSessionAsync(
        HostRequest request, Func<bool> eligible, CancellationToken token) =>
        grants.CreateExactGrantControlSessionAsync(request, eligible, token);

    public Task<FileAccessRule> RevokeAsync(FileAccessRule preview, Func<bool> eligible, CancellationToken token) =>
        RunAsync((request, admitted, admittedToken) => fileAccess.RevokeRuleAsync(request, preview, admitted, admittedToken),
            eligible, token);

    public Task<FileAccessRule> NarrowAsync(FileAccessRule preview, FileAccessScope narrower, Func<bool> eligible,
        CancellationToken token) =>
        RunAsync((request, admitted, admittedToken) => fileAccess.NarrowRuleAsync(request, preview, narrower, admitted, admittedToken),
            eligible, token);

    private Task<FileAccessRule> RunAsync(Func<HostRequest, Func<bool>, CancellationToken, Task<FileAccessRule>> change,
        Func<bool> eligible, CancellationToken token)
    {
        // A native click only: stored or ambient request lineage cannot be adopted for a rule change.
        if (HostActivity.Current is not null)
        { throw new InvalidOperationException("Start a fresh native file-access rule change, not an ambient request."); }
        return RunCommittedAsync(RequestOrigin.LocalUi, eligible,
            (request, _, admitted, admittedToken) => change(request, admitted, admittedToken),
            _ => HostTaskState.Succeeded, token);
    }
}
