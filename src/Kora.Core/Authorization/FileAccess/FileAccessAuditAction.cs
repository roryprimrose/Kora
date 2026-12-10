using System.Collections.Immutable;

using Kora.Core.Auditing;
using Kora.Core.Hosting;

namespace Kora.Core.Authorization.FileAccess;

public enum FileAccessAuditAction { Decide, Use, Deny, Automatic, ReleaseRun, ContentRevoke, Revoke, Narrow, RevokeBatch }
