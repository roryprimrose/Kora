using Kora.Core.Hosting;

namespace Kora.Core.Automations;

public sealed record AutomationRun(DateTimeOffset DueUtc, AutomationRunStatus Status, HostId<SessionIdentity>? SessionId);
