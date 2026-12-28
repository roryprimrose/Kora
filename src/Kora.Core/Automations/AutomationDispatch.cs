using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.Automations;

public sealed record AutomationDispatch(Guid AutomationId, Guid ClaimId, string Prompt, ProviderProfileTuple Model,
    DateTimeOffset DueUtc, bool Manual, HostId<SessionIdentity>? BlockedSessionId);
