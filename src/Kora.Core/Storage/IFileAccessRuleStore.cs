using System.Collections.Immutable;

using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>
/// Private, audited file-access rule persistence. A transition runs inside one serializable transaction
/// with the selected Active rules and current session authority; its <see cref="FileAccessRuleCommit"/>
/// and typed audit commit together or not at all. OperationCanceledException certifies rollback; an
/// uncertain commit throws a storage error and is never replayed. Ended rules are retained, never evicted.
/// </summary>
public interface IFileAccessRuleStore
{
    /// <summary>A null transition result is a read-only check: nothing is written and null is returned.</summary>
    ValueTask<FileAccessRuleCommit?> TransactAsync(HostRequest request, FileAccessRuleSelector selector,
        Func<FileAccessRuleSnapshot, FileAccessRuleCommit?> transition, Func<bool> admitted, CancellationToken cancellationToken);

    /// <summary>Reads at most <see cref="FileAccessRulePage.MaximumRules"/> Active rules after <paramref name="after"/>.</summary>
    ValueTask<FileAccessRulePage> ReadActivePageAsync(HostId<ApprovalIdentity>? after, CancellationToken cancellationToken);
}
