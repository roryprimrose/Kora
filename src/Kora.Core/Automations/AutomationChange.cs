using Kora.Core.Hosting;

namespace Kora.Core.Automations;

public sealed record AutomationChange(AutomationAction Action, Guid? Id = null, long? Revision = null,
    AutomationDraft? Draft = null, HostId<SessionIdentity>? OriginSessionId = null,
    DateTimeOffset? ReviewedNextUtc = null, Func<bool>? Eligible = null, RequestOrigin Origin = RequestOrigin.LocalUi);
