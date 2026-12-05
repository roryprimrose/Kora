using System.Collections.Immutable;

using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>A bounded page of Active file-access rules ordered by rule identity.</summary>
public sealed record FileAccessRulePage(ImmutableArray<FileAccessRule> Rules, HostId<ApprovalIdentity>? Next)
{
    public const int MaximumRules = 50;
}
