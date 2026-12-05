using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

/// <summary>The current session authority and the selected Active rules, read inside the store transaction.</summary>
public sealed record FileAccessRuleSnapshot(WorkSessionAuthorization Session, ImmutableArray<FileAccessRule> Rules);
