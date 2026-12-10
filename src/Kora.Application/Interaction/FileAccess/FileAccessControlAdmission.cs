using System.Collections.Immutable;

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

    public Task<FileAccessRuleCommit> RevokeAnswerAsync(Guid reviewId, long reviewRevision,
        ImmutableArray<FileAccessRule> previews, DecisionAnswer answer,
        Func<bool> eligible, CancellationToken token)
    {
        var input = HostActivity.RequireCurrent();
        if (input.Request.Origin != answer.AnswerChannel || input.Request.InvocationId is not null
            || input.Activity!.IsStopped || input.Outcome != HostOperationOutcome.Unknown
            || !answer.Accepted || answer.SessionScope is not null
            || answer.DecisionId != reviewId || answer.DecisionRevision != reviewRevision)
        { throw new InvalidOperationException("File-access removal requires the original user's current host decision answer."); }
        return RunCommittedAsync(answer.AnswerChannel,
            () => !input.Activity.IsStopped && input.Outcome == HostOperationOutcome.Unknown && eligible(),
            (request, _, admitted, admittedToken) => fileAccess.RevokeRulesAsync(request, previews, admitted, admittedToken),
            result => result.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded
                ? HostTaskState.Succeeded : HostTaskState.Failed, token);
    }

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
