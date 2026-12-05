using System.Collections.Immutable;

using Kora.Core.Authorization.SessionPermission;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>The current session authority, its permission level and the selected Active rules, read inside the store transaction.</summary>
public sealed record FileAccessRuleSnapshot(WorkSessionAuthorization Session, SessionPermissionLevel Level,
    ImmutableArray<FileAccessRule> Rules);
