using System.Collections.Immutable;

using Kora.Core.Authorization;

namespace Kora.Application.Interaction;

/// <summary>One inventory read. <paramref name="MoreFileAccessRules"/> discloses that only the first bounded page of file-access rules is shown.</summary>
public sealed record PermissionGrantInventory(ExactGrantPage ExactPage, ImmutableArray<PermissionGrantRecord> Grants,
    bool MoreFileAccessRules = false);
