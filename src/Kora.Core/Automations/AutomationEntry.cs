namespace Kora.Core.Automations;

public sealed record AutomationEntry(Guid Id, long Revision, AutomationDraft Draft, bool Paused,
    DateTimeOffset? NextUtc, DateTimeOffset? MissedUtc, IReadOnlyList<AutomationRun> History);
