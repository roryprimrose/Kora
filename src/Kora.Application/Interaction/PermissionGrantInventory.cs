using System.Collections.Immutable;

using Kora.Core.Authorization;
using Kora.Core.Hosting;

namespace Kora.Application.Interaction;

/// <summary>One bounded read. Exact grants and file rules advance independently.</summary>
public sealed record PermissionGrantInventory(ExactGrantPage ExactPage, ImmutableArray<PermissionGrantRecord> Grants,
    HostId<ApprovalIdentity>? NextFileRule = null)
{
    public bool MoreFileAccessRules => NextFileRule is not null;
}
